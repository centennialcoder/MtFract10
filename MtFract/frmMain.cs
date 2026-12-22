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
			private Bitmap bmpScreen;		//the picture at its full size (what gets saved)
			private Size _picSize;			//size of the picture being rendered; picFractal only shows it
			private Size _lockedSize;		//fixed picture size; empty = same as the window
			private ToolStripMenuItem _picSizeMenuItem;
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
			//bla: bilinear approximation (not bit-identical, so its line reports how many pixels differ).
			//deep121g: Mark's 121G Seahorse view (MandelPic2566.png) at its own size and iterations, see BENCH_121G.
			//aa: adaptive anti-aliasing samples per side (0 = off); the time then includes it, the counts compared don't.
			//GPU modes on the deep views: DeepDouble / DeepFloat force perturbation on the GPU, Auto is what Use GPU does.
			//(deep121g without the slow BLA-forced and GPU double phases, whose results are in plan.md parts 3 and 5)
			private static readonly (string view, eGpuMode mode, eDataType type, int lanes, int bla, int aa)[] _benchPhases =
			{
				("full", eGpuMode.Off, eDataType.Double, 0, 0, 0), ("zoom", eGpuMode.Off, eDataType.Double, 0, 0, 0),
				("full", eGpuMode.Always, eDataType.Double, 0, 0, 0), ("zoom", eGpuMode.Always, eDataType.Double, 0, 0, 0),
				("full", eGpuMode.AlwaysDouble, eDataType.Double, 0, 0, 0), ("zoom", eGpuMode.AlwaysDouble, eDataType.Double, 0, 0, 0),
				("deep", eGpuMode.Off, eDataType.Perturbation, 1, 0, 0), ("deep", eGpuMode.Off, eDataType.Perturbation, 4, 0, 0),
				("deep", eGpuMode.Off, eDataType.Perturbation, 8, 0, 0), ("deep", eGpuMode.Off, eDataType.Perturbation, 16, 0, 0),
				("deep", eGpuMode.Off, eDataType.Perturbation, 0, 1, 0), ("deep", eGpuMode.Off, eDataType.Perturbation, 0, 2, 0),
				("deep", eGpuMode.DeepDouble, eDataType.Perturbation, 0, 0, 0), ("deep", eGpuMode.DeepFloat, eDataType.Perturbation, 0, 0, 0),
				("deep", eGpuMode.Off, eDataType.Perturbation, 0, 0, 4), ("deep", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 4),
				("deep121g", eGpuMode.Off, eDataType.Perturbation, 0, 0, 0), ("deep121g", eGpuMode.Off, eDataType.Perturbation, 0, 1, 0),
				("deep121g", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 0),
				("deep121g", eGpuMode.Off, eDataType.Perturbation, 0, 0, 2), ("deep121g", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 2),
				("deep121g", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 4),
				("deep4e28", eGpuMode.Off, eDataType.Perturbation, 0, 0, 0), ("deep4e28", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 0),
				("deep4e28", eGpuMode.Auto, eDataType.Perturbation, 0, 0, 2),
			};

			//Benchmark view 4 (deep121g): the last frame of Mark's Seahorse01 zoom (MandelPic2566.png, 28 Nov 2026),
			//121G magnification, 65,536 iterations, at the picture's own 3828x1994. Slow without BLA, so it runs
			//at most BENCH_121G_RUNS timed renders. Run it alone with:  MtFract.exe --bench 2 deep121g
			private const string BENCH_121G_RE = "-0.749771784886510915299";
			private const string BENCH_121G_IM = "0.02468144854426743927646";
			private const double BENCH_121G_HEIGHT = 2.141162336730586E-11;
			private const int BENCH_121G_WIDTH = 3828, BENCH_121G_PIC_HEIGHT = 1994, BENCH_121G_ITER = 65536;
			private const int BENCH_121G_RUNS = 2;

			//Benchmark view 5 (deep4e28): Mark's back6 zoom (back6-6635.png, 16 Dec 2026), 4.34e28 magnification and
			//1,048,576 iterations, at a third of its size: the pixel spacing (about 9e-32) is below 1e-30, where the GPU
			//needs its scaled deltas (MandelGpu.DeltaScaleExp). One timed render. Alone:  MtFract.exe --bench 1 deep4e28
			private const string BENCH_4E28_RE = "0.3705849787205149133609404223794959640634";
			private const string BENCH_4E28_IM = "0.09180587735109193594414829655670330390511";
			private const double BENCH_4E28_HEIGHT = 5.993299579213589E-29;
			private const int BENCH_4E28_WIDTH = 1280, BENCH_4E28_PIC_HEIGHT = 666, BENCH_4E28_ITER = 1048576;

			//Options > Use GPU menu item
			private ToolStripMenuItem _useGpuMenuItem;

			//Options > Precision > Perturbation (deep zoom) menu item
			private ToolStripMenuItem _perturbationMenuItem;

			//Options > Smooth coloring menu item
			private ToolStripMenuItem _smoothMenuItem;

			//Options > Precision > Bilinear approximation menu item
			private ToolStripMenuItem _blaMenuItem;

			//adaptive anti-aliasing (AA toolbar button) and Options > Anti-aliasing samples
			private bool _aaOn;
			private ToolStripMenuItem _aaSamplesMenuItem;

			//toolbar Play/Pause for the zoom series
			private ToolStripButton _btnSeries;
			private bool _seriesPauseRequested;					//stop after the frame being rendered is saved
			private eZoomType _seriesResumeType = eZoomType.SeriesIn;	//series type Play starts

			//settings.json (null in benchmark mode): preferences and the last rendered picture
			private AppSettings _settings;
			private Bitmap _lastRenderBmp;		//picture of settings.json's LastFractal, written to last.png on exit
			private bool _applying;		//applying a fractal file: menu handlers must not recolor or render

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
						//"Window Size" menu after Options; its items are rebuilt each time it opens
						_picSizeMenuItem = new ToolStripMenuItem("Window Size");
						_picSizeMenuItem.DropDownItems.Add(new ToolStripMenuItem());	//so it opens
						_picSizeMenuItem.DropDownOpening += picSizeMenuItem_DropDownOpening;
						menuMain.Items.Insert(menuMain.Items.IndexOf(optionsToolStripMenuItem) + 1, _picSizeMenuItem);
						menuMain.PerformLayout();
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
						_picSize = picFractal.Size;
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
						_params.PanRect = new MultiRect(0, 0, (double)_picSize.Width, (double)_picSize.Height);
						_params.WindowSize = _picSize;		//shown as Picture Size in Parameters
						_params.ZoomVal = 1.0d;

						//forms
						_frmSeries = createSeriesForm();
						_frmSeries.Hide();
						_frmParams = new frmParameters(_params, this);
						_frmParams.Hide();
						_frmColorMap = new frmColorMap(_colors);
						_frmColorMap.Hide();
						updateTitle();
						lblFileName.Text = _series.NextSaveFile;

						//create plot
						_plot = new Plot(_picSize.Width, _picSize.Height, DEFAULT_ITERATIONS, _colors);

						//Create Screen Bitmap
						bmpScreen = new Bitmap(_picSize.Width, _picSize.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
						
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
						//Options > Use GPU: on when there is a GPU (set again from settings.json below); off in the benchmark
						//(in benchmark mode DirectX is left alone until the GPU phases)
						bool gpuOk = (Program.BenchRuns > 0) || MandelGpu.IsAvailable;
						_useGpuMenuItem = new ToolStripMenuItem();
						_useGpuMenuItem.CheckOnClick = true;
						_useGpuMenuItem.Enabled = gpuOk;
						_useGpuMenuItem.Checked = gpuOk && Program.BenchRuns == 0;
						_useGpuMenuItem.ToolTipText = "Render on the GPU in single precision: shallow views directly, deep views (down to 1e-45) " +
							"by perturbation, including anti-aliasing (much faster; only pixels in chaotic filaments may differ)";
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

						//Options > Precision > Bilinear approximation: on by default (the benchmark phases set it themselves)
						_blaMenuItem = new ToolStripMenuItem();
						_blaMenuItem.Text = "Bilinear approximation (very deep zooms)";
						_blaMenuItem.ToolTipText = "Perturbation skips most iterations of very deep views (below about 1e-20); " +
							"used only where a quick sample shows it is faster";
						_blaMenuItem.CheckOnClick = true;
						_blaMenuItem.Checked = (Program.BenchRuns == 0);
						_plot.UseBla = _blaMenuItem.Checked;
						_blaMenuItem.CheckedChanged += (s, ev) =>
						{
							_plot.UseBla = _blaMenuItem.Checked;
							Log.Info("Bilinear approximation: {0}", _blaMenuItem.Checked);
						};
						precisionToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
						precisionToolStripMenuItem.DropDownItems.Add(_blaMenuItem);

						//progress in the title bar, updated once a second
						var statusTimer = new System.Windows.Forms.Timer(this.components);
						statusTimer.Interval = 1000;
						statusTimer.Tick += statusTimer_Tick;
						statusTimer.Start();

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


						Log.Info("Initial plot {0}x{1}, {2} iterations, {3} x{4}, SIMD {5}", _picSize.Width, _picSize.Height,
							DEFAULT_ITERATIONS, DEFAULT_CYCLE_TYPE, DEFAULT_CYCLE_FACTOR, MandelSimd.Description);
						//the last rendered picture from settings.json, or the whole set
						_settings = (Program.BenchRuns > 0) ? null : AppSettings.Load();
						//Use GPU is this computer's setting: the user's last choice, else on if there is a GPU
						if (_settings?.UseGpu != null && _useGpuMenuItem.Enabled)
							_useGpuMenuItem.Checked = _settings.UseGpu.Value;
						this.FormClosing += (s, ev) => { try { saveSettingsOnExit(); } catch (Exception ex) { cErrlog.Log(ex); } };
						//a fixed picture size from last time, whatever size this screen is
						if (_settings?.PictureWidth >= 16 && _settings.PictureHeight >= 16)
						{
							var size = new Size(_settings.PictureWidth.Value, _settings.PictureHeight.Value);
							lockPictureSize(size);
							//the window: as much of that size as fits this screen
							int winWidth = size.Width, winHeight = size.Height;
							fitPlotToScreen(picTop, ref winWidth, ref winHeight);
							this.ClientSize = new Size(winWidth, picTop + winHeight);
							CenterToScreen();
						}
						if (_settings == null || !restoreSettings())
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
						if (this.WindowState == FormWindowState.Minimized) return;	//no client area: keep the picture as it is

						//picFractal fills the client area below the toolbar, rounded down to even sizes
						//(H.264/H.265 in yuv420p, the usual ffmpeg video format, needs an even width and height)
						picWd = Math.Max(10, this.ClientSize.Width) & ~1;
						picHt = Math.Max(10, this.ClientSize.Height - picFractal.Top) & ~1;
						if (picFractal.Width != picWd || picFractal.Height != picHt)
							picFractal.Size = new Size(picWd, picHt);
						Log.Info("picFractal size now ({0},{1})", picWd, picHt);

						//a fixed picture size is only shown at a different scale
						if (_lockedSize.IsEmpty)
							setRenderSize(new Size(picWd, picHt));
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

						//mouse position in the picture (e is relative to the form)
					Point zoomPt = picturePoint(new Point(e.X - picFractal.Left, e.Y - picFractal.Top));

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
						//Start of drag operation (in picture pixels)
						_down = picturePoint(e.Location);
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
							MultiPt PlotIdx = plotPt(picturePoint(e.Location));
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
						Point up = picturePoint(e.Location);
						_params.PanRect.x0 = _params.PanRect.x0 + up.X - _down.X;
						_params.PanRect.y0 = _params.PanRect.y0 + up.Y - _down.Y;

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
						Point pt = picturePoint(e.Location);
						if (pt.Equals(_mousePt)) { return; }

						//Get Point Mouse is over
						_mousePt = pt;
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
							_move.X = pt.X - _down.X;
							_move.Y = pt.Y - _down.Y;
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
					Rectangle view = viewRect();
					if (view.Size == bmpScreen.Size)
						e.Graphics.DrawImage(bmpScreen, view.X, view.Y, view.Width, view.Height);
					else
					{	//fixed size: scaled to fit the window
						e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
						e.Graphics.DrawImage(bmpScreen, view);
					}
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
					openFractal();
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
					saveFractal();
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
						_frmSeries = createSeriesForm();
					}
					
					_series.AntiAlias = currentAa();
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
						if (idx.x < 0 || idx.y < 0 || idx.x >= _picSize.Width || idx.y >= _picSize.Height)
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

					//every frame of a series is the same size, even if the window is resized or moved
					if (_series.ZoomType != eZoomType.Manual && _lockedSize.IsEmpty)
						lockPictureSize(_picSize);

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
				_params.PanRect.width = _picSize.Width;
				_params.PanRect.height = _picSize.Height;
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
					MultiPt CenterPt = new MultiPt(_picSize.Width / 2.0, _picSize.Height / 2.0);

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
						_plot = new Plot(_picSize.Width, _picSize.Height, DEFAULT_ITERATIONS, _colors);
					}

					//check if anything changed
					if ((_params.ZoomVal == 1.0) &&
						(_params.PanRect.topLeft.x == 0d) &&
						(_params.PanRect.topLeft.y == 0d) &&
						(_params.PanRect.width == _picSize.Width) &&
						(_params.PanRect.height == _picSize.Height) &&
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
							bmpDouble = new Bitmap(_plot.BmpPlot, 2 * _picSize.Width, 2 * _picSize.Height);
						}
					}


					//Get graphics object to draw on bmpScreen
					scrGraphics = Graphics.FromImage(bmpScreen);
					scrGraphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;

					//modify by mouse selected panRect if we are not rendering
					if (_plot.RenderStatus == eRenderStatus.Render_Finished)
					{
						//all black
						scrGraphics.FillRectangle(Brushes.Black, 0, 0, _picSize.Width, _picSize.Height);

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
						scrGraphics.DrawImage(bmpDouble, 0, 0, _picSize.Width, _picSize.Height);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

		  //GUI ViewModel
			private void setAA(bool aaOn)
			{
				//AA button: on/off with the current sample count, applied to the picture right away
				if (_plot == null) return;
				setAaState(aaOn, _plot.AaSamples);
				_plot.Recolor();
				Log.Info("Adaptive anti-aliasing: {0} ({1}x{1})", aaOn, _plot.AaSamples);
			}

			/// <summary>
			/// Sets anti-aliasing on/off and its N x N sample count: plot, AA button and Options menu (no recolor).
			/// Adaptive: extra samples only where neighboring colors differ (the plot stays at screen size,
			/// so _isAa and the old full 2x2 supersampled plot are no longer used).
			/// </summary>
			private void setAaState(bool aaOn, int samples)
			{
				_aaOn = aaOn;
				btnAA.Image = toolStrip1.ImageList.Images[toolStrip1.ImageList.Images.IndexOfKey(aaOn ? "AA" : "notAA")];
				if (_plot == null) return;
				_plot.AaSamples = samples;		//clamped to 2-8
				_plot.AdaptiveAa = aaOn;
				if (_aaSamplesMenuItem != null)
					foreach (ToolStripItem other in _aaSamplesMenuItem.DropDownItems)
						if (other is ToolStripMenuItem mi) mi.Checked = (mi.Tag is int n && n == _plot.AaSamples);
			}

			private void aaSamplesMenuItem_Click(object sender, EventArgs e)
			{
				//Options > Anti-aliasing samples: N x N samples on refined pixels
				if (_plot == null || !(sender is ToolStripMenuItem item) || !(item.Tag is int n)) return;
				setAaState(_aaOn, n);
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
					saveImage(SaveName, format);

				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void saveNextPic()
			{
				try
				{
					Log.Info("Saving " + _series.NextSaveFile);
					saveImage(_series.NextSaveFile, _series.Format);
					Log.Info("{0} saved.", _series.NextSaveFile);
					_series.IncrementSaveNum();
				}
				catch (Exception ex) 
				{ 
					cErrlog.Log(ex); 
				}
			}

			#region Fractal files (.mtfract JSON), settings.json, export

			private const string FRACTAL_FILTER =
				"MtFract files (*.mtfract, *.png, *.txt)|*.mtfract;*.png;*.txt|MtFract fractal (*.mtfract)|*.mtfract|" +
				"Pictures saved by MtFract (*.png)|*.png|Old MtFract files (*.txt)|*.txt|All files (*.*)|*.*";

			private static string ColorMapsFolder => Path.Combine(AppContext.BaseDirectory, "ColorMaps");

			/// <summary>Current anti-aliasing as 0 (off) or N for N x N.</summary>
			private int currentAa() => _aaOn ? _plot.AaSamples : 0;

			private static FractalFile.AntiAliasInfo aaInfo(int aa, int samplesWhenOff) =>
				new FractalFile.AntiAliasInfo { Enabled = aa > 0, Samples = aa > 0 ? aa : samplesWhenOff };

			/// <summary>
			/// Everything needed to render the current picture again, and (optionally) the zoom series settings.
			/// </summary>
			private FractalFile buildFractalFile(bool includePicture, bool includeSeries)
			{
				var f = new FractalFile();
				if (includePicture)
				{
					Rectangle pr = _plot.PlotRect;
					MultiRect r = _plot.ComplexRect;
					//exact center (corner + half the size), with the width worked out the same way applyFractal does
					//(the plot's own width can differ in the last bit), so saving and reopening never moves the view
					double halfWidth = r.height * pr.Width / pr.Height / 2.0;
					MultiPt center = new MultiPt(r.x0B + BigFloat.FromDouble(halfWidth), r.y0B - BigFloat.FromDouble(r.height / 2.0));
					int digits = FractalFile.DigitsForView(r.height);
					f.Picture = new FractalFile.PictureInfo { Width = pr.Width, Height = pr.Height };
					f.View = new FractalFile.ViewInfo
					{
						CenterRe = FractalFile.ToPlain(center.xB, digits),
						CenterIm = FractalFile.ToPlain(center.yB, digits),
						Height = r.height,
						Magnification = Plot.FormatMagnification(_plot.Magnification),
					};
					f.Render = new FractalFile.RenderInfo
					{
						MaxIterations = _plot.numIterations,
						Precision = _plot.DataType.ToString(),
						Gpu = _useGpuMenuItem.Checked,
						Smooth = _smoothMenuItem.Checked,
						AntiAlias = aaInfo(currentAa(), _plot.AaSamples),
						Bla = _blaMenuItem.Checked,
					};
					string palette = FractalFile.ColorInfo.PaletteText(_colors.ColorMap);
					f.Colors = new FractalFile.ColorInfo
					{
						Map = colorMapReference(_colors.ColorFile),
						Cycling = _colors.CycleType.ToString(),
						Factor = _colors.CycleFactor,
						Start = _colors.CycleStart,
						Palette = palette,
					};
				}
				if (includeSeries)
					f.ZoomSeries = seriesInfo(_series.ZoomType != eZoomType.Manual ? _series.ZoomType : _seriesResumeType, currentAa());
				return f;
			}

			private FractalFile.ZoomSeriesInfo seriesInfo(eZoomType type, int aa)
			{
				int digits = Math.Min(400, Math.Max(FractalFile.DigitsForView(_plot.ComplexRect.height),
					Math.Max(_series.ZoomCenter.xB.SignificantDigits, _series.ZoomCenter.yB.SignificantDigits) - 8));	//-8: not the parse's binary rounding tail
				return new FractalFile.ZoomSeriesInfo
				{
					Type = type == eZoomType.SeriesOut ? "ZoomOut" : type == eZoomType.SeriesPan ? "Pan" : "ZoomIn",
					Factor = _series.ZoomVal,
					CenterRe = FractalFile.ToPlain(_series.ZoomCenter.xB, digits),
					CenterIm = FractalFile.ToPlain(_series.ZoomCenter.yB, digits),
					PanPixels = _series.PanPix,
					Folder = _series.SavePath,
					Prefix = _series.SavePrefix,
					NextNumber = _series.NextSaveNum,
					ImageFormat = (_series.Extension ?? ".png").TrimStart('.'),
					AntiAlias = aaInfo(aa, _plot.AaSamples),
				};
			}

			/// <summary>Just the file name for maps in the ColorMaps folder, otherwise the full path.</summary>
			private static string colorMapReference(string file)
			{
				if (string.IsNullOrEmpty(file)) return null;
				try
				{
					string dir = Path.GetDirectoryName(Path.GetFullPath(file));
					if (string.Equals(dir?.TrimEnd('\\'), Path.GetFullPath(ColorMapsFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
						return Path.GetFileName(file);
				}
				catch (Exception) { }
				return file;
			}

			private static string resolveColorMap(string map)
			{
				if (string.IsNullOrWhiteSpace(map)) return null;
				if (Path.IsPathRooted(map) && File.Exists(map)) return map;
				string inFolder = Path.Combine(ColorMapsFolder, Path.GetFileName(map));
				return File.Exists(inFolder) ? inFolder : null;
			}

			/// <summary>
			/// Applies a fractal file: picture size, render settings, colors, zoom series and view (any may be missing),
			/// then renders it. Returns false if nothing was applied (a render is still running).
			/// </summary>
			/// <param name="preview">A saved picture of this view (from a PNG), shown while it renders; null for none.</param>
			private bool applyFractal(FractalFile f, bool interactive, Image preview = null)
			{
				if (_plot.RenderStatus == eRenderStatus.Render_InProgress)
				{
					if (interactive)
						MessageBox.Show(this, "Please wait for the current render to finish (or stop it with Calculate > Stop).",
							"MtFract", MessageBoxButtons.OK, MessageBoxIcon.Information);
					return false;
				}

				_applying = true;
				try
				{
					//picture size first: the view's width follows from it
					if (f.Picture != null && f.Picture.Width >= 16 && f.Picture.Height >= 16)
						setPictureSize(f.Picture.Width, f.Picture.Height);

					if (f.Render != null)
					{
						if (f.Render.MaxIterations > 0)
							setIterations(f.Render.MaxIterations);
						if (Enum.TryParse(f.Render.Precision, true, out eDataType dt) &&
							(dt == eDataType.Double || dt == eDataType.Perturbation))
							setDataType(dt);
						//f.Render.Gpu is not applied: Use GPU belongs to this computer (settings.json), not the picture
						_smoothMenuItem.Checked = f.Render.Smooth;
						_plot.Smooth = f.Render.Smooth;
						_blaMenuItem.Checked = f.Render.Bla ?? true;
						_plot.UseBla = _blaMenuItem.Checked;
						if (f.Render.AntiAlias != null)
							setAaState(f.Render.AntiAlias.Enabled, f.Render.AntiAlias.Samples);
					}

					if (f.Colors != null)
						applyColors(f.Colors);

					if (f.ZoomSeries != null)
					{
						applyZoomSeries(f.ZoomSeries);
						//a zoom-only file carries the anti-aliasing for the series
						if (f.Render == null && f.ZoomSeries.AntiAlias != null)
							setAaState(f.ZoomSeries.AntiAlias.Enabled, f.ZoomSeries.AntiAlias.Samples);
					}

					if (f.View != null &&
						BigFloat.TryParseCulture(f.View.CenterRe, out BigFloat cRe) &&
						BigFloat.TryParseCulture(f.View.CenterIm, out BigFloat cIm) &&
						f.View.Height > 0 && !double.IsInfinity(f.View.Height))
					{
						Rectangle pr = _plot.PlotRect;
						double height = f.View.Height;
						double width = height * pr.Width / pr.Height;
						MultiRect rect = new MultiRect();
						rect.x0B = cRe - BigFloat.FromDouble(width / 2.0);
						rect.y0B = cIm + BigFloat.FromDouble(height / 2.0);
						rect.width = width;
						rect.height = height;

						//an old file without render settings: a view deeper than double can show needs perturbation
						double size = Math.Max(Math.Abs(cRe.ToDouble()), Math.Abs(cIm.ToDouble()));
						if (f.Render == null && _plot.DataType != eDataType.Perturbation && height < 1e-13 * Math.Max(size, 1e-300))
						{
							Log.Info("Deep view: switching to Perturbation");
							setDataType(eDataType.Perturbation);
						}

						Log.Info("Opening view: center ({0}, {1}), height {2}, {3}x{4}", f.View.CenterRe, f.View.CenterIm,
							height, pr.Width, pr.Height);
						resetPanRect();
						_move = new Point(0, 0);
						//show the saved picture right away (same shape only), so the render and the next zoom start from it
						if (preview != null && preview.Height > 0 &&
							Math.Abs((double)preview.Width / preview.Height - (double)pr.Width / pr.Height) < 0.02 * pr.Width / pr.Height)
							_plot.SetPreviewImage(preview);
						_plot.ForceTotalRecalc();
						_plot.ResetPlotBoundary(rect);		//starts the render
						_recalcAll = false;
					}
					else if (f.Render != null || f.Picture != null)
					{
						//new settings for the same view
						_recalcAll = true;
						RenderNextPlot();
					}
					else
					{
						//colors or anti-aliasing only
						_plot.Recolor();
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				finally { _applying = false; }
				updateTitle();
				return true;
			}

			/// <summary>Changes the size of the picture being rendered.</summary>
			private void setRenderSize(Size size)
			{
				if (size == _picSize) return;
				_picSize = size;
				resetPanRect();
				//shown as Picture Size in Parameters
				_params.WindowSize = size;
				_plot.ResetPlotSize(size.Width, size.Height);
				bmpScreen = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
				updateTitle();
				picFractal.Invalidate();
			}

			/// <summary>Fixes the picture size (empty = same as the window) and remembers it in settings.json.</summary>
			private void lockPictureSize(Size size)
			{
				_lockedSize = size;
				if (_settings != null)
				{
					_settings.PictureWidth = size.IsEmpty ? (int?)null : size.Width;
					_settings.PictureHeight = size.IsEmpty ? (int?)null : size.Height;
					_settings.Save();
				}
				setRenderSize(size.IsEmpty ? new Size(picFractal.Width, picFractal.Height) : size);
				updateTitle();
				Log.Info("Picture size {0}x{1}{2}", _picSize.Width, _picSize.Height, size.IsEmpty ? " (same as window)" : " (fixed)");
			}

			/// <summary>Where the picture is drawn in picFractal: all of it, or scaled to fit and centered.</summary>
			private Rectangle viewRect()
			{
				Size view = picFractal.Size;
				if (view == _picSize) return new Rectangle(Point.Empty, view);
				double scale = Math.Min((double)view.Width / _picSize.Width, (double)view.Height / _picSize.Height);
				int width = Math.Max(1, (int)Math.Round(_picSize.Width * scale));
				int height = Math.Max(1, (int)Math.Round(_picSize.Height * scale));
				return new Rectangle((view.Width - width) / 2, (view.Height - height) / 2, width, height);
			}

			/// <summary>A point in picFractal as a point in the picture.</summary>
			private Point picturePoint(Point p)
			{
				Rectangle r = viewRect();
				return new Point((int)Math.Floor((p.X - r.X) * (double)_picSize.Width / r.Width),
					(int)Math.Floor((p.Y - r.Y) * (double)_picSize.Height / r.Height));
			}

			private void picSizeMenuItem_DropDownOpening(object sender, EventArgs e)
			{
				//only between renders, and not in the middle of a series
				bool canChange = _plot.RenderStatus == eRenderStatus.Render_Finished && _series.ZoomType == eZoomType.Manual;
				ToolStripItemCollection items = _picSizeMenuItem.DropDownItems;
				items.Clear();
				void add(string text, Size size, bool isCurrent)
				{
					var mi = new ToolStripMenuItem(text) { Checked = isCurrent, Enabled = canChange };
					mi.Click += (s, ev) => choosePictureSize(size);
					items.Add(mi);
				}
				var uhd = new Size(3840, 2160);
				var hd = new Size(1920, 1080);
				add("4K (3840 x 2160)", uhd, _lockedSize == uhd);
				add("HD (1920 x 1080)", hd, _lockedSize == hd);
				add("Window Size", Size.Empty, _lockedSize.IsEmpty);
				//a size that came from an opened file or a zoom series
				if (!_lockedSize.IsEmpty && _lockedSize != uhd && _lockedSize != hd)
					add(string.Format("{0} x {1} (current)", _lockedSize.Width, _lockedSize.Height), _lockedSize, true);
			}

			/// <summary>Window Size menu: the current view is rendered again at the new size.</summary>
			private void choosePictureSize(Size size)
			{
				try
				{
					if (_plot.RenderStatus != eRenderStatus.Render_Finished) return;
					Size before = _picSize;
					FractalFile f = buildFractalFile(true, false);
					f.Picture = null;
					using (Bitmap preview = _plot.CopyPlotBitmap())
					{
						lockPictureSize(size);
						if (_picSize != before)
							applyFractal(f, true, preview);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			/// <summary>
			/// Sets the picture size (rounded down to even). The window is sized to match; if the size is already fixed
			/// or too big for this screen, the picture keeps the full size and the window shows it scaled down.
			/// </summary>
			private void setPictureSize(int width, int height)
			{
				width &= ~1;
				height &= ~1;
				int picTop = picFractal.Top;
				int fitWidth = width, fitHeight = height;
				fitPlotToScreen(picTop, ref fitWidth, ref fitHeight);
				if (!_lockedSize.IsEmpty || fitWidth != width || fitHeight != height)
				{
					lockPictureSize(new Size(width, height));
					return;
				}
				if (this.WindowState != FormWindowState.Normal)
					this.WindowState = FormWindowState.Normal;
				if (picFractal.Width == width && picFractal.Height == height) return;
				this.ClientSize = new Size(width, picTop + height);		//frmMain_Resize sizes the picture and the plot
				keepOnScreen();
			}

			/// <summary>Moves the window back onto its screen if part of it is off the working area.</summary>
			private void keepOnScreen()
			{
				Rectangle work = Screen.FromControl(this).WorkingArea;
				int x = Math.Max(work.Left, Math.Min(this.Left, work.Right - this.Width));
				int y = Math.Max(work.Top, Math.Min(this.Top, work.Bottom - this.Height));
				if (x != this.Left || y != this.Top)
					this.Location = new Point(x, y);
			}

			/// <summary>Selects the iteration limit (the toolbar list has powers of 4; other values are used exactly).</summary>
			private void setIterations(int maxIter)
			{
				int best = 0;
				long bestDiff = long.MaxValue;
				for (int i = 0; i < cboDepth.Items.Count; i++)
				{
					long d = Math.Abs((long)Math.Pow(4.0, MIN_DEPTH_EXP + i) - maxIter);
					if (d < bestDiff) { bestDiff = d; best = i; }
				}
				cboDepth.SelectedIndex = best;
				_params.NextMaxIter = maxIter;
				_params.NumIter = maxIter;
				_plot.numIterations = maxIter;
			}

			private void applyColors(FractalFile.ColorInfo c)
			{
				string map = resolveColorMap(c.Map);
				if (map != null)
				{
					_colors.ColorFile = map;
					_colors.LoadColorMap(map);
				}

				//the stored palette wins (the map file may have been edited since)
				Color[] pal = c.PaletteColors();
				if (pal != null)
				{
					bool ok = true;
					bool same = _colors.ColorMap != null && _colors.ColorMap.Length == pal.Length;
					for (int i = 0; same && i < pal.Length; i++)
						same = _colors.ColorMap[i].ToArgb() == pal[i].ToArgb();
					if (ok && !same)
					{
						_colors.ColorMap = pal;
						if (map == null) Log.Info("Color map {0} not found: using the colors stored in the file", c.Map);
					}
				}

				if (Enum.TryParse(c.Cycling, true, out Coloring.eCycleType ct))
					_colors.CycleType = ct;
				if (c.Factor > 0)
					_colors.CycleFactor = c.Factor;
				if (c.Start >= 1)
					_colors.CycleStart = c.Start;

				if (_frmColorMap != null && !_frmColorMap.IsDisposed)
					_frmColorMap.RefreshFromColoring();
			}

			/// <summary>Copies zoom series settings into _series (the series is not started).</summary>
			private eZoomType applyZoomSeries(FractalFile.ZoomSeriesInfo z)
			{
				eZoomType type = string.Equals(z.Type, "ZoomOut", StringComparison.OrdinalIgnoreCase) ? eZoomType.SeriesOut :
								 string.Equals(z.Type, "Pan", StringComparison.OrdinalIgnoreCase) ? eZoomType.SeriesPan :
								 eZoomType.SeriesIn;
				_seriesResumeType = type;
				if (z.Factor > 0) _series.ZoomVal = z.Factor;
				if (BigFloat.TryParseCulture(z.CenterRe, out BigFloat x) && BigFloat.TryParseCulture(z.CenterIm, out BigFloat y))
					_series.ZoomCenter = new MultiPt(x, y);
				if (z.PanPixels >= 0) _series.PanPix = z.PanPixels;
				if (!string.IsNullOrWhiteSpace(z.Folder)) _series.SavePath = z.Folder;
				if (z.Prefix != null) _series.SavePrefix = z.Prefix;
				if (z.NextNumber >= 0) _series.NextSaveNum = z.NextNumber;
				if (!string.IsNullOrWhiteSpace(z.ImageFormat)) _series.Extension = "." + z.ImageFormat.TrimStart('.');
				if (z.AntiAlias != null) _series.AntiAlias = z.AntiAlias.Enabled ? z.AntiAlias.Samples : 0;
				lblFileName.Text = _series.NextSaveFileShort;
				updateSeriesButton();
				return type;
			}

			/// <summary>Reads a file: .mtfract JSON, a PNG saved by MtFract, or the old .txt format. Shows a message on failure.</summary>
			private FractalFile readFractalFile(string path, IWin32Window owner)
			{
				try
				{
					FractalFile f = FractalFile.TryLoad(path) ?? readOldTxt(path);
					if (f == null)
						MessageBox.Show(owner, "This is not an MtFract file:\r\n" + path, "MtFract", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return f;
				}
				catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
				{
					MessageBox.Show(owner, ex.Message + "\r\n" + path, "MtFract", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return null;
				}
			}

			/// <summary>
			/// The old text format: window width and height, left, top, right, bottom, then (optionally) the series
			/// folder, prefix, extension, next number, zoom factor and center. Returns null if it isn't one.
			/// </summary>
			private FractalFile readOldTxt(string path)
			{
				string[] lines = File.ReadAllLines(path);
				if (lines.Length < 6) return null;
				if (!int.TryParse(lines[0], out int wd) || wd <= 0 || !int.TryParse(lines[1], out int ht) || ht <= 0) return null;
				if (!BigFloat.TryParseCulture(lines[2], out BigFloat left) || !BigFloat.TryParseCulture(lines[3], out BigFloat top) ||
					!BigFloat.TryParseCulture(lines[4], out BigFloat right) || !BigFloat.TryParseCulture(lines[5], out BigFloat bottom))
					return null;

				var f = new FractalFile();
				//the old file has the window size: take off the border, title bar and toolbar
				Size frame = this.Size - this.ClientSize;
				f.Picture = new FractalFile.PictureInfo
				{
					Width = Math.Max(16, wd - frame.Width),
					Height = Math.Max(16, ht - frame.Height - picFractal.Top),
				};
				BigFloat half = BigFloat.FromDouble(0.5);
				BigFloat cRe = (left + right) * half;
				BigFloat cIm = (top + bottom) * half;
				double height = (top - bottom).ToDouble();
				int digits = FractalFile.DigitsForView(height);
				f.View = new FractalFile.ViewInfo
				{
					CenterRe = FractalFile.ToPlain(cRe, digits),
					CenterIm = FractalFile.ToPlain(cIm, digits),
					Height = height,
				};

				if (lines.Length >= 13)
				{
					var z = new FractalFile.ZoomSeriesInfo { Type = "ZoomIn", Folder = lines[6], Prefix = lines[7], ImageFormat = lines[8] };
					if (int.TryParse(lines[9], out int next)) z.NextNumber = next;
					if (double.TryParse(lines[10], out double zoom)) z.Factor = zoom;
					z.CenterRe = lines[11];
					z.CenterIm = lines[12];
					f.ZoomSeries = z;
				}
				Log.Info("Read old-format fractal file " + path);
				return f;
			}

			private void saveFractal()
			{
				try
				{
					using (var dlg = new SaveFileDialog())
					{
						dlg.Title = "Save Fractal";
						dlg.Filter = "MtFract fractal (*.mtfract)|*.mtfract";
						dlg.DefaultExt = "mtfract";
						dlg.AddExtension = true;
						if (_settings?.FractalFolder != null) dlg.InitialDirectory = _settings.FractalFolder;
						if (dlg.ShowDialog(this) != DialogResult.OK) return;
						buildFractalFile(true, true).Save(dlg.FileName);
						rememberFolder(dlg.FileName);
						Log.Info("Saved fractal " + dlg.FileName);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void openFractal()
			{
				try
				{
					using (var dlg = new OpenFileDialog())
					{
						dlg.Title = "Open Fractal";
						dlg.Filter = FRACTAL_FILTER;
						if (_settings?.FractalFolder != null) dlg.InitialDirectory = _settings.FractalFolder;
						if (dlg.ShowDialog(this) != DialogResult.OK) return;
						FractalFile f = readFractalFile(dlg.FileName, this);
						if (f == null) return;
						rememberFolder(dlg.FileName);
						bool busy = _plot.RenderStatus == eRenderStatus.Render_InProgress || _series.ZoomType != eZoomType.Manual;
						if (busy && !confirmStopRender()) return;
						using (Bitmap preview = loadPngPicture(dlg.FileName))
							applyFractal(f, true, preview);
						//a file with only zoom series settings renders nothing itself: redo the stopped picture
						if (busy && f.View == null && f.Render == null && f.Picture == null)
						{
							_recalcAll = true;
							RenderNextPlot();
						}
						if (_frmSeries != null && !_frmSeries.IsDisposed && _frmSeries.Visible)
							_frmSeries.RefreshData(_series);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			/// <summary>Asks to stop the render (and pause a zoom series) so a file can be opened; false = leave it running.</summary>
			private bool confirmStopRender()
			{
				bool series = _series.ZoomType != eZoomType.Manual;
				string question = series
					? "A zoom series is running. Pause it, stop the current frame (it is not saved) and open this file?"
					: "A picture is still rendering. Stop it and open this file?";
				if (MessageBox.Show(this, question, "MtFract", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
					MessageBoxDefaultButton.Button2) != DialogResult.Yes)
					return false;

				//the series first, so the stopped frame is not saved and no new one starts
				if (_series.ZoomType != eZoomType.Manual)
				{
					_seriesResumeType = _series.ZoomType;
					_series.ZoomType = eZoomType.Manual;
				}
				_seriesPauseRequested = false;
				updateSeriesButton();
				_plot.StopAndWait();
				Application.DoEvents();	//let the stopped render's last update run before the file is applied
				Log.Info("Render stopped to open a file");
				return true;
			}

			private void rememberFolder(string file)
			{
				if (_settings == null) return;
				_settings.FractalFolder = Path.GetDirectoryName(file);
				_settings.Save();
			}

			//Save Zoom Series form: Save... and Load... (zoom settings only)
			private void frmSeries_SaveRequested(object sender, EventArgs e)
			{
				try
				{
					eZoomType type = _frmSeries.SelectedZoomType;
					if (type == eZoomType.Manual) type = _seriesResumeType;
					using (var dlg = new SaveFileDialog())
					{
						dlg.Title = "Save Zoom Series Settings";
						dlg.Filter = "MtFract zoom settings (*.mtfract)|*.mtfract";
						dlg.DefaultExt = "mtfract";
						dlg.AddExtension = true;
						dlg.FileName = "Zoom" + FractalFile.EXTENSION;
						if (_settings?.FractalFolder != null) dlg.InitialDirectory = _settings.FractalFolder;
						if (dlg.ShowDialog(_frmSeries) != DialogResult.OK) return;
						new FractalFile { ZoomSeries = seriesInfo(type, _series.AntiAlias) }.Save(dlg.FileName);
						rememberFolder(dlg.FileName);
						Log.Info("Saved zoom series settings " + dlg.FileName);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void frmSeries_LoadRequested(object sender, EventArgs e)
			{
				try
				{
					using (var dlg = new OpenFileDialog())
					{
						dlg.Title = "Load Zoom Series Settings";
						dlg.Filter = FRACTAL_FILTER;
						if (_settings?.FractalFolder != null) dlg.InitialDirectory = _settings.FractalFolder;
						if (dlg.ShowDialog(_frmSeries) != DialogResult.OK) return;
						FractalFile f = readFractalFile(dlg.FileName, _frmSeries);
						if (f == null) return;
						if (f.ZoomSeries == null)
						{
							MessageBox.Show(_frmSeries, "This file has no zoom series settings.", "MtFract", MessageBoxButtons.OK, MessageBoxIcon.Information);
							return;
						}
						rememberFolder(dlg.FileName);
						eZoomType type = applyZoomSeries(f.ZoomSeries);
						_frmSeries.RefreshData(_series, type);		//applied (and the series started) by OK
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void frmSeries_Applied(object sender, EventArgs e)
			{
				//OK: the form changed the series data; anti-aliasing belongs to the main window
				if (_series.ZoomType != eZoomType.Manual)
					_seriesResumeType = _series.ZoomType;
				int aa = _series.AntiAlias;
				if (aa != currentAa())
				{
					setAaState(aa > 0, aa > 0 ? aa : _plot.AaSamples);
					_plot.Recolor();
				}
				lblFileName.Text = _series.NextSaveFileShort;
				updateSeriesButton();
			}

			private frmSeries createSeriesForm()
			{
				var form = new frmSeries(_series);
				form.Applied += frmSeries_Applied;
				form.SaveRequested += frmSeries_SaveRequested;
				form.LoadRequested += frmSeries_LoadRequested;
				return form;
			}

			//File > Export
			private void exportKfrToolStripMenuItem_Click(object sender, EventArgs e)
			{
				try
				{
					FractalFile f = buildFractalFile(true, false);
					string text = FractalExport.ToKfr(f.View.CenterRe, f.View.CenterIm, f.View.Height, _plot.numIterations,
						_colors.ColorMap, _smoothMenuItem.Checked);
					exportText("Export Kalle's Fraktaler location", "Kalle's Fraktaler location (*.kfr)|*.kfr", "kfr", _ => text);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void exportParToolStripMenuItem_Click(object sender, EventArgs e)
			{
				try
				{
					MultiRect r = _plot.ComplexRect;
					int digits = FractalFile.DigitsForView(r.height);
					string left = FractalFile.ToPlain(r.x0B, digits);
					string right = FractalFile.ToPlain(r.x0B + BigFloat.FromDouble(r.width), digits);
					string top = FractalFile.ToPlain(r.y0B, digits);
					string bottom = FractalFile.ToPlain(r.y0B - BigFloat.FromDouble(r.height), digits);
					string comment = "MtFract, zoom " + Plot.FormatMagnification(_plot.Magnification);
					exportText("Export Fractint parameters", "Fractint parameter file (*.par)|*.par", "par",
						file => FractalExport.ToPar(FractalExport.ParEntryName(file), left, right, bottom, top,
							_plot.numIterations, _colors.ColorMap, comment));
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void exportText(string title, string filter, string ext, Func<string, string> makeText)
			{
				using (var dlg = new SaveFileDialog())
				{
					dlg.Title = title;
					dlg.Filter = filter;
					dlg.DefaultExt = ext;
					dlg.AddExtension = true;
					if (_settings?.FractalFolder != null) dlg.InitialDirectory = _settings.FractalFolder;
					if (dlg.ShowDialog(this) != DialogResult.OK) return;
					File.WriteAllText(dlg.FileName, makeText(dlg.FileName), new UTF8Encoding(false));
					rememberFolder(dlg.FileName);
					Log.Info("Exported " + dlg.FileName);
				}
			}

			/// <summary>Saves an image; PNGs also get this picture's MtFract data, so File > Open Fractal can reopen them.</summary>
			private void saveImage(string path, System.Drawing.Imaging.ImageFormat format)
			{
				string dir = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
				if (format.Equals(System.Drawing.Imaging.ImageFormat.Png))
					PngText.SaveWithText(bmpScreen, path, PngText.KEYWORD, buildFractalFile(true, false).ToJson());
				else
					bmpScreen.Save(path, format);
			}

			/// <summary>After each finished render: remember it in settings.json (restored on the next start).</summary>
			private void saveLastRender()
			{
				if (_settings == null) return;
				try
				{
					_settings.LastFractal = buildFractalFile(true, true);
					_settings.Save();
					//keep its picture too: written to last.png on exit and shown on the next start while it renders
					Bitmap old = _lastRenderBmp;
					_lastRenderBmp = _plot.CopyPlotBitmap();
					old?.Dispose();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private static string LastRenderPicturePath => Path.Combine(AppSettings.Folder, "last.png");

			/// <summary>The picture in a PNG file (read into memory, so the file isn't locked), or null if it isn't a PNG.</summary>
			private static Bitmap loadPngPicture(string path)
			{
				try
				{
					byte[] bytes = File.ReadAllBytes(path);
					if (!PngText.IsPng(bytes)) return null;
					using (var ms = new MemoryStream(bytes))
					using (var img = Image.FromStream(ms))
						return new Bitmap(img);
				}
				catch (Exception ex)
				{
					Log.Info("Could not read the picture in {0}: {1}", path, ex.Message);
					return null;
				}
			}

			/// <summary>last.png, if it is the picture of this view (it is written on exit, so a crash can leave an older one).</summary>
			private static Bitmap loadLastRenderPicture(FractalFile last)
			{
				string path = LastRenderPicturePath;
				if (last?.View == null || !File.Exists(path)) return null;
				try
				{
					FractalFile saved = FractalFile.TryLoad(path);
					if (saved?.View == null || saved.View.CenterRe != last.View.CenterRe || saved.View.CenterIm != last.View.CenterIm ||
						saved.View.Height != last.View.Height)
					{
						Log.Info("last.png is not the last render's picture: not shown");
						return null;
					}
				}
				catch (Exception ex)
				{
					Log.Info("last.png could not be read: " + ex.Message);
					return null;
				}
				return loadPngPicture(path);
			}

			/// <summary>On exit: the last finished render's picture, with its view, for the next start.</summary>
			private void saveLastRenderPicture()
			{
				if (_lastRenderBmp == null || _settings?.LastFractal == null) return;
				try
				{
					Directory.CreateDirectory(AppSettings.Folder);
					var f = new FractalFile { View = _settings.LastFractal.View, Picture = _settings.LastFractal.Picture };
					PngText.SaveWithText(_lastRenderBmp, LastRenderPicturePath, PngText.KEYWORD, f.ToJson());
				}
				catch (Exception ex) { Log.Info("last.png could not be saved: " + ex.Message); }
			}

			/// <summary>On startup: window position, then the last rendered picture (unless --fresh). True if it was restored.</summary>
			private bool restoreSettings()
			{
				if (_settings.WindowX.HasValue && _settings.WindowY.HasValue)
				{
					var pos = new Point(_settings.WindowX.Value, _settings.WindowY.Value);
					//only if the title bar would be on a screen (monitors change)
					foreach (Screen s in Screen.AllScreens)
					{
						if (s.WorkingArea.Contains(new Point(pos.X + 40, pos.Y + 10)))
						{
							this.Location = pos;
							break;
						}
					}
				}
				//a file named on the command line (e.g. double-clicked) comes before the last render
				if (Program.OpenFile != null)
				{
					Log.Info("Opening " + Program.OpenFile);
					FractalFile opened = readFractalFile(Program.OpenFile, this);
					if (opened != null)
					{
						bool applied;
						using (Bitmap preview = loadPngPicture(Program.OpenFile))
							applied = applyFractal(opened, false, preview);
						keepOnScreen();
						//a zoom-only file renders nothing itself: the caller renders the default view
						return applied && (opened.View != null || opened.Render != null || opened.Picture != null);
					}
				}
				if (Program.Fresh || _settings.LastFractal == null) return false;
				Log.Info("Restoring the last rendered picture from " + AppSettings.FilePath);
				bool ok;
				//a fixed picture size wins over the size of the last render
				if (!_lockedSize.IsEmpty)
					_settings.LastFractal.Picture = new FractalFile.PictureInfo { Width = _lockedSize.Width, Height = _lockedSize.Height };
				using (Bitmap preview = loadLastRenderPicture(_settings.LastFractal))
					ok = applyFractal(_settings.LastFractal, false, preview);
				keepOnScreen();
				return ok;
			}

			private void saveSettingsOnExit()
			{
				if (_settings == null) return;
				Rectangle b = (this.WindowState == FormWindowState.Normal) ? this.Bounds : this.RestoreBounds;
				_settings.WindowX = b.X;
				_settings.WindowY = b.Y;
				//the series settings may have changed since the last render
				if (_settings.LastFractal != null && _plot != null)
					_settings.LastFractal.ZoomSeries = seriesInfo(_series.ZoomType != eZoomType.Manual ? _series.ZoomType : _seriesResumeType, currentAa());
				_settings.Save();
				saveLastRenderPicture();
			}

			#endregion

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

					if (_benchTimesMs.Count < benchRunsFor(_benchPhases[_benchPhase].view))
					{
						//render the same view again
						_recalcAll = true;
						RenderNextPlot();
						return;
					}

					//phase done: write its line (not for a phase only rendered to get past it, see --bench [runs] [view])
					var phase = _benchPhases[_benchPhase];
					if (benchPhaseWanted(_benchPhase))
					{
						string diff = "";
						if (_benchCpuSnapshots.TryGetValue(phase.view, out int[][] firstSnapshot))
						{
							//compare with this view's first phase (CPU Double, or scalar perturbation for the deep view)
							long diffs = _plot.CountDifferences(firstSnapshot);
							double total = (double)_picSize.Width * _picSize.Height;
							long smoothBad = _plot.CountSmoothDifferences(firstSnapshot, out long smoothPx);
							diff += string.Format(System.Globalization.CultureInfo.InvariantCulture,
								"  differs from {0} {1} px ({2:0.000}%), in smooth areas {3} px of {4:0.0}%",
								_benchSnapshotEngine[phase.view], diffs, 100.0 * diffs / total, smoothBad, 100.0 * smoothPx / total);
							long off1 = _plot.CountRelativeDifferences(firstSnapshot, 0.01);
							diff += string.Format(System.Globalization.CultureInfo.InvariantCulture,
								", off by over 1% {0} px ({1:0.000}%)", off1, 100.0 * off1 / total);
						}
						else
						{
							_benchCpuSnapshots[phase.view] = _plot.SnapshotIterations();
							_benchSnapshotEngine[phase.view] = "CPU " + phase.type +
								(phase.type == eDataType.Perturbation ? " " + MandelPerturb.Description + (phase.bla == 2 ? " BLA forced" : phase.bla == 1 ? " BLA auto" : "") : "");
						}
						if (phase.aa > 0)
							diff += string.Format(System.Globalization.CultureInfo.InvariantCulture,
								"  AA {0}x{0}: {1:#,0} px refined in {2:0} ms", phase.aa, _plot.LastAaRefined, _plot.LastAaTime.TotalMilliseconds);
						//MTFRACT_BENCH_PICS=<folder>: save each phase's picture there, to compare them by eye
						string picDir = Environment.GetEnvironmentVariable("MTFRACT_BENCH_PICS");
						if (!string.IsNullOrEmpty(picDir))
						{
							Directory.CreateDirectory(picDir);
							using (Bitmap pic = _plot.CopyPlotBitmap())
								pic.Save(Path.Combine(picDir, string.Format("{0}-phase{1:00}.png", phase.view, _benchPhase)),
									System.Drawing.Imaging.ImageFormat.Png);
						}
						writeBenchResults(phase.view, diff);
					}

					//next phase (skip GPU phases when there's no GPU, and views not asked for)
					do { _benchPhase++; }
					while (_benchPhase < _benchPhases.Length && !benchPhaseWanted(_benchPhase));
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
					setAaState(next.aa > 0, next.aa > 0 ? next.aa : 2);
					_plot.UseBla = next.bla != 0;
					_plot.ForceBla = next.bla == 2;
					_benchTimesMs.Clear();
					_benchRendersDone = 0;
					if (next.view != phase.view)
					{
						//new view (that first render is the phase's warm-up)
						if (next.view == "deep121g")
						{
							startBenchView(next.view, BENCH_121G_RE, BENCH_121G_IM, BENCH_121G_HEIGHT, BENCH_121G_WIDTH,
								BENCH_121G_PIC_HEIGHT, BENCH_121G_ITER);
							return;
						}
						if (next.view == "deep4e28")
						{
							startBenchView(next.view, BENCH_4E28_RE, BENCH_4E28_IM, BENCH_4E28_HEIGHT, BENCH_4E28_WIDTH,
								BENCH_4E28_PIC_HEIGHT, BENCH_4E28_ITER);
							return;
						}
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

			/// <summary>True if this machine can run the phase and its view was asked for (MtFract.exe --bench [runs] [view]).</summary>
			private bool benchPhaseWanted(int idx)
			{
				var p = _benchPhases[idx];
				if (p.mode != eGpuMode.Off && !MandelGpu.IsAvailable) return false;
				if (p.lanes >= 8 && MandelPerturb.HardwareLanes < 8) return false;
				if (p.lanes == 4 && MandelPerturb.HardwareLanes < 4) return false;
				return Program.BenchView == null || string.Equals(p.view, Program.BenchView, StringComparison.OrdinalIgnoreCase);
			}

			/// <summary>Timed renders per phase: the slow 121G view runs fewer, a phase not asked for only its warm-up.</summary>
			private int benchRunsFor(string view)
			{
				if (!benchPhaseWanted(_benchPhase)) return 0;
				if (view == "deep4e28") return 1;
				return view == "deep121g" ? Math.Min(Program.BenchRuns, BENCH_121G_RUNS) : Program.BenchRuns;
			}

			/// <summary>Sets up and starts a bench view saved from a picture (its center, height, size and iterations).</summary>
			private void startBenchView(string name, string re, string im, double viewHeight, int picWidth, int picHeight, int iterations)
			{
				//the picture's own size even if it is bigger than this screen (setPictureSize would shrink it);
				//the result line shows the size actually used
				if (this.WindowState != FormWindowState.Normal)
					this.WindowState = FormWindowState.Normal;
				this.ClientSize = new Size(picWidth, picFractal.Top + picHeight);
				setIterations(iterations);
				Rectangle pr = _plot.PlotRect;
				double height = viewHeight;
				double width = height * pr.Width / pr.Height;
				BigFloat.TryParseCulture(re, out BigFloat cRe);
				BigFloat.TryParseCulture(im, out BigFloat cIm);
				MultiRect rect = new MultiRect();
				rect.x0B = cRe - BigFloat.FromDouble(width / 2.0);
				rect.y0B = cIm + BigFloat.FromDouble(height / 2.0);
				rect.width = width;
				rect.height = height;
				Log.Info("Bench {0}: {1}x{2}, {3} iterations", name, pr.Width, pr.Height, iterations);
				resetPanRect();
				_plot.ForceTotalRecalc();
				_plot.ResetPlotBoundary(rect);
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
				double mpix = (double)_picSize.Width * _picSize.Height / 1e6;
#if DEBUG
				string config = "Debug";
#else
				string config = "Release";
#endif
				string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
					"{0:yyyy-MM-dd HH:mm:ss}  view {16}  {1}  .NET {2}  {3} cores  {4}x{5}  {6} iter  {7}  {8} x{9}  {10}  best {11:0.0} ms  avg {12:0.0} ms  {13:0.00} MPix/s  runs [{14}]  checksum {15:X16}  engine {17}{18}",
					DateTime.Now, config, Environment.Version, Environment.ProcessorCount,
					_picSize.Width, _picSize.Height, _params.NumIter, _plot.DataType,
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
				//remember the choice (null settings in the benchmark)
				if (_settings != null && _settings.UseGpu != _useGpuMenuItem.Checked)
				{
					_settings.UseGpu = _useGpuMenuItem.Checked;
					_settings.Save();
				}
			}

			private void smoothMenuItem_CheckedChanged(object sender, EventArgs e)
			{
				//Options > Smooth coloring: recolor if the picture already has fractions, otherwise render it again
				if (_plot == null) return;
				bool on = _smoothMenuItem.Checked;
				_plot.Smooth = on;
				if (_applying) return;		//a fractal file is being applied: it renders afterwards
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
					Log.Info(string.Format("Largest window picture on this screen: {0}x{1}", plotWidth, plotHeight));
				}
			}

			/// <summary>
			/// Title bar: picture size plus total magnification relative to the home view.
			/// </summary>
			private void updateTitle()
			{
				string s = string.Format("MTFrac ({0},{1}{2})", _picSize.Width, _picSize.Height, _lockedSize.IsEmpty ? "" : " fixed");
				if (_plot != null)
				{
					s += "   Zoom " + Plot.FormatMagnification(_plot.Magnification);
					string status = progressText();
					if (status != null)
						s += "   " + status;
				}
				if (this.Text != s)
					this.Text = s;
			}

			/// <summary>"Calculating 88%", "AA 2x2 40%", "Fine detail 4x4 37%" while rendering, otherwise null.</summary>
			private string progressText()
			{
				if (_plot == null || _plot.RenderStatus != eRenderStatus.Render_InProgress) return null;
				int pct = (int)(_plot.ProgressFraction * 100);
				switch (_plot.ProgressPhase)
				{
					case Plot.eProgressPhase.Reference: return "Reference orbit";
					case Plot.eProgressPhase.Calculating: return "Calculating " + pct + "%";
					case Plot.eProgressPhase.AaQuick: return string.Format("AA {0}x{0} {1}%", _plot.ProgressSamples, pct);
					case Plot.eProgressPhase.AaFine: return string.Format("Fine detail {0}x{0} {1}%", _plot.ProgressSamples, pct);
					default: return null;
				}
			}

			private void statusTimer_Tick(object sender, EventArgs e)
			{
				//progress in the title bar, once a second (the finished render calls updateTitle itself)
				if (_plot != null && (_plot.RenderStatus == eRenderStatus.Render_InProgress || this.Text.EndsWith("%") || this.Text.EndsWith("orbit")))
					updateTitle();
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

					//remember this picture for the next start (settings.json)
					saveLastRender();

					//save file if we are rendering Series
					if (_series.ZoomType != eZoomType.Manual)
					{
						updateBmpScreen();	//draw the finished plot into bmpScreen before saving it (even if minimized)
						picFractal.Invalidate();
						saveNextPic();
					}
				}
			}

		#endregion //Methods


	}
}
