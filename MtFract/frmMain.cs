using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Resources;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Threading;

namespace MtFract
{
	public partial class frmMain : Form
	{
		#region Public Variables

			const string GUI_THREAD = "GUI Thread";
			const string FLOAT_FORMAT = "0.000000000000000000000000000e000";

		#endregion //Public Variables

		#region Properties

			public SeriesData Series
			{
				get { return _series; }
			}

			public Params Params
			{
				get { return _params; }
			}

			public Plot Plot 
			{ 
				get {return _plot;}
			}

		#endregion

			#region Events

			#endregion //Events

			#region Private variables

			//Selection and Mouse
			private Point _mousePt;		//position of mouse
			private Point _down;		//location of Mouse Down
			private Point _move;		//distance mouse moved (pixels) since Mouse Down

			//forms
			private frmParameters _frmParams;
			private frmSeries _frmSeries;
			private frmColorMap _frmColorMap;

			//Data and objects
			private Coloring _colors;
			private Plot _plot;
			private SeriesData _series;
			private Params _params;
			private ToolTip _toolTip;

			//Screen Bitmap
			private Bitmap bmpScreen;		//what is displayed on screen
			private Bitmap bmpDouble;		//local copy of myPlot's bmpScreen

			//flags
			private bool _isAa;
			private bool _recalcAll;

			//Defaults (also the standard benchmark setup)
			private const int DEFAULT_PLOT_WIDTH = 1920;
			private const int DEFAULT_PLOT_HEIGHT = 1080;

			//Benchmark picture size (MtFract.exe --bench): big enough to time well
			private const int BENCH_PLOT_WIDTH = 1920;
			private const int BENCH_PLOT_HEIGHT = 1080;
			private const int DEFAULT_ITERATIONS = 4096;

			//Iteration limits offered in the toolbar: powers of 4 from 4^MIN to 4^MAX (4,096 to 16,777,216)
			private const int MIN_DEPTH_EXP = 6;
			private const int MAX_DEPTH_EXP = 12;
			private const Coloring.eCycleType DEFAULT_CYCLE_TYPE = Coloring.eCycleType.Geometric;
			private const double DEFAULT_CYCLE_FACTOR = 1.2;

			//Benchmark mode (MtFract.exe --bench [runs])
			private System.Windows.Forms.Timer _benchTimer;
			private System.Collections.Generic.List<double> _benchTimesMs = new System.Collections.Generic.List<double>();
			private bool _benchResultReady;
			private int _benchRendersDone;
			private int _benchPhase;	//index into _benchPhases
			private System.Collections.Generic.Dictionary<string, int[][]> _benchCpuSnapshots =
				new System.Collections.Generic.Dictionary<string, int[][]>();	//first picture of each view, to compare later phases against
			private System.Collections.Generic.Dictionary<string, string> _benchSnapshotEngine =
				new System.Collections.Generic.Dictionary<string, string>();	//what rendered that first picture, e.g. "CPU Double"
			private MultiRect _benchFullRect;	//the full-set view, to come back to it

			//benchmark phases: both views on the CPU, then on the GPU in float, then on the GPU in double,
			//then the deep view with scalar and with SIMD perturbation. GPU phases are skipped if there's no GPU.
			//Each later phase of a view is compared pixel by pixel with that view's first phase.
			//lanes: perturbation loop to use (MandelPerturb.ForceLanes: 1 scalar, 4 AVX2, 8 AVX-512, 16 AVX-512 2x8,
			//0 best). The SIMD loops must match the scalar one exactly. Phases this machine can't run are skipped.
			private static readonly (string view, eGpuMode mode, eDataType type, int lanes)[] _benchPhases =
			{
				("full", eGpuMode.Off, eDataType.Double, 0), ("zoom", eGpuMode.Off, eDataType.Double, 0),
				("full", eGpuMode.Always, eDataType.Double, 0), ("zoom", eGpuMode.Always, eDataType.Double, 0),
				("full", eGpuMode.AlwaysDouble, eDataType.Double, 0), ("zoom", eGpuMode.AlwaysDouble, eDataType.Double, 0),
				("deep", eGpuMode.Off, eDataType.Perturbation, 1), ("deep", eGpuMode.Off, eDataType.Perturbation, 4),
				("deep", eGpuMode.Off, eDataType.Perturbation, 8), ("deep", eGpuMode.Off, eDataType.Perturbation, 16),
			};

			//Options > Use GPU menu item
			private ToolStripMenuItem _useGpuMenuItem;

			//Options > Precision > Perturbation (deep zoom) menu item
			private ToolStripMenuItem _perturbationMenuItem;

			//Options > Smooth coloring menu item
			private ToolStripMenuItem _smoothMenuItem;

			//adaptive anti-aliasing (AA toolbar button) and Options > Anti-aliasing samples
			private bool _aaOn;
			private ToolStripMenuItem _aaSamplesMenuItem;

			//toolbar Play/Pause for the zoom series
			private ToolStripButton _btnSeries;
			private bool _seriesPauseRequested;					//stop after the frame being rendered is saved
			private eZoomType _seriesResumeType = eZoomType.SeriesIn;	//series type Play starts

			//Benchmark view 2: zoomed-in area near the main cardioid's neck (center -0.74993072836, 0.05946278310),
			//same real-axis width as Mark's 3840x2016 view, height set for the 1920x1080 benchmark picture
			private static readonly MultiRect BENCH_ZOOM_RECT = new MultiRect(
				-0.75267174565257m, 0.06100460532058379125m, 0.0054820345786822m, 0.0030836444505087375m);

			//Benchmark view 3 (deep): 1e-20 wide (16:9) on the boundary near the cardioid's neck,
			//center (-0.7490318468897227795388033808, 0.0601946905131236941126528008).
			//Iteration counts 1,691 to 3,774 at 4096, none inside the set. Too deep for double.
			//(Decimal mode, now removed, took 79 s here and got 13% of the pixels wrong; perturbation took 1.1 s.)
			private static readonly MultiRect BENCH_DEEP_RECT = new MultiRect(
				-0.7490318468897227795438033808m, 0.0601946905131236941154653008m,
				0.00000000000000000001m, 0.000000000000000000005625m);

		#endregion //Private Variables

		#region Controls

			#region frmMain

				public frmMain()
				{
					InitializeComponent();
				}

				private void frmMain_Load(object sender, EventArgs e)
				{
					try
					{
						//Threading
						Thread.CurrentThread.Name = GUI_THREAD;

						//One row: menu on the left, toolbar right after it, picture below
						//(sizes depend on display scaling, so lay out at runtime)
						menuMain.Location = new Point(0, 0);
						toolStrip1.Location = new Point(menuMain.Right, 0);
						int picTop = Math.Max(menuMain.Bottom, toolStrip1.Bottom);
						//default picture size 1920 x 1080 (full HD), shrunk at 16:9 if the window would not fit the screen
						//(benchmark mode uses a bigger picture so the times are long enough to measure well)
						int plotWidth = (Program.BenchRuns > 0) ? BENCH_PLOT_WIDTH : DEFAULT_PLOT_WIDTH;
						int plotHeight = (Program.BenchRuns > 0) ? BENCH_PLOT_HEIGHT : DEFAULT_PLOT_HEIGHT;
						if (Program.BenchRuns == 0) fitPlotToScreen(picTop, ref plotWidth, ref plotHeight);
						this.ClientSize = new Size(plotWidth, picTop + plotHeight);
						//sized by hand in frmMain_Resize (so it can be kept to even sizes), not by anchoring
						picFractal.Anchor = AnchorStyles.Top | AnchorStyles.Left;
						picFractal.SetBounds(0, picTop, plotWidth, plotHeight);
						CenterToScreen();	//the default cascade position would push a big window off the bottom

						//Load Toolstrip images
						toolStrip1.ImageList = GetResourceImages();	
						btnAA.Image = toolStrip1.ImageList.Images[toolStrip1.ImageList.Images.IndexOfKey("notAA")];

						//Play/Pause button for the zoom series, right after the AA button
						_btnSeries = new ToolStripButton();
						_btnSeries.DisplayStyle = ToolStripItemDisplayStyle.Image;
						_btnSeries.Click += btnSeries_Click;
						toolStrip1.Items.Insert(toolStrip1.Items.IndexOf(btnAA) + 1, _btnSeries);
						updateSeriesButton();

						//Colors
						string sExeFile = Assembly.GetExecutingAssembly().Location;
						string sPath = Path.GetDirectoryName(sExeFile);
						string sColorFile = Path.Combine(sPath, "ColorMaps", Coloring.DEFAULT_COLOR_MAP);
						_colors = new Coloring(DEFAULT_CYCLE_TYPE, 1, DEFAULT_CYCLE_FACTOR, sColorFile);
						Log.Info("Color map {0} (exists={1})", sColorFile, File.Exists(sColorFile));

						//tooltip
						_toolTip = new ToolTip();
						//_toolTip.ShowAlways = true;
						_toolTip.AutomaticDelay = 1000;

						//initialize
						this.Show();
						_isAa = false;
						_recalcAll = true;
						_series = new SeriesData();
						_params = new Params();
						_params.PanRect = new MultiRect(0, 0, (double)picFractal.Width, (double)picFractal.Height);
						_params.WindowSize = picFractal.Size;		//shown as Picture Size in Parameters
						_params.ZoomVal = 1.0d;

						//forms
						_frmSeries = new frmSeries(_series);
						_frmSeries.Hide();
						_frmParams = new frmParameters(_params, this);
						_frmParams.Hide();
						_frmColorMap = new frmColorMap(_colors);
						_frmColorMap.Hide();
						updateTitle();
						lblFileName.Text = _series.NextSaveFile;

						//create plot
						_plot = new Plot(picFractal.Width, picFractal.Height, DEFAULT_ITERATIONS, _colors);

						//Create Screen Bitmap
						bmpScreen = new Bitmap(picFractal.Width, picFractal.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
						
						//Connect to Plot Events
						_plot.RenderFinishedEvent += new EventHandler(plotFinished);

						//Rendering
						for (int exp = MIN_DEPTH_EXP; exp <= MAX_DEPTH_EXP; exp++)
						{
							int val = (int) Math.Pow(4d, (double)exp);
							cboDepth.Items.Add(val.ToString("#,0"));
						}
						cboDepth.SelectedIndex = cboDepth.Items.IndexOf(DEFAULT_ITERATIONS.ToString("#,0"));
						_params.NumIter = DEFAULT_ITERATIONS;
						_params.NextMaxIter = DEFAULT_ITERATIONS;

						//Options > Precision > Perturbation (deep zoom), after Double
						_perturbationMenuItem = new ToolStripMenuItem();
						_perturbationMenuItem.Text = "Perturbation (deep zoom)";
						_perturbationMenuItem.ToolTipText = "Double for shallow views; perturbation theory for deep ones (down to about 1e-290)";
						_perturbationMenuItem.Click += perturbationToolStripMenuItem_Click;
						precisionToolStripMenuItem.DropDownItems.Add(_perturbationMenuItem);

						//deep zoom by default (shallow views still render with the double code);
						//the benchmark keeps plain Double so its results stay comparable
						setDataType((Program.BenchRuns > 0) ? eDataType.Double : eDataType.Perturbation);

						//Plot initial Mandelbrot
						//Options > Use GPU: off by default (float is only accurate for shallow views, see Plot.GPU_MIN_RELATIVE_STEP)
						//(in benchmark mode DirectX is left alone until the GPU phases)
						bool gpuOk = (Program.BenchRuns > 0) || MandelGpu.IsAvailable;
						_useGpuMenuItem = new ToolStripMenuItem();
						_useGpuMenuItem.CheckOnClick = true;
						_useGpuMenuItem.Enabled = gpuOk;
						_useGpuMenuItem.Checked = false;
						_useGpuMenuItem.ToolTipText = "Render shallow views on the GPU in single precision (faster, a few boundary pixels may differ)";
						_useGpuMenuItem.Text = (Program.BenchRuns > 0) ? "Use GPU" :
							(gpuOk ? "Use GPU (" + MandelGpu.DeviceName + ")" : "Use GPU (none found)");
						_useGpuMenuItem.CheckedChanged += useGpuMenuItem_CheckedChanged;
						optionsToolStripMenuItem.DropDownItems.Add(_useGpuMenuItem);
						_plot.GpuMode = (Program.BenchRuns > 0) ? eGpuMode.Off : (_useGpuMenuItem.Checked ? eGpuMode.Auto : eGpuMode.Off);

						//Options > Smooth coloring: on by default (off in the benchmark, so its timings stay comparable)
						_smoothMenuItem = new ToolStripMenuItem();
						_smoothMenuItem.Text = "Smooth coloring";
						_smoothMenuItem.ToolTipText = "Blend colors between iteration bands (fractional iteration counts; not on the GPU)";
						_smoothMenuItem.CheckOnClick = true;
						_smoothMenuItem.Checked = (Program.BenchRuns == 0);
						_plot.Smooth = _smoothMenuItem.Checked;
						_smoothMenuItem.CheckedChanged += smoothMenuItem_CheckedChanged;
						optionsToolStripMenuItem.DropDownItems.Add(_smoothMenuItem);

						//Options > Anti-aliasing samples (used by the AA button)
						_aaSamplesMenuItem = new ToolStripMenuItem("Anti-aliasing samples");
						_aaSamplesMenuItem.ToolTipText = "Samples per edge pixel with the AA button on (only pixels whose color differs from a neighbor)";
						foreach (int n in new[] { 2, 3, 4, 6, 8 })
						{
							var mi = new ToolStripMenuItem(string.Format("{0} x {0} ({1} samples)", n, n * n));
							mi.Tag = n;
							mi.Checked = (n == _plot.AaSamples);
							mi.Click += aaSamplesMenuItem_Click;
							_aaSamplesMenuItem.DropDownItems.Add(mi);
						}
						optionsToolStripMenuItem.DropDownItems.Add(_aaSamplesMenuItem);

						Log.Info("Initial plot {0}x{1}, {2} iterations, {3} x{4}, SIMD {5}", picFractal.Width, picFractal.Height,
							DEFAULT_ITERATIONS, DEFAULT_CYCLE_TYPE, DEFAULT_CYCLE_FACTOR, MandelSimd.Description);
						_plot.CalcPlot(_recalcAll);
						_recalcAll = false;

						//Benchmark mode: the initial plot is the warm-up, then time Program.BenchRuns renders
						if (Program.BenchRuns > 0)
						{
							MultiRect r = _plot.ComplexRect;
							_benchFullRect = new MultiRect(r.x0D, r.y0D, r.widthD, r.heightD);
							_benchTimer = new System.Windows.Forms.Timer();
							_benchTimer.Interval = 50;
							_benchTimer.Tick += benchTimer_Tick;
							_benchTimer.Start();
						}

					}
					catch (Exception ex) { cErrlog.Log(ex); }
				}

				private void frmMain_FormClosed(object sender, FormClosedEventArgs e)
				{
					//cleanup
					Log.IsShutdown = true;
					_frmParams.Close();
					_frmSeries.Close();
					_frmColorMap.Close();
				}

				private void frmMain_Resize(object sender, EventArgs e)
				{
					//resize picFractal
					int picWd = 0;
					int picHt = 0;

					try
					{
						if (_plot == null) return;

						//picFractal fills the client area below the toolbar, rounded down to even sizes
						//(H.264/H.265 in yuv420p, the usual ffmpeg video format, needs an even width and height)
						picWd = Math.Max(10, this.ClientSize.Width) & ~1;
						picHt = Math.Max(10, this.ClientSize.Height - picFractal.Top) & ~1;
						if (picFractal.Width != picWd || picFractal.Height != picHt)
							picFractal.Size = new Size(picWd, picHt);
						string sSize = string.Format("({0},{1})", picWd, picHt);
						updateTitle();
						Log.Info("picFractal size now " + sSize);
						if (picWd < 10)
							picWd = 10;
						if (picHt < 10)
							picHt = 10;

						resetPanRect();

						//shown as Picture Size in Parameters
						_params.WindowSize = new Size(picWd, picHt);

						//change plot size
						_plot.ResetPlotSize(picWd, picHt);

						//change bmpScreen size
						bmpScreen = new Bitmap(picWd, picHt, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
						picFractal.Invalidate();
					}
					catch (Exception ex) 
					{
						string sParam = string.Format("Wd={0}, Ht={1}", picWd, picHt);
						cErrlog.Log(ex, sParam); 
					}
				}

				private void frmMain_MouseWheel(object sender, MouseEventArgs e)
				{
					//mouse wheel moved - only used for picFractal
					const double zoomTick = 1.1;
					double zoom;
					int downTicks;

					try
					{
						//only zoom if in manual zoom mode
						if ((_plot == null) || (_series.ZoomType != eZoomType.Manual))
						{ return; }

						//only zoom if not calculating
						if (_plot.RenderStatus != eRenderStatus.Render_Finished)
							return;

						//mouse position in picFractal
						Point zoomPt = new Point(e.X, e.Y);

						//Wheel up = 120, Wheel down = -120
						downTicks = e.Delta / 120;
						zoom = Math.Pow(zoomTick, downTicks);
												
						//maximum zoom out to 0.005
						if (_params.ZoomVal < 0.005)
						{
							_params.ZoomVal = 0.005;
						}
						if (zoom * _params.ZoomVal < 0.005)
						{
							zoom = 0.005 / _params.ZoomVal;
						}

						//maximum zoom in to 200
						if (_params.ZoomVal > 200)
							_params.ZoomVal = 200;
						if (zoom * _params.ZoomVal > 200)
						{
							zoom = 200 / _params.ZoomVal;
						}

						AdjustPanRectForZoom(zoom, zoomPt);

						//redraw bmp
						picFractal.Invalidate();
					}
					catch (Exception ex) { cErrlog.Log(ex); }

				}

				/// <summary>
				/// Modify PanRect using this ZoomVal
				/// and current zoom center point
				/// </summary>
				/// <param name="zoomVal"></param>
				public void AdjustPanRectForZoom(double zoomVal, Point center)
				{

					//multiply zoom by new value
					_params.ZoomVal = _params.ZoomVal * zoomVal;

					//adjust panRect
					_params.PanRect.x0 = _params.PanRect.x0 +
						(1 - zoomVal) * (center.X - _params.PanRect.x0);
					_params.PanRect.y0 = _params.PanRect.y0 +
						(1 - zoomVal) * (center.Y - _params.PanRect.y0);
					_params.PanRect.width = _params.PanRect.width * zoomVal;
					_params.PanRect.height = _params.PanRect.height * zoomVal;

				}

			#endregion //frmMain

			#region picFractal

				private void picFractal_MouseDown(object sender, MouseEventArgs e)
				{
					try
					{
						//Start of drag operation
						_down.X = e.X;
						_down.Y = e.Y;
						Console.WriteLine("Mouse Down({0}, {1})", e.X, e.Y);

						//tooltip
						//MultiPt IndexPt = plotPt(_mousePt);
						//_params.ComplexPt = _plot.ComplexPt(IndexPt);
						//_toolTip.SetToolTip(picFractal, string.Format("{0} \r\n {1}i", _params.ComplexPt.x, _params.ComplexPt.y));

						//reset PanZoom on right-click
						if (e.Button == System.Windows.Forms.MouseButtons.Right)
						{
							resetPanRect();
							//undo any moves
							_move = new Point(0, 0);
						}
					}
					catch (Exception ex) { cErrlog.Log(ex); }
				}

				private void picFractal_MouseUp(object sender, MouseEventArgs e)
				{
					MultiPt complexPt;

					try
					{
						if (_plot == null) return;

						//Get Point
						Console.WriteLine("Mouse Up({0}, {1})", e.X, e.Y);

						//Get CenterPoint if needed
						if (_series.bWaitingForCenter)
						{
							//calculate position of mouse location on Complex plane
							MultiPt PlotIdx = plotPt(e.Location);
							complexPt = _plot.ComplexPt(PlotIdx);

							//Set CenterPoint for mySeries
							_series.ZoomCenter = complexPt;
							_series.bWaitingForCenter = false;

							//redisplay frmSeries
							_frmSeries.ReturnCenterPoint();
						}

						//only mouse pan/zoom in set to Manual
						if (_series.ZoomType != eZoomType.Manual)
							return;

						//only change if not calculating
						if (_plot.RenderStatus != eRenderStatus.Render_Finished)
							return;

						//Calculate change to panRect
						_params.PanRect.x0 = _params.PanRect.x0 + e.X - _down.X;
						_params.PanRect.y0 = _params.PanRect.y0 + e.Y - _down.Y;

						//reset movement
						_move = new Point(0, 0);

						//invalidate picture
						picFractal.Invalidate();
					}
					catch (Exception ex) { cErrlog.Log(ex); }
				}

				private void picFractal_MouseMove(object sender, MouseEventArgs e)
				{	//refresh screen for drag operation
					try
					{
						if (_plot == null) return;
						if (e.Location.Equals(_mousePt)) { return; }

						//Get Point Mouse is over
						_mousePt = e.Location;
						MultiPt IndexPt = plotPt(_mousePt);
						_params.ComplexPt = _plot.ComplexPt(IndexPt);
						_params.MousePt = "(" + IndexPt.x.ToString("#") + "," +
							IndexPt.x.ToString("#") + ") = " +
							_plot.PlotValue((int)IndexPt.x, (int)IndexPt.y).ToString();
				
						//only mouse move if manually pan/zoom
						if (_series.ZoomType != eZoomType.Manual)
							return;

						//only move if not calculating
						if (_plot.RenderStatus != eRenderStatus.Render_Finished)
							return;

						//drag bitmap if left mouse button pressed
						if (e.Button == System.Windows.Forms.MouseButtons.Left)
						{
							_move.X = e.X - _down.X;
							_move.Y = e.Y - _down.Y;
							Console.WriteLine("Mouse Move({0},{1})" ,e.X , e.Y );
							this.picFractal.Invalidate(); 
						}
					}
					catch (Exception ex) { cErrlog.Log(ex); }
				}

				//private void picFractal_MouseHover(object sender, EventArgs e)
				//{
				//    //set tooltip
				//    MultiPt ComplexPt = _plot.ComplexPt(plotPt(_mousePt));
				//    _toolTip.SetToolTip(picFractal, string.Format("{0} \r\n {1}i", ComplexPt.x, ComplexPt.y));
				//}

				private void picFractal_Paint(object sender, PaintEventArgs e)
				{
					//repaint Mandelbrot
					updateBmpScreen();				//update bmpScreen (from pan or myPlot)
					e.Graphics.DrawImage(bmpScreen, 0, 0);	//drew bmpScreen
					Log.Info("picFractal painted");
				}


			#endregion //picFractal

			#region toolbar

				private void btnRender_Click(object sender, EventArgs e)
				{
					RenderNextPlot();
				}

				private void btnRestart_Click(object sender, EventArgs e)
				{
					if (_plot == null) return;

					resetPanRect();
					_plot.ResetHomeCoordinates();
				}

				private void btnRecolor_Click(object sender, EventArgs e)
				{
					_plot.Recolor();
				}

				private void btnAA_Click(object sender, EventArgs e)
				{
					//adaptive anti-aliasing: applied to the current picture right away (no re-render needed)
					_aaOn = !_aaOn;
					setAA(_aaOn);
				}

				private void cboDepth_TextChanged(object sender, EventArgs e)
				{	//set number of iteration to calculate Mandelbrot
					int maxIterations = DEFAULT_ITERATIONS;
					try
					{
						if (cboDepth.SelectedIndex >= 0)
							maxIterations = (int)Math.Pow(4.0, (double)(MIN_DEPTH_EXP + cboDepth.SelectedIndex));
						//myPlot.numIterations = maxIterations;
						_params.NextMaxIter = maxIterations;
						_recalcAll = true;
						picFractal.Focus();
					}
					catch(Exception ex){cErrlog.Log(ex);}
				}

				private ImageList GetResourceImages()
				{
					//load images from resources into ImageList
					ImageList ilOut = new ImageList();
					Bitmap bm;

					try
					{
						//setup size
						ilOut.ImageSize = new Size(16, 16);

						//Load Images
						bm = Properties.Resources.AA;
						ilOut.Images.Add("AA", bm);

						bm = Properties.Resources.notAA;
						ilOut.Images.Add("notAA", bm);

						//tape-player icons for the series button
						ilOut.Images.Add("Play", DrawPlayerIcon(false));
						ilOut.Images.Add("Pause", DrawPlayerIcon(true));
					}
					catch (Exception ex) { cErrlog.Log(ex); }
					return ilOut;
				}

				/// <summary>16x16 play (triangle) or pause (two bars) icon.</summary>
				private static Bitmap DrawPlayerIcon(bool pause)
				{
					Bitmap bm = new Bitmap(16, 16);
					using (Graphics g = Graphics.FromImage(bm))
					{
						g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
						g.Clear(Color.Transparent);
						if (pause)
						{
							using (Brush b = new SolidBrush(Color.FromArgb(40, 40, 40)))
							{
								g.FillRectangle(b, 3, 2, 4, 12);
								g.FillRectangle(b, 9, 2, 4, 12);
							}
						}
						else
						{
							using (Brush b = new SolidBrush(Color.FromArgb(0, 140, 0)))
								g.FillPolygon(b, new[] { new PointF(3, 1.5f), new PointF(14, 8), new PointF(3, 14.5f) });
						}
					}
					return bm;
				}

			#endregion

			#region Menu

				#region File Menu
				private void openToolStripMenuItem_Click(object sender, EventArgs e)
				{
					loadFractalDimensions();
				}

				private void openColorMapToolStripMenuItem_Click(object sender, EventArgs e)
				{
					//show colors form and browse for a .map file
					if ((_frmColorMap == null) || (_frmColorMap.IsDisposed))
					{
						_frmColorMap = new frmColorMap(_colors);
					}
					_frmColorMap.Show();
					_frmColorMap.BrowseForColorMap();
				}

				private void saveFractalToolStripMenuItem_Click(object sender, EventArgs e)
				{
					saveFractalDimensions();
				}

				private void copyToClipboardToolStripMenuItem_Click(object sender, EventArgs e)
				{
					//Copy bmpScreen to clipboard
					try
					{
						if (bmpScreen != null)
							Clipboard.SetDataObject(bmpScreen, true);
					}
					catch (Exception ex) { cErrlog.Log(ex); }

				}

				private void saveNextPicToolStripMenuItem_Click(object sender, EventArgs e)
				{
					saveNextPic();
				}

				private void savePicAsToolStripMenuItem_Click(object sender, EventArgs e)
				{
					savePicAs();
				}

				private void exitToolStripMenuItem_Click(object sender, EventArgs e)
				{
					this.Close();
				}
				#endregion //File Menu

				#region CalculateMenu
				private void startToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_plot == null) return;
					if (_plot.RenderStatus != eRenderStatus.Render_InProgress)
					{
						_plot.CalcPlot(_recalcAll);
						_recalcAll = false;
					}
				}

				private void pauseToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_plot == null) return;
					if (_plot.RenderStatus == eRenderStatus.Render_InProgress)
						_plot.RenderStatus = eRenderStatus.Render_Paused;
				}

				private void stopToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_plot == null) return;
					_plot.RenderStatus = eRenderStatus.Render_Finished;
				}
				#endregion //Calculate Menu

				#region Zoom Menu
				private void resetToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_plot == null) return;

					resetPanRect();
					_plot.ResetHomeCoordinates();
				}

				private void manualToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_series == null) return;
					_series.ZoomType = eZoomType.Manual;
				}

				private void seriesInToolStripMenuItem_Click(object sender, EventArgs e)
				{
					if (_series == null) _series = new SeriesData();
					if ((_frmSeries == null)||(_frmSeries.IsDisposed))
					{
						_frmSeries = new frmSeries();
					}
					
					_frmSeries.RefreshData(_series);
				}
				#endregion //Zoom Menu

				#region Options Menu
				private void parametersToolStripMenuItem_Click(object sender, EventArgs e)
				{
					try
					{
						//show parameters form
						if ((_frmParams == null)||(_frmParams.IsDisposed))
							_frmParams = new frmParameters(_params, this);

						_frmParams.ShowParams();
					}
					catch (Exception ex) { cErrlog.Log(ex); }
				}

				private void colorsToolStripMenuItem_Click(object sender, EventArgs e)
				{
					//show colors form
					if ((_frmColorMap == null) || (_frmColorMap.IsDisposed))
					{
						_frmColorMap = new frmColorMap(_colors);
					}
					_frmColorMap.Show();
				}

				private void doubleToolStripMenuItem_Click(object sender, EventArgs e)
				{
					setDataType(eDataType.Double);
				}

				private void perturbationToolStripMenuItem_Click(object sender, EventArgs e)
				{
					setDataType(eDataType.Perturbation);
				}

				#endregion //Options Menu

			#endregion

			private void btnSeries_Click(object sender, EventArgs e)
			{
				//Play: start (or resume) the zoom series; Pause: stop after the current frame is saved
				try
				{
					if (_plot == null || _series == null) return;
					bool running = (_series.ZoomType != eZoomType.Manual);
					if (running)
					{
						_seriesPauseRequested = !_seriesPauseRequested;	//a second click before the frame ends cancels the pause
					}
					else
					{
						//no center picked, or it is off the picture: zoom into the middle of the current view
						MultiPt idx = ZoomCenterIndexPt();
						if (idx.x < 0 || idx.y < 0 || idx.x >= picFractal.Width || idx.y >= picFractal.Height)
						{
							_series.ZoomCenter = _plot.ComplexPt(new MultiPt(
								_plot.PlotRect.Width / 2.0, _plot.PlotRect.Height / 2.0));
							Log.Info("Series center set to the middle of the view");
						}
						_seriesPauseRequested = false;
						_series.ZoomType = _seriesResumeType;
						Log.Info("Series started: {0} x{1}, next frame {2}", _series.ZoomType, _series.ZoomVal, _series.NextSaveFileShort);
					}
					updateSeriesButton();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void updateSeriesButton()
			{
				//show Pause while the series runs, Play otherwise
				if (_btnSeries == null || _series == null || toolStrip1.ImageList == null) return;
				bool running = (_series.ZoomType != eZoomType.Manual) && !_seriesPauseRequested;
				string key = running ? "Pause" : "Play";
				if (!ReferenceEquals(_btnSeries.Tag, key))
				{
					_btnSeries.Tag = key;
					_btnSeries.Image = toolStrip1.ImageList.Images[toolStrip1.ImageList.Images.IndexOfKey(key)];
					_btnSeries.ToolTipText = running
						? "Pause the zoom series (after this frame is saved)"
						: "Play the zoom series (settings in Zoom > Series In; zooms into the series center, or the middle of the view)";
				}
			}

			private void tmrSeries_Tick(object sender, EventArgs e)
			{
				try
				{
					if (_plot == null) return;

					//repaint if rendering
					if (_plot.RenderStatus == eRenderStatus.Render_InProgress)
					{
						picFractal.Invalidate();
					}

					//start next member of series if in series
					if ((_plot.RenderStatus == eRenderStatus.Render_Finished) &&
						(_series.ZoomType != eZoomType.Manual))
					{
						if (_seriesPauseRequested)
						{	//Pause: the last frame has been saved, stop here
							_seriesResumeType = _series.ZoomType;
							_series.ZoomType = eZoomType.Manual;
							_seriesPauseRequested = false;
							Log.Info("Series paused before {0}", _series.NextSaveFileShort);
						}
						else
						{
							//Log.LogWrite("tmrSeries Starting Next Series");
							RenderNextInSeries();
						}
					}
					updateSeriesButton();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

		#endregion //Controls

		#region Methods
			/// <summary>
			/// reset Params.PanRect and ZoomVal, Invalidate picFractal
			/// </summary>
			private void resetPanRect()
			{
				//resets panRect
				_params.PanRect.x0 = 0d;
				_params.PanRect.y0 = 0d;
				_params.PanRect.width = picFractal.Width;
				_params.PanRect.height = picFractal.Height;
				_params.ZoomVal = 1d;
				picFractal.Invalidate();
			}

			private MultiPt plotPt(System.Drawing.Point mousePt)
			{
				//converts mouse location to index of current Plot/Bitmap
				//Adjust for pan and zoom of last rendered bitmap

				MultiPt ptOut = new MultiPt();
				int aaFact = 1;
				if (_isAa) { aaFact = 2; }	//2 indexes for each pixel in AA
				try
				{
					ptOut.x = (aaFact * mousePt.X - _params.PanRect.x0) / _params.ZoomVal;
					ptOut.y = (aaFact * mousePt.Y - _params.PanRect.y0) / _params.ZoomVal;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return ptOut;
			}

			private void RenderNextInSeries()
			{   //calculate and render next plot in series
				try
				{
					//exit if we are not set for a series
					if (_series.ZoomType == eZoomType.Manual)
						return;

					//Calculate next plot in series
					resetPanRect();

					switch (_series.ZoomType)
					{
						case eZoomType.SeriesIn:
							_params.ZoomVal = _series.ZoomVal;						
							break;

						case eZoomType.SeriesOut:
							_params.ZoomVal = 1 / _series.ZoomVal;
						   break;

						case eZoomType.SeriesPan:
							_params.PanRect = GetSeriesPanRect();
							break;
					}

					//Adjust for current zoom
					AdjustPanRectForZoom(_params.ZoomVal, ZoomCenterScreenPt());

					//start rendering next plot in series
					RenderNextPlot();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private Point ZoomCenterScreenPt()
			{
				Point screenPt = new Point();
				MultiPt IndexPt = _plot.IndexPt(_series.ZoomCenter);
				if (_isAa)
				{
					IndexPt.x = IndexPt.x / 2.0;
					IndexPt.y = IndexPt.y / 2.0;
				}
				screenPt.X = Math.Max(0, (int)IndexPt.x);
				screenPt.Y = Math.Max(0, (int)IndexPt.y);
				return screenPt;
			}

			private MultiPt ZoomCenterIndexPt()
			{
				MultiPt IndexPt = _plot.IndexPt(_series.ZoomCenter);
				if (_isAa)
				{
					IndexPt.x = IndexPt.x / 2.0;
					IndexPt.y = IndexPt.y / 2.0;
				}
				return IndexPt;
			}

			private MultiRect GetSeriesPanRect()
			{
				//for a Series.Pan - set panRect for next plot
				resetPanRect();
				MultiRect panOut = _params.PanRect;
				double deltaX = 0d;
				double deltaY = 0d;
				double absDx, absDy;

				try
				{
					//get Complex CenterPt - convert to picFract index
					MultiPt indexPt = ZoomCenterIndexPt();

					//get center of picFrac
					MultiPt CenterPt = new MultiPt(picFractal.Width / 2.0, picFractal.Height / 2.0);

					//how far is ZoomCenter from center of picFractal
					deltaX = CenterPt.x - indexPt.x;
					deltaY = CenterPt.y - indexPt.y;
					absDx = Math.Abs(deltaX);
					absDy = Math.Abs(deltaY);

					//adjust panRect if we move > 0.5 pixels
					if (absDx < 0.5)
					{
						deltaX = 0d;
						absDx = 0d;
					}
					if (Math.Abs(deltaY) < 0.5)
					{
						deltaY = 0d;
						absDy = 0d;
					}
					//pan Maximum of (delta, mySeries.pan)
					panOut.x0 = Math.Sign(deltaX) * Math.Min(absDx, (double)_series.PanPix);
					panOut.y0 = Math.Sign(deltaY) * Math.Min(absDy, (double)_series.PanPix);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return panOut;
			}

			private void RenderNextPlot()
			{
				//Calculates next plot using panZoom, and tells Plot to render it
				try
				{
					//create Plot if necessary
					if (_plot == null)
					{
						_plot = new Plot(picFractal.Width, picFractal.Height, DEFAULT_ITERATIONS, _colors);
					}

					//check if anything changed
					if ((_params.ZoomVal == 1.0) &&
						(_params.PanRect.topLeft.x == 0d) &&
						(_params.PanRect.topLeft.y == 0d) &&
						(_params.PanRect.width == picFractal.Width) &&
						(_params.PanRect.height == picFractal.Height) &&
						(_params.NextMaxIter == _params.NumIter) &&
						_move.X == 0d && _move.Y == 0d && 
						!_recalcAll)
					{   //no change
						return;
					}

					//copy then reset PanRect 
					_plot.numIterations = _params.NextMaxIter;
					_params.NumIter = _params.NextMaxIter;
					//add any movement to panRect (to allow non-zoom panning)
					_params.PanRect.AddPoint(_move);
					_move = new Point(0, 0);
					//copy PanRect to plot and reset it
					_plot.panRect = _params.PanRect;
					resetPanRect();

					//Calculate
					_plot.CalcPlot(_recalcAll);
					_recalcAll = false;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			//Misc
			private string renderTimeString()
			{
				//formatted string with last time to render Mandelbrot
				StringBuilder sOut = new StringBuilder(80);
				try
				{
					//Time to render
					sOut.Append(_plot.RenderTimeString);
					sOut.Append(" ");
					//Number of Pixels
					sOut.Append(_plot.NumPixelString);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return sOut.ToString();
			}

			

			//GUI Rendering
			private void updateBmpScreen()
			{
				//Copies myPlot.bmpPlot to bmpScreen if necesary
				//draws bmpScreen	adjusting for current pan-zoom
				Graphics scrGraphics;

				try
				{
					if (_plot == null) return;

					if (_plot.bmpChanged)
					{
						//copy bmpPlot to bmpDouble
						//			if AA, then when we mouse zoom - we see extra detail up to 2x
						//Get bmpPlot
						if (_isAa)
						{
							//already oversampled - just use plot bmp
							bmpDouble = _plot.BmpPlot;
						}
						else
						{//1:1 fast anti-aliasing by doubling bitmap
							bmpDouble = new Bitmap(_plot.BmpPlot, 2 * picFractal.Width, 2 * picFractal.Height);
						}
					}


					//Get graphics object to draw on bmpScreen
					scrGraphics = Graphics.FromImage(bmpScreen);
					scrGraphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;

					//modify by mouse selected panRect if we are not rendering
					if (_plot.RenderStatus == eRenderStatus.Render_Finished)
					{
						//all black
						scrGraphics.FillRectangle(Brushes.Black, 0, 0, picFractal.Width, picFractal.Height);

						//Get int rectangle from panRect
						System.Drawing.Rectangle intRect = new Rectangle(
							(int)(_params.PanRect.x0 + _move.X), (int)(_params.PanRect.y0 + _move.Y),
							(int)_params.PanRect.width, (int)_params.PanRect.height);

						//do we need to test panRect boundaries to be within plotRec?
						//((myParams.panRect.x0 + m_Move.X + myParams.panRect.width < 0) ||		//left of old plot
						//   (myParams.panRect.x0 + m_Move.X > myPlot.PlotRect.Width) ||	//right of old plot
						//   (myParams.panRect.y0 + m_Move.Y + myParams.panRect.height < 0) ||		//above old plot
						//   (myParams.panRect.y0 + m_Move.Y > myPlot.PlotRect.Height))		//below old plot

						//Draw oversampled plot bmp into our rectangle
						scrGraphics.DrawImage(bmpDouble, intRect);
					}
					else
					{	//draw from bmpDouble without pan/zoom
						scrGraphics.DrawImage(bmpDouble, 0, 0, picFractal.Width, picFractal.Height);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

		  //GUI ViewModel
			private void setAA(bool aaOn)
			{
				//Set AA for myPlot, and Screen
				if (aaOn)
				{
					//Anti-aliasing
					btnAA.Image = toolStrip1.ImageList.Images[toolStrip1.ImageList.Images.IndexOfKey("AA")];
				}
				else
				{
					//no Anti-aliasing
					btnAA.Image = toolStrip1.ImageList.Images[toolStrip1.ImageList.Images.IndexOfKey("notAA")];
				}
				//adaptive: extra samples only where neighboring colors differ (the plot stays at screen size,
				//so _isAa and the old full 2x2 supersampled plot are no longer used)
				if (_plot != null)
				{
					_plot.AdaptiveAa = aaOn;
					_plot.Recolor();
					Log.Info("Adaptive anti-aliasing: {0} ({1}x{1})", aaOn, _plot.AaSamples);
				}
			}

			private void aaSamplesMenuItem_Click(object sender, EventArgs e)
			{
				//Options > Anti-aliasing samples: N x N samples on refined pixels
				if (_plot == null || !(sender is ToolStripMenuItem item) || !(item.Tag is int n)) return;
				_plot.AaSamples = n;
				foreach (ToolStripItem other in _aaSamplesMenuItem.DropDownItems)
					if (other is ToolStripMenuItem mi) mi.Checked = ReferenceEquals(mi, item);
				if (_aaOn)
					_plot.Recolor();
			}

			private void setDataType(eDataType newType)
			{
				//sets data type used in Mandelbrot calculation
				//and configures GUI to match

				//set Menu
				doubleToolStripMenuItem.Checked = (newType == eDataType.Double);
				if (_perturbationMenuItem != null)
					_perturbationMenuItem.Checked = (newType == eDataType.Perturbation);

				//set Plot DataType
				if (_plot != null)
				{
					_plot.DataType = newType;
				}
			}


			//File Operations
			private void savePicAs()
			{
				SaveFileDialog SaveDialog1 = new SaveFileDialog();
				string SaveName;
				int Idx = 0;
				string sPrefix = "";

				try
				{
					if (_series == null)
						_series = new SeriesData();

					//setup Save Dialog
					SaveDialog1.Title = "Save Current Image as";
					SaveDialog1.Filter = "Bitmap (*.bmp)|*.bmp|PNG (*.png)|*.png";
					SaveDialog1.InitialDirectory = _series.SavePath;
					SaveDialog1.FileName = _series.NextSaveFile;
					if (_series.Extension == "png")
					{
						SaveDialog1.DefaultExt = "png";
					}
					else
					{
						SaveDialog1.DefaultExt = "bmp";
					}
					SaveDialog1.CheckFileExists = false;
					SaveDialog1.AddExtension = true;

					//get new filename
					DialogResult result= SaveDialog1.ShowDialog();
					if (result != System.Windows.Forms.DialogResult.OK)
						return; // don't save

					//Save new Filename in Series object
					SaveName = SaveDialog1.FileName;
					string sExt, sFile, sNumber, sPath;
					sPath = Path.GetDirectoryName(SaveName);
					sExt = Path.GetExtension(SaveName).ToLower();
					sFile = Path.GetFileNameWithoutExtension(SaveName);

					//Get Prefix and number
					if (sFile.Length >= 4)
					{
						Idx = sFile.Length - 1;
						sNumber = "";
						while (sFile[Idx] >= '0' && sFile[Idx] <= '9')
						{   //This char is a number
							sNumber = sFile[Idx] + sNumber;
							sPrefix = sFile.Substring(0, Idx);
							Idx -= 1;
						}
						int.TryParse(sNumber, out Idx);

					}

					//update Series object
					_series.SavePath = sPath;
					_series.SavePrefix = sPrefix;
					_series.NextSaveNum = Idx + 1;
					_series.Extension = sExt;

					//Save picture
					System.Drawing.Imaging.ImageFormat format = _series.Format;
					bmpScreen.Save(SaveName, format);

				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void saveNextPic()
			{
				try
				{
					Log.Info("Saving " + _series.NextSaveFile);
					bmpScreen.Save(_series.NextSaveFile, _series.Format);
					Log.Info("{0} saved.", _series.NextSaveFile);
					_series.IncrementSaveNum();
				}
				catch (Exception ex) 
				{ 
					cErrlog.Log(ex); 
				}
			}

			private void saveFractalDimensions()
			{
				SaveFileDialog saveDialog1 = new SaveFileDialog();
				string sFilename;
				StringBuilder sbOutput = new StringBuilder(80);
				try
				{

					saveDialog1.Title = "Save Fractal Dimensions";
					saveDialog1.Filter = "Fractal Files (*.txt)|*.txt";
					DialogResult result = saveDialog1.ShowDialog();
					if (result == System.Windows.Forms.DialogResult.OK)
					{
						//create output string
						sbOutput.AppendLine(this.Width.ToString());
						sbOutput.AppendLine(this.Height.ToString());
						MultiPt topLeft = new MultiPt(0.0, 0.0);
						MultiPt bottomRight = new MultiPt((double)_plot.PlotRect.Width, (double)_plot.PlotRect.Height);
						//coordinates with as many digits as the view needs (at least 28, like the old decimal format)
						int digits = Math.Max(28, MultiRect.DigitsFor(_plot.ComplexRect.width));
						//left = x
						sbOutput.AppendLine(_plot.ComplexPt(topLeft).xB.ToString(digits));
						//top = y
						sbOutput.AppendLine(_plot.ComplexPt(topLeft).yB.ToString(digits));
						//right
						sbOutput.AppendLine(_plot.ComplexPt(bottomRight).xB.ToString(digits));
						//bottom
						sbOutput.AppendLine(_plot.ComplexPt(bottomRight).yB.ToString(digits));
						
						//Series Data
						sbOutput.AppendLine(_series.SavePath);
						sbOutput.AppendLine(_series.SavePrefix);
						sbOutput.AppendLine(_series.Extension);
						sbOutput.AppendLine(_series.NextSaveNum.ToString());
						sbOutput.AppendLine(_series.ZoomVal.ToString());
						sbOutput.AppendLine(_series.ZoomCenter.xB.ToString(digits));
						sbOutput.AppendLine(_series.ZoomCenter.yB.ToString(digits));

						//write data 
						sFilename = saveDialog1.FileName;
						using (StreamWriter outfile = new StreamWriter(sFilename))
						{
							outfile.Write(sbOutput.ToString());
						}

					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void loadFractalDimensions()
			{
				//loads size and fractal dimensions from previous save file
				OpenFileDialog openDialog;
				int wd, ht;
				BigFloat top, left, bottom, right;
				string sLine;

				try
				{
					if (_plot.RenderStatus == eRenderStatus.Render_InProgress)
						return; //don't interrupt current render

					openDialog = new OpenFileDialog();
					openDialog.Title = "Open Fractal Data";
					openDialog.Filter = "Fractal Files (*.txt)|*.txt|All Files (*.*)|*.*";
					if (openDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
					{   //user selected file to open
						using (StreamReader sr = new StreamReader(openDialog.FileName))
						{
							//width
							sLine = sr.ReadLine();
							int.TryParse(sLine, out wd);
							if (wd <= 0) return;

							//height
							sLine = sr.ReadLine();
							int.TryParse(sLine, out ht);
							if (ht <= 0) return;

							//coordinates: any number of digits; the old -0.000000000000000000000000000e000 format still reads

							//left
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (!BigFloat.TryParseCulture(sLine, out left)) return;

							//top
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (!BigFloat.TryParseCulture(sLine, out top)) return;

							//right
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (!BigFloat.TryParseCulture(sLine, out right)) return;

							//bottom
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (!BigFloat.TryParseCulture(sLine, out bottom)) return;

							//Set frmMain dimensions
							Log.Info(string.Format("Setting frmMain to ({0},{1})", wd, ht));
							this.Size = new Size(wd, ht);
							_plot.ResetPlotSize(picFractal.Width, picFractal.Height);

							//Set bounds of plot (corner in arbitrary precision, size in double)
							double width = (right - left).ToDouble();
							double height = (top - bottom).ToDouble();
							Log.Info(string.Format("Setting Complex Boundary to TopLeft = ({0},{1}), Size({2},{3})",
								left, top, width, height));
							MultiRect newBoundary = new MultiRect();
							newBoundary.x0B = left;
							newBoundary.y0B = top;
							newBoundary.width = width;
							newBoundary.height = height;

							//a view deeper than double or decimal can show needs perturbation
							double size = Math.Max(Math.Abs(left.ToDouble()), Math.Abs(top.ToDouble()));
							if (_plot.DataType != eDataType.Perturbation &&
								Math.Abs(width) < 1e-13 * size)
							{
								Log.Info("Deep view: switching to Perturbation");
								setDataType(eDataType.Perturbation);
							}
							_plot.ResetPlotBoundary(newBoundary);

							//Series Data
							//SavePath
							sLine = sr.ReadLine();
							if (sLine == null) return;
							_series.SavePath = sLine;

							//SavePrefix
							sLine = sr.ReadLine();
							if (sLine == null) return;
							_series.SavePrefix = sLine;

							//Extension
							sLine = sr.ReadLine();
							if (sLine == null) return;
							_series.Extension = sLine;

							//NextSaveNum
							sLine = sr.ReadLine();
							if (sLine == null) return;
							int nextNum;
							int.TryParse(sLine, out nextNum);
							_series.NextSaveNum = nextNum;

							//ZoomVal
							sLine = sr.ReadLine();
							if (sLine == null) return;
							double zoom;
							double.TryParse(sLine, out zoom);
							_series.ZoomVal = zoom;

							//ZoomCenter.xD
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (BigFloat.TryParseCulture(sLine, out BigFloat x))
								_series.ZoomCenter.xB = x;

							//ZoomCenter.yD
							sLine = sr.ReadLine();
							if (sLine == null) return;
							if (BigFloat.TryParseCulture(sLine, out BigFloat y))
								_series.ZoomCenter.yB = y;

						}
					}

				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			//Benchmark
			private void benchTimer_Tick(object sender, EventArgs e)
			{
				//waits for each render to finish, records its time, then starts the next one
				try
				{
					if (!_benchResultReady || _plot.RenderStatus != eRenderStatus.Render_Finished)
						return;
					_benchResultReady = false;

					double ms = _plot.LastRenderTime.TotalMilliseconds;
					if (_benchRendersDone > 0)		//render 0 of each phase is the warm-up
						_benchTimesMs.Add(ms);
					Log.Info("Bench {0}: render {1}: {2:0} ms on {3}{4}", _benchPhases[_benchPhase].view, _benchRendersDone,
						ms, _plot.LastEngine, _benchRendersDone == 0 ? " (warm-up)" : "");
					_benchRendersDone++;

					if (_benchTimesMs.Count < Program.BenchRuns)
					{
						//render the same view again
						_recalcAll = true;
						RenderNextPlot();
						return;
					}

					//phase done: write its line
					var phase = _benchPhases[_benchPhase];
					string diff = "";
					if (_benchCpuSnapshots.TryGetValue(phase.view, out int[][] firstSnapshot))
					{
						//compare with this view's first phase (CPU Double, or scalar perturbation for the deep view)
						long diffs = _plot.CountDifferences(firstSnapshot);
						double total = (double)picFractal.Width * picFractal.Height;
						diff += string.Format(System.Globalization.CultureInfo.InvariantCulture,
							"  differs from {0} {1} px ({2:0.000}%)", _benchSnapshotEngine[phase.view], diffs, 100.0 * diffs / total);
					}
					else
					{
						_benchCpuSnapshots[phase.view] = _plot.SnapshotIterations();
						_benchSnapshotEngine[phase.view] = "CPU " + phase.type +
							(phase.type == eDataType.Perturbation ? " " + MandelPerturb.Description : "");
					}
					writeBenchResults(phase.view, diff);

					//next phase (skip GPU phases when there's no GPU)
					do { _benchPhase++; }
					while (_benchPhase < _benchPhases.Length &&
						((_benchPhases[_benchPhase].mode != eGpuMode.Off && !MandelGpu.IsAvailable) ||
						 (_benchPhases[_benchPhase].lanes >= 8 && MandelPerturb.HardwareLanes < 8) ||
						 (_benchPhases[_benchPhase].lanes == 4 && MandelPerturb.HardwareLanes < 4)));
					if (_benchPhase >= _benchPhases.Length)
					{
						_benchTimer.Stop();
						this.Close();
						return;
					}

					var next = _benchPhases[_benchPhase];
					_plot.GpuMode = next.mode;
					setDataType(next.type);
					MandelPerturb.ForceLanes = next.lanes;
					_benchTimesMs.Clear();
					_benchRendersDone = 0;
					if (next.view != phase.view)
					{
						//new view (that first render is the phase's warm-up)
						MultiRect viewRect = next.view == "zoom" ? BENCH_ZOOM_RECT : next.view == "deep" ? BENCH_DEEP_RECT : _benchFullRect;
						MultiRect copy = new MultiRect();
						copy.Copy(viewRect);		//the plot changes the rectangle it is given
						_plot.ResetPlotBoundary(copy);
					}
					else
					{
						_recalcAll = true;
						RenderNextPlot();
					}
				}
				catch (Exception ex)
				{
					cErrlog.Log(ex);
					_benchTimer.Stop();
					this.Close();
				}
			}

			private void writeBenchResults(string viewName, string diff)
			{
				//appends one line per benchmark phase to "MtFract bench.txt" next to the exe
				double best = double.MaxValue, total = 0;
				foreach (double ms in _benchTimesMs)
				{
					best = Math.Min(best, ms);
					total += ms;
				}
				double avg = total / _benchTimesMs.Count;
				double mpix = (double)picFractal.Width * picFractal.Height / 1e6;
#if DEBUG
				string config = "Debug";
#else
				string config = "Release";
#endif
				string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
					"{0:yyyy-MM-dd HH:mm:ss}  view {16}  {1}  .NET {2}  {3} cores  {4}x{5}  {6} iter  {7}  {8} x{9}  {10}  best {11:0.0} ms  avg {12:0.0} ms  {13:0.00} MPix/s  runs [{14}]  checksum {15:X16}  engine {17}{18}",
					DateTime.Now, config, Environment.Version, Environment.ProcessorCount,
					picFractal.Width, picFractal.Height, _params.NumIter, _plot.DataType,
					_colors.CycleType, _colors.CycleFactor, Path.GetFileName(_colors.ColorFile),
					best, avg, mpix / (best / 1000.0),
					string.Join(", ", _benchTimesMs.ConvertAll(ms => ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))),
					_plot.IterationChecksum(), viewName, _plot.LastEngine, diff);
				string file = Path.Combine(AppContext.BaseDirectory, "MtFract bench.txt");
				File.AppendAllText(file, line + Environment.NewLine);
				Log.Info("Bench: " + line);
			}

			private void useGpuMenuItem_CheckedChanged(object sender, EventArgs e)
			{
				//Options > Use GPU: GPU for shallow views (Auto), or CPU only
				if (_plot != null)
				{
					_plot.GpuMode = _useGpuMenuItem.Checked ? eGpuMode.Auto : eGpuMode.Off;
					Log.Info("Use GPU: {0}", _useGpuMenuItem.Checked);
				}
			}

			private void smoothMenuItem_CheckedChanged(object sender, EventArgs e)
			{
				//Options > Smooth coloring: recolor if the picture already has fractions, otherwise render it again
				if (_plot == null) return;
				bool on = _smoothMenuItem.Checked;
				_plot.Smooth = on;
				Log.Info("Smooth coloring: {0}", on);
				if (!on || _plot.HasFractions)
				{
					_plot.Recolor();
				}
				else
				{
					_recalcAll = true;
					RenderNextPlot();
				}
			}

			//Event Handlers
			private void plotFinished(object sender, EventArgs e)
			{
				//Plot has finished rendering Mandelbrot set (runs on a worker thread)
				//the UI-thread part resets the pan, redraws and saves the picture
				updatePlotInfoInUiThread();

				//change status
				_plot.RenderStatus = eRenderStatus.Render_Finished;
			}

			/// <summary>
			/// Shrinks the picture (keeping its aspect ratio) if the window, with its border, title bar
			/// and toolbar, would not fit the screen's working area (e.g. 1920x1080 on a 1080p monitor).
			/// </summary>
			private void fitPlotToScreen(int picTop, ref int plotWidth, ref int plotHeight)
			{
				Rectangle work = Screen.FromControl(this).WorkingArea;
				Size frame = this.Size - this.ClientSize;	//border + title bar
				int maxWidth = work.Width - frame.Width;
				int maxHeight = work.Height - frame.Height - picTop;
				double scale = Math.Min(1.0, Math.Min((double)maxWidth / plotWidth, (double)maxHeight / plotHeight));
				if (scale < 1.0)
				{
					plotWidth = (int)(plotWidth * scale) & ~1;
					plotHeight = (int)(plotHeight * scale) & ~1;
					Log.Info(string.Format("Default picture shrunk to {0}x{1} to fit the screen", plotWidth, plotHeight));
				}
			}

			/// <summary>
			/// Title bar: picture size plus total magnification relative to the home view.
			/// </summary>
			private void updateTitle()
			{
				string s = string.Format("MTFrac ({0},{1})", picFractal.Width, picFractal.Height);
				if (_plot != null)
					s += "   Zoom " + Plot.FormatMagnification(_plot.Magnification);
				this.Text = s;
			}

			/// <summary>
			/// Plotting has finished: update time, set title, save file
			/// </summary>
			private void updatePlotInfoInUiThread()
			{
				if (this.InvokeRequired)
				{
					this.BeginInvoke(new System.Windows.Forms.MethodInvoker(() => updatePlotInfoInUiThread()));
				}
				else
				{
					//invalidate picture to draw it
					resetPanRect();

					lblRenderTime.Text = renderTimeString();
					updateTitle();
					Log.Info("Render took {0} ({1:0} ms)", lblRenderTime.Text, _plot.LastRenderTime.TotalMilliseconds);
					_benchResultReady = true;
					lblFileName.Text = _series.NextSaveFileShort;

					//save file if we are rendering Series
					if (_series.ZoomType != eZoomType.Manual)
					{
						picFractal.Refresh();	//draw the finished plot into bmpScreen before saving it
						saveNextPic();
					}
				}
			}

		#endregion //Methods


	}
}
