//The MIT License(MIT)
//Copyright(c) 2016 Mark Scherer

//Permission is hereby granted, free of charge, to any person obtaining a copy of this
//software and associated documentation files (the "Software"), to deal in the Software
//without restriction, including without limitation the rights to use, copy, modify, merge, 
//publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
//to whom the Software is furnished to do so, subject to the following conditions:

//The above copyright notice and this permission notice shall be included in all copies or
//substantial portions of the Software.

//THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, 
//INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
//PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
//FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
//OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
//OTHER DEALINGS IN THE SOFTWARE. 


using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Buffers;
using System.Collections.Generic;


namespace MtFract
{

	#region enums


		public enum eRenderStatus
		{
			Render_Finished = 0,
			Render_InProgress = 1,
			Render_Paused = 2,
		}

		public enum eShortCut
		{
			RecalcAll = 0,
			Pan = 1,
			ZoomOut = 2,
		}

		public enum eGpuMode
		{
			Off = 0,		//always render on the CPU
			Auto = 1,		//GPU when the view is shallow enough for float precision
			Always = 2,		//GPU (float) whenever possible (for testing)
			AlwaysDouble = 3,	//GPU in double precision (for testing)
			DeepDouble = 4,		//perturbation (deep) views on the GPU in double, shallow ones on the CPU (for testing, plan part 5)
			DeepFloat = 5,		//perturbation views on the GPU in float (for testing, plan part 5)
		}

		public enum eDataType
		{
			Double = 1,
			//2 was Decimal: removed, perturbation is faster and more accurate at every depth decimal could reach
			BigInteger = 3,
			Perturbation = 4,	//double for shallow views, perturbation theory (deep zoom) for deep ones
		}


	#endregion //enums

	#region delegates

		public delegate void boolDelegate(bool bParam);

	#endregion //delegates


	public class Plot
	{
		//All the data of a single Mandlebrot image 
		//		Rectangular array of the complex plane
		//		that has number of iterations fnMandelbrot while |fnMandelbrot| < 2

		#region Private Data

			//iteration array
			private int _numIterations;				//Max number iterations to try
			private Rectangle _plotRect;				//dimensions of plot = screen window dimension unless AA
			private Rectangle _newPlotRect;			//resize size - delayed resize
			private int[][] plot;						//array of measured iterations
			private int[][] nextPlot;					//values from next plot
			private byte[][] fracPlot;					//smooth-coloring fraction of each pixel (SmoothIter); a column may be null
			private byte[][] nextFrac;					//fractions for nextPlot
			private bool _smooth = true;				//compute fractions and blend colors between bands
			private bool _adaptiveAa;					//extra samples on pixels whose color differs from a neighbor
			private int _aaSamples = 4;					//samples per side on those pixels
			/// <summary>A pixel is refined if any channel differs by more than this from one of its 8 neighbors.</summary>
			public const int AA_COLOR_THRESHOLD = 16;
			private bool _isAa;							//2x anti-aliasing

			//Wait for next recalc flags
			private bool _mustResize;					//resize m_plot after completing next calculation
			private bool _mustRecolor;				    //recolor plot after completing next calculation
			private bool _mustReset;					//reset coordinates next recalc

			//locks
			private object plotLock = new object();
			private object bitmapLock = new object();

			//Complex representation
			private MultiRect _complexRect;			    //complex boundaries
			private MultiPt iterStep;					//iteration distance for plot

			//Next Plot
			private MultiRect m_panRect;				//previous plot location in screen
			private double zoom;						//zoom from last plot = old width / new width

			//bitmaps
			private Bitmap _bmpPlot;					//calculated bitmap from m_plot
			private bool _bmpChanged;					//bmpPlot has changed

			//pixel buffer: worker threads write colors here without locking (columns never overlap),
			//then it is copied into _bmpPlot in one go (FlushPixelsToBitmap)
			private byte[] _pixels;
			private int _pixStride, _pixW, _pixH;
			private volatile bool _pixDirty;

			//imaginary value of each row / real value of each column for the current render (double mode)
			private double[] _rowY;
			private double[] _colX;

			//GPU rendering
			private eGpuMode _gpuMode = eGpuMode.Off;
			private string _lastEngine = "";

			/// <summary>
			/// Auto mode uses the GPU (float) only when the distance between pixels is at least this fraction
			/// of the size of the coordinates. Float has about 7 significant digits, so deeper views use the CPU.
			/// Measured at 1920x1080: the full view (about 1.2e-3) differs from the CPU in 0.2% of pixels,
			/// Mark's zoomed view (about 3.8e-6) in 10.5%.
			/// </summary>
			public const double GPU_MIN_RELATIVE_STEP = 1e-3;
			private Coloring _colorLookup;				//coloring scheme

			//Perturbation (deep zoom)
			/// <summary>
			/// In Perturbation mode, views whose pixel spacing is smaller than this fraction of the coordinates
			/// are rendered by perturbation; shallower views use the (faster, SIMD) double code.
			/// Double has about 16 digits, so by 1e-13 a pixel is only a few hundred double steps wide.
			/// </summary>
			public const double PERTURB_RELATIVE_STEP = 1e-13;

			/// <summary>Pixels per GPU strip (enough to keep the GPU busy), and at most this many strips per picture.</summary>
			private const int GPU_STRIP_PIXELS = 400000;
			private const int GPU_MAX_STRIPS = 24;
			/// <summary>Smallest pixel spacing: the per-pixel differences are doubles, which run out near 1e-308.</summary>
			public const double MIN_PIXEL_STEP = 1e-290;
			private ReferenceOrbit _refOrbit;			//reference orbit of the last perturbation render (reused if the view didn't move)
			private bool _usePerturbation;			//this render uses perturbation
			private bool _useBla = true;			//use the bilinear approximation with perturbation (where it pays)
			private bool _forceBla;					//use it even where it doesn't pay (benchmark)
			private BlaTable _bla;					//BLA table used by this render (null if off or not worth it here)
			private BlaTable _blaTable;				//last table built (kept even when not used, so it isn't rebuilt)
			private bool _gpuPerturbFloat;			//this picture was rendered by float perturbation on the GPU (so is its AA)
			private bool _aaResume;					//paused during the anti-aliasing: Continue redoes only that
			private double _pixStepX, _pixStepY;		//distance between pixels in double (iterStep comes from decimal, 0 when deep)

			//flags and status
			private eRenderStatus _renderStatus;		//status of current calculation
			private Task _renderTask = Task.CompletedTask;	//the worker of the latest render
			private eDataType _dataType;				//the current data type
			private eShortCut shortcut;					//possible shortcut method to reuse previous values
			private bool forceTotalRecalc;				//skip rendering shortcuts
			private TimeSpan _lastRenderTime;			//time to render last plot
			private DateTime _renderTimeStart;			//time started rending next plot
			private Stopwatch _renderWatch = new Stopwatch();	//precise render timing

			//restart rendering flags
			private int continueCol;					//last col calculated
			private TimeSpan RenderTimePartial;			//ongoing time to render next plot (if paused)
			

		#endregion //Private Data

		#region Properties

			//Fractal Data
			public int numIterations
			{
				get { return _numIterations; }
				set { 
					_numIterations = value;
					_bmpChanged = true;
				}
			}

			public Rectangle PlotRect
			{
				get { return _plotRect; }
			}

			public MultiRect ComplexRect
			{
				get { return _complexRect; }
			}

			/// <summary>Height of the complex plane in the home (reset) view.</summary>
			public const double HOME_HEIGHT = 2.6;

			/// <summary>
			/// Total magnification relative to the home view. Based on height, so it
			/// does not depend on the window's aspect ratio.
			/// </summary>
			public double Magnification
			{
				get { return HOME_HEIGHT / _complexRect.height; }
			}

			/// <summary>Formats a magnification as 1.5, 10.4K, 256M, ... or 1.23e+25.</summary>
			public static string FormatMagnification(double mag)
			{
				if (double.IsNaN(mag) || double.IsInfinity(mag) || mag <= 0) return "?";
				string[] suffixes = { "", "K", "M", "G", "T", "P", "E" };
				int idx = 0;
				double v = mag;
				while (v >= 999.5 && idx < suffixes.Length - 1)
				{
					v /= 1000.0;
					idx++;
				}
				if (v >= 999.5) return mag.ToString("0.00e+00");
				string num = (v >= 99.95) ? v.ToString("0") : (v >= 9.995) ? v.ToString("0.#") : v.ToString("0.##");
				return num + suffixes[idx];
			}

			/// <summary>When to render on the GPU (see eGpuMode).</summary>
			public eGpuMode GpuMode
			{
				get { return _gpuMode; }
				set { _gpuMode = value; }
			}

			/// <summary>What rendered the last plot, e.g. "GPU float (NVIDIA GeForce RTX 4060)" or "CPU AVX-512 x8".</summary>
			public string LastEngine
			{
				get { return _lastEngine; }
			}

			public bool IsAa
			{
				get { return _isAa; }
				set
				{
					//must be stopped to change this
					if (_renderStatus == eRenderStatus.Render_Finished)
					{
						bool origAA = _isAa;
						if (value != _isAa)
						{
							_isAa = value;
							if (_isAa)
							{	//switch to AA
								ResizePlotNow(PlotRect.Width, PlotRect.Height, false);
							}
							else
							{	//switch to non-AA
								ResizePlotNow(PlotRect.Width / 2, PlotRect.Height / 2, false);
							}
						}
					}
				}
			}

			//Next Plot 
			public MultiRect panRect
			{
				get {return m_panRect;}
				set { 
					//must be stopped to change this
					if (_renderStatus == eRenderStatus.Render_Finished)
					{	//deep copy of panRect - do not use original object
						m_panRect.Copy(value);	//copy so we don't depend upon value not changing in other classes

						//get zoom = panRect.width / plot width
						if (_isAa)
						{
							zoom = m_panRect.width * 2.0 / _plotRect.Width;
						}
						else
						{
							zoom = m_panRect.width / _plotRect.Width;
						}				
					}
				}
			}

			//Bitmap
			public Bitmap BmpPlot
			{	//readonly  returns copy
				get {
					FlushPixelsToBitmap();
					lock (bitmapLock)
					{
						_bmpChanged = false;		//we got it, now it hasn't changed
						//this assumes only one subscriber to m_bmpPlot
						return new Bitmap(_bmpPlot);
					}
				}
			}

			/// <summary>A copy of the plot bitmap that, unlike BmpPlot, leaves bmpChanged alone (the screen still redraws).</summary>
			public Bitmap CopyPlotBitmap()
			{
				FlushPixelsToBitmap();
				lock (bitmapLock)
					return new Bitmap(_bmpPlot);
			}

			public bool bmpChanged
			{	//readonly
				get { return _bmpChanged; }
			}

			public Coloring ColorLookup
			{
				get { return _colorLookup; }
				set { _colorLookup = value; }
			}

			/// <summary>
			/// Smooth coloring: blend colors between iteration bands (fractional iteration counts).
			/// The integer counts are the same either way. Takes effect on the next render; call
			/// Recolor() to apply it to the current picture (works when the picture was rendered with it on).
			/// </summary>
			public bool Smooth
			{
				get { return _smooth; }
				set { _smooth = value; }
			}

			/// <summary>
			/// Bilinear approximation (Bla.cs) for perturbation renders: skips most iterations of deep pixels.
			/// The counts can differ from plain perturbation in a few pixels.
			/// </summary>
			public bool UseBla
			{
				get { return _useBla; }
				set { _useBla = value; }
			}

			/// <summary>
			/// With UseBla: use the table even where the sample pixels show it skips little (BlaTable.MinSkipFraction).
			/// For the benchmark, which times the BLA loop itself.
			/// </summary>
			public bool ForceBla
			{
				get { return _forceBla; }
				set { _forceBla = value; }
			}

			/// <summary>
			/// Adaptive anti-aliasing: after the picture is rendered, pixels whose color differs from a neighbor's
			/// get AaSamples x AaSamples samples, averaged. Flat areas keep their single sample.
			/// Recolor() applies a change to the current picture.
			/// </summary>
			public bool AdaptiveAa
			{
				get { return _adaptiveAa; }
				set { _adaptiveAa = value; }
			}

			/// <summary>Samples per side for refined pixels (2 to 8; 4 = 16 samples).</summary>
			public int AaSamples
			{
				get { return _aaSamples; }
				set { _aaSamples = Math.Max(2, Math.Min(8, value)); }
			}

			/// <summary>Pixels refined by the last adaptive pass, and how long it took.</summary>
			/// <summary>What a render (or recolor) is doing now, for the progress shown in the title bar.</summary>
			public enum eProgressPhase { None, Reference, Calculating, AaQuick, AaFine }

			private volatile int _progressPhase;		//eProgressPhase
			private long _progressDone, _progressTotal;
			private volatile int _progressSamples;

			public eProgressPhase ProgressPhase => (eProgressPhase)_progressPhase;

			/// <summary>0..1 of the current phase.</summary>
			public double ProgressFraction
			{
				get
				{
					long total = System.Threading.Interlocked.Read(ref _progressTotal);
					long done = System.Threading.Interlocked.Read(ref _progressDone);
					return total > 0 ? Math.Min(1.0, (double)done / total) : 0.0;
				}
			}

			/// <summary>N of the N x N anti-aliasing pass in progress.</summary>
			public int ProgressSamples => _progressSamples;

			private void SetProgress(eProgressPhase phase, long total, int samples = 0)
			{
				System.Threading.Interlocked.Exchange(ref _progressDone, 0);
				System.Threading.Interlocked.Exchange(ref _progressTotal, total);
				_progressSamples = samples;
				_progressPhase = (int)phase;
			}

			public int LastAaRefined { get; private set; }
			public TimeSpan LastAaTime { get; private set; }

			/// <summary>True if the finished picture has smooth-coloring fractions (rendered with Smooth on, on the CPU).</summary>
			public bool HasFractions
			{
				get { return fracPlot != null && fracPlot.Length > 0 && fracPlot[fracPlot.Length / 2] != null; }
			}

			public int NumPixels
			{
				get { return _plotRect.Width * _plotRect.Height; }
			}

			public string NumPixelString
			{
				get
				{
					string sPix;
					//Number of Pixels
					double NumPix = (double)(NumPixels) / 1024d;
					if (NumPix > 1024d)
					{
						NumPix = NumPix / 1024d;
						sPix = (NumPix.ToString("#,0.0") + " MPix");
					}
					else
					{
						sPix = (NumPix.ToString("#,0") + " KPix");
					}
					return sPix;
				}
			}

			//flags and status
			/// <summary>Stops a render and waits until its worker has let go of the plot.</summary>
			public void StopAndWait()
			{
				SetRenderStatus(eRenderStatus.Render_Finished);
				try { _renderTask.Wait(); }
				catch (AggregateException ex) { cErrlog.Log(ex.GetBaseException()); }
			}

			public eRenderStatus RenderStatus
			{
				get { return _renderStatus; }
				//use CalcNextPlot to (re)start rendering
				set {
					if (value != eRenderStatus.Render_InProgress)
						SetRenderStatus(value);
					//only CalcNextPlot can start rendering
					//user can stop or pause
				}
			}

			public eDataType DataType
			{
				get { return _dataType; }
				set { _dataType = value; }
			}

			public TimeSpan LastRenderTime
			{	//readonly
				get { return _lastRenderTime; }
			}

			public string RenderTimeString
			{
				get
				{
					StringBuilder sOut = new StringBuilder(80);
					if (LastRenderTime.Days > 0)
						sOut.Append(LastRenderTime.Days.ToString("#,0") + "d ");

					if (LastRenderTime.Hours > 0)
						sOut.Append(LastRenderTime.Hours.ToString("#,0") + "h ");

					if (LastRenderTime.Minutes > 0)
						sOut.Append(LastRenderTime.Minutes.ToString("#,0") + "m ");

					sOut.Append(LastRenderTime.Seconds.ToString("#,0"));
					if (LastRenderTime.Minutes == 0)
					{
						sOut.AppendFormat(".{0:0s}", LastRenderTime.Milliseconds / 100);
					}
					else { sOut.Append("s"); }

					return sOut.ToString();
				}
			}

			public DateTime renderTimeStart
			{	//readonly
				get { return _renderTimeStart; }
			}

		#endregion //Properties

		#region Events

			//Rendering current plot is finished
			public event EventHandler RenderFinishedEvent;

			protected virtual void OnRenderFinishedEvent(EventArgs e)
			{
				//check if anyone is handling the event
				if (RenderFinishedEvent != null)
				{
					RenderFinishedEvent(this, e);
				}
			}

		#endregion //Events

		#region Public Methods

			public void ResetHomeCoordinates()
			{
				try
				{
					//resets mandelbrot to home position
					if (_renderStatus == eRenderStatus.Render_Finished)
					{
						ResetCoordinatesNow();
						//calculate
						CalcNextPlot(false);
					}
					else
					{
						_mustReset = true;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			public int PlotValue(int xIdx, int yIdx)
			{   //returns number of iterations for this index Pt in Plot
				
				int iOut = -1;
				try
				{
					if (	(xIdx >= 0) && (xIdx < _plotRect.Width) &&
							(yIdx >= 0) && (yIdx < _plotRect.Height) )
					{
						iOut = plot[xIdx][yIdx];
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return iOut;
			}

			public MultiPt ComplexPt(MultiPt indexPt)
			{
				//converts Plot Index Pt to point on complex plane
				//(in arbitrary precision: the offset from the corner is a double, the corner can have any number of digits)
				MultiPt ptOut = new MultiPt();

				try
				{
					double rStep = _complexRect.width / _plotRect.Width;
					double iStep = _complexRect.height / _plotRect.Height;
					ptOut.xB = _complexRect.x0B + BigFloat.FromDouble(rStep * indexPt.x);
					ptOut.yB = _complexRect.y0B - BigFloat.FromDouble(iStep * indexPt.y);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return ptOut;
			}

			public MultiPt IndexPt(MultiPt complexPt)
			{
				//converts Complex Plane point to (x,y) index point of plot
				MultiPt ptOut = new MultiPt();

				try
				{
					double rStep = _complexRect.width / _plotRect.Width;
					double iStep = _complexRect.height / _plotRect.Height;

					//differences in arbitrary precision, then to double (they are a few pixels' worth)
					ptOut.x = (complexPt.xB - _complexRect.x0B).ToDouble() / rStep;
					ptOut.y = (_complexRect.y0B - complexPt.yB).ToDouble() / iStep; //flip this because y0 is high value
				 }
				catch (Exception ex) { cErrlog.Log(ex); }
				return ptOut;
			}

			public void ResetPlotSize(int width, int height)
			{
				//resets plot unless we are currently calculating, then do it later
				if (_renderStatus == eRenderStatus.Render_Finished)
				{
					ResizePlotNow(width, height, true);
				}
				else
				{	//wait until we are finished
					_newPlotRect = new Rectangle(0, 0, width, height);
					_mustResize = true;
					Log.Info(string.Format("Waiting to set Plot to ({0}, {1})", width, height));
				}
			}

			/// <summary>The next render recalculates every pixel (no copying from the previous picture).</summary>
			public void ForceTotalRecalc()
			{
				forceTotalRecalc = true;
			}

			public void ResetPlotBoundary(MultiRect newComplexRect)
			{
				//forces reset of plot boundary
				//also resets nextPlotTrans
				try
				{
					if (_renderStatus == eRenderStatus.Render_InProgress)
						return;

					//reset complex rectangle
					_complexRect = newComplexRect;

					//reset Pan/zoom
					ResetPanZoom();

					//Recalculate
					CalcNextPlot(false);
					
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			/// <summary>
			/// Shows a saved picture of this view (e.g. the PNG being opened) until the render paints over it, so the
			/// first render doesn't start on black and the next zoom blows this picture up. Stretched to the plot size.
			/// Only when no render is running; call it after the picture size is set and before the render starts.
			/// </summary>
			public void SetPreviewImage(Image image)
			{
				if (image == null || _renderStatus == eRenderStatus.Render_InProgress) return;
				try
				{
					lock (bitmapLock)
					{
						var bmp = new Bitmap(PlotRect.Width, PlotRect.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
						using (Graphics gr = Graphics.FromImage(bmp))
						{
							gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
							gr.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
							gr.DrawImage(image, new Rectangle(0, 0, bmp.Width, bmp.Height));
						}
						_bmpPlot = bmp;
						_pixDirty = false;		//the pixel buffer is re-read from this bitmap when the render starts
						_bmpChanged = true;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			public void Recolor()
			{
				//go through current plot, recoloring with current Coloring
				if ((_renderStatus == eRenderStatus.Render_Finished) ||
					(_renderStatus == eRenderStatus.Render_Paused))
				{
					//adaptive AA only on a whole picture (a paused one has unrendered columns)
					RecolorNow(_renderStatus == eRenderStatus.Render_Finished);
				}
				else
				{
					_mustRecolor = true;
				}
			}

			/// <summary>
			/// FNV-1a hash of every pixel's iteration count in the finished plot.
			/// Used by the benchmark to prove an optimization did not change the picture.
			/// </summary>
			public ulong IterationChecksum()
			{
				ulong hash = 14695981039346656037UL;
				if (plot == null) return hash;
				foreach (int[] column in plot)
				{
					if (column == null) continue;
					foreach (int value in column)
					{
						hash ^= (uint)value;
						hash *= 1099511628211UL;
					}
				}
				return hash;
			}

			/// <summary>Copy of every pixel's iteration count (used by the benchmark to compare CPU and GPU).</summary>
			public int[][] SnapshotIterations()
			{
				if (plot == null) return null;
				int[][] copy = new int[plot.Length][];
				for (int col = 0; col < plot.Length; col++)
					copy[col] = (int[])plot[col]?.Clone();
				return copy;
			}

			/// <summary>Number of pixels whose iteration count differs from an earlier snapshot.</summary>
			/// <summary>
			/// Differences that would show: pixels where the earlier snapshot is smooth (its 4 neighbours within 1 of it)
			/// and this plot is off by more than 1. In chaotic filament areas neighbouring counts jump anyway and change
			/// with any rounding difference (even fused multiply-adds), so plain CountDifferences overstates them.
			/// Returns the number of such pixels, and the number of smooth pixels in smooth.
			/// </summary>
			public long CountSmoothDifferences(int[][] other, out long smooth)
			{
				smooth = 0;
				long bad = 0;
				if (plot == null || other == null) return -1;
				int w = Math.Min(plot.Length, other.Length);
				for (int col = 1; col < w - 1; col++)
				{
					int[] a = plot[col], b = other[col], bl = other[col - 1], br = other[col + 1];
					if (a == null || b == null || bl == null || br == null) continue;
					int h = Math.Min(a.Length, b.Length);
					for (int row = 1; row < h - 1; row++)
					{
						int v = b[row];
						if (Math.Abs(v - bl[row]) > 1 || Math.Abs(v - br[row]) > 1 ||
							Math.Abs(v - b[row - 1]) > 1 || Math.Abs(v - b[row + 1]) > 1)
							continue;
						smooth++;
						if (Math.Abs(a[row] - v) > 1) bad++;
					}
				}
				return bad;
			}

			/// <summary>
			/// Pixels whose count is off by more than this fraction of the earlier snapshot's (and by more than 1).
			/// At high iteration limits neighbouring counts differ by far more than 1 even where the colors are smooth,
			/// so CountSmoothDifferences finds almost no smooth pixels; this measures how far off the counts are instead.
			/// </summary>
			public long CountRelativeDifferences(int[][] other, double fraction)
			{
				long bad = 0;
				if (plot == null || other == null) return -1;
				for (int col = 0; col < Math.Min(plot.Length, other.Length); col++)
				{
					int[] a = plot[col], b = other[col];
					if (a == null || b == null) continue;
					for (int row = 0; row < Math.Min(a.Length, b.Length); row++)
					{
						int d = Math.Abs(a[row] - b[row]);
						if (d > 1 && d > fraction * b[row]) bad++;
					}
				}
				return bad;
			}

			public long CountDifferences(int[][] other)
			{
				long diffs = 0;
				if (plot == null || other == null) return -1;
				for (int col = 0; col < Math.Min(plot.Length, other.Length); col++)
				{
					int[] a = plot[col], b = other[col];
					if (a == null || b == null) continue;
					for (int row = 0; row < Math.Min(a.Length, b.Length); row++)
						if (a[row] != b[row]) diffs++;
				}
				return diffs;
			}

			private bool UseGpuForThisRender()
			{
				if (_gpuMode == eGpuMode.Off || _gpuMode == eGpuMode.DeepDouble || _gpuMode == eGpuMode.DeepFloat || !MandelGpu.IsAvailable || _usePerturbation)
					return false;
				if (_dataType != eDataType.Double && _dataType != eDataType.Perturbation)
					return false;
				if (_gpuMode == eGpuMode.Always || _gpuMode == eGpuMode.AlwaysDouble)
					return true;

				//Auto: float has ~7 digits, so pixels must be far enough apart compared to the coordinates' size
				double stepX = Math.Abs((double)iterStep.xD);
				double stepY = Math.Abs((double)iterStep.yD);
				double size = Math.Max(
					Math.Max(Math.Abs((double)_complexRect.x0D), Math.Abs((double)_complexRect.bottomRightD.x)),
					Math.Max(Math.Abs((double)_complexRect.y0D), Math.Abs((double)_complexRect.bottomRightD.y)));
				return Math.Min(stepX, stepY) >= GPU_MIN_RELATIVE_STEP * Math.Max(size, 1e-3);
			}

			public void CalcPlot(bool bRecalcAll)
			{	//Calculate next Mandelbrot based on current plot and nextPlotTrans
				try
				{
					if (bRecalcAll)
						forceTotalRecalc = true;

					switch (_renderStatus)
					{
						case eRenderStatus.Render_Finished:
							CalcNextPlot(false);	//start a new calculation
							break;

						case eRenderStatus.Render_InProgress:
							//cannot start - we are already calculating
							break;

						case eRenderStatus.Render_Paused:
							CalcNextPlot(true);	//continue
							break;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}
	
		#endregion //Publc Methods

		#region constructors

			public Plot() :this(640,480, 256, new Coloring())
			{
				//default constructor
			}

			public Plot(int width, int height, int depth, Coloring colorMap)
			{
				//setup plot
				_plotRect = new Rectangle(0, 0, width, height);
				plot = new int[width][];
				_numIterations = depth;
				_complexRect = new MultiRect();
				_isAa = false;

				ResetCoordinatesNow();
				ResizePlotNow(width, height, false);
				ResetPanZoom();

				_bmpPlot = new Bitmap(PlotRect.Width, PlotRect.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
				_bmpChanged = true;
				_colorLookup = colorMap;
				_dataType = eDataType.Double;
				_renderStatus = eRenderStatus.Render_Finished;
				_lastRenderTime = System.TimeSpan.FromSeconds(0d);
				forceTotalRecalc = true;
				_mustReset = false;
				_mustRecolor = false;
				_mustResize = false;

				//set default Complex coordinates and plot them

			}

		#endregion

		#region Private Methods

			private void SetRenderStatus(eRenderStatus newStatus)
			{
				//Sets renderStatus and sends an event
				bool bChanged;
				try
				{
					bChanged = false;

					switch (newStatus)
					{
						case eRenderStatus.Render_Finished:
							//cancel any render in progress
							if (_renderStatus != eRenderStatus.Render_Finished)
							{
								_renderStatus = newStatus;
								bChanged = true;
							}
							break;

						case eRenderStatus.Render_Paused:
							//must be calculating/paused to pause
							if (_renderStatus == eRenderStatus.Render_InProgress)
							{
								_renderStatus = eRenderStatus.Render_Paused;
								bChanged = true;
							}
							//pause - stay paused
							//finished - stay finished
							break;
						case eRenderStatus.Render_InProgress:
							//should only be called by CalcNextPlot
							_renderStatus = eRenderStatus.Render_InProgress;
							bChanged = true;
							break;
					}

					if (bChanged)
					{
						Log.Info("Render status now {0}", _renderStatus);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void ResetCoordinatesNow()
			{
				try
				{
					//resets mandelbrot to home position
					Log.Info("Entering ResetCoordinatesNow");

					_mustReset = false;
					_complexRect.x0 = -2.0;
					_complexRect.y0 = 1.3;
					_complexRect.width = HOME_HEIGHT * _plotRect.Width / _plotRect.Height;
					_complexRect.height = HOME_HEIGHT;
					//force complete recalculation
					forceTotalRecalc = true;
					ResetPanZoom();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void RecolorNow(bool refineAa)
			{
				//Recolor all pixels in bmpPlot using current Coloring
				try
				{
					_mustRecolor = false;
					_renderStatus = eRenderStatus.Render_InProgress;

					SyncPixelsFromBitmap();
					for (int col = 0; col < plot.Length; col++)
					{
						//for each column in plot
						SetColPixelsInBmp(col, plot[col], fracPlot[col]);
					}
					if (_adaptiveAa && refineAa)
						RefineAdaptiveAa();
					SetProgress(eProgressPhase.None, 0);
					_pixDirty = true;
					FlushPixelsToBitmap();

					//let GUI know plot has changed
					_bmpChanged = true;
					OnRenderFinishedEvent(new EventArgs());
					//SetRenderStatus(eRenderStatus.Render_Finished);

				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void ResizePlotNow(int width, int height, bool bSave)
			{
				//Resize the plot array, (opt.)saving any data possible
				try
				{
					int[][] newplot;			//temp new Plot - will copy back to m_plot
					int maxRow, maxCol;		//endpoints of data to copy from old plot
					string sLog;

					//reset resize flag
					_mustResize = false;

					if (_isAa)
					{
						width = 2 * width;
						height = 2 * height;
					}

					//bounds checking on size
					if (width < 4) width = 4;
					if (height < 4) height = 4;
					
					sLog =string.Format("Setting Plot to ({0}, {1})", width, height);
					Log.Info(sLog);
					Console.WriteLine(sLog);

					//get endpoints of data we will save
					if (height > _plotRect.Height)
					{
						maxRow = _plotRect.Height;
					}
					else
					{
						maxRow = height;
					}

					if (width > _plotRect.Width)
					{	
						maxCol = _plotRect.Width; 
					}
					else
					{ 
						maxCol = width; 
					}

					//initialize newplot & m_nextplot
					newplot = new int[width][];
					nextPlot = new int[width][];
					byte[][] newFrac = new byte[width][];	//columns stay null (no smoothing) until rendered
					nextFrac = new byte[width][];

					//create column arrays
					for (int x = 0; x < width; x++)
					{

						//initialize a newplot column
						newplot[x] = new int[height];
						nextPlot[x] = new int[height];

						//optionally copy data
						if (bSave && (x < maxCol))
						{
							for (int y = 0; y < maxRow; y++)
							{
								newplot[x][y] = plot[x][y];
							}
							byte[] oldFrac = (fracPlot != null && x < fracPlot.Length) ? fracPlot[x] : null;
							if (oldFrac != null)
							{
								newFrac[x] = new byte[height];
								Array.Copy(oldFrac, newFrac[x], Math.Min(maxRow, oldFrac.Length));
							}
						}

					}

					//copy back
					plot = newplot;
					fracPlot = newFrac;

					//resize PlotRect
					_plotRect.Width = width;
					_plotRect.Height = height;

					//normalize
					NormalizeGraph();

					//recreate bitmaps
					if (_bmpPlot != null)
					{
						lock (bitmapLock)
						{
							//copy original reference
							Bitmap origBmp = _bmpPlot;
							//make new bitmap with new size
							_bmpPlot = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
							//draw original back on new at top left
							Graphics gr = Graphics.FromImage(_bmpPlot);
							gr.DrawImage(origBmp, 0, 0);
							_bmpChanged = true;
						}
					}

					//reset flag
					_mustResize = false;
					forceTotalRecalc = true;
					Console.WriteLine("Finished ResizePlotNow (" + width + "," + height + ")");
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void NormalizeGraph()
			{
				//normalize aspect ratio after resizing and prevent zooming in too far
				try
				{
					Console.WriteLine("NormalizeGraph");
					//Minimum Size of pixels = minimum  floating point difference
					switch (DataType)
					{
						case eDataType.Double:
							if (_complexRect.height < 5.0d * System.Double.Epsilon)
							{
								_complexRect.height = 5.0d * System.Double.Epsilon;
							}
							break;

						case eDataType.Perturbation:
							if (_complexRect.height < MIN_PIXEL_STEP * PlotRect.Height)
							{
								_complexRect.height = MIN_PIXEL_STEP * PlotRect.Height;
							}
							break;
					}

					//aspect ratio: with the decimal copies, as always (so Double pictures stay bit-for-bit the same),
					//except for deep Perturbation views, which are far smaller than decimal can hold
					if (DataType != eDataType.Perturbation || _complexRect.height >= 1e-15)
					{
						if (_complexRect.widthD < _complexRect.heightD * PlotRect.Width / PlotRect.Height)
						{ _complexRect.widthD = _complexRect.heightD * PlotRect.Width / PlotRect.Height; }
						if (_complexRect.heightD < _complexRect.widthD * PlotRect.Height / PlotRect.Width)
						{ _complexRect.heightD = _complexRect.widthD * PlotRect.Height / PlotRect.Width; }
					}
					else
					{	//double: deep views are far smaller than decimal can hold
						if (_complexRect.width < _complexRect.height * PlotRect.Width / PlotRect.Height)
						{ _complexRect.width = _complexRect.height * PlotRect.Width / PlotRect.Height; }
						if (_complexRect.height < _complexRect.width * PlotRect.Height / PlotRect.Width)
						{ _complexRect.height = _complexRect.width * PlotRect.Height / PlotRect.Width; }
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}
			
			private void DetermineShortcutType()
			{
				//determine possible shortcuttype
				shortcut = eShortCut.RecalcAll;		//default - recalculate every point
				if (forceTotalRecalc)
					return;

				//if (zoom == 1.0)
				//{	//no zoom - just pan
				//    shortcut = eShortCut.Pan;
				//}

				//if (zoom < 1.0)
				//{
				//    shortcut = eShortCut.ZoomOut;
				//}
			}

			private void SetNextComplexCoordinates()
			{	//Set the complexRect values for the next Mandelbrot calculation
				double aa = 1d;
				Rectangle oldRect;

				try
				{
					//redraw bmpPlot for next image
					Bitmap bmpNew = new Bitmap(PlotRect.Width, PlotRect.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
					Graphics gr = Graphics.FromImage(bmpNew);
					gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
					//set oldRect to copy image to
					if (_isAa)
					{
						aa = 2d;
						oldRect = new Rectangle(
							(int)(panRect.x0 * 2), (int)(panRect.y0 * 2), 
							(int)(panRect.width * 2), (int)(panRect.height * 2));
					}
					else
					{
						oldRect = new Rectangle(
							(int)panRect.x0, (int)panRect.y0, (int)panRect.width, (int)panRect.height);
					}
					
					//replace bitMap
					lock (bitmapLock)
					{
						gr.DrawImage(_bmpPlot, oldRect);
						_bmpPlot = bmpNew;
						_bmpChanged = true;
					}

					//recalc Complex coordinates
					switch (DataType)
					{
						// dx = -panleft.x * aa * complexRect.width / panRect.width
						// dy = +panleft.y * aa * complexRect.height / panRect.height

						case eDataType.Double:
							_complexRect.x0 = _complexRect.x0 
								- panRect.x0 * aa * _complexRect.width / ((double)PlotRect.Width * zoom);
							_complexRect.y0 = _complexRect.y0 
								+ panRect.y0 * aa * _complexRect.height / ((double)PlotRect.Height * zoom);
							_complexRect.width = _complexRect.width / zoom;
							_complexRect.height = _complexRect.height / zoom;
							break;

						case eDataType.Perturbation:
						{
							//same as Double, but the corner is kept in arbitrary precision
							double dx = -panRect.x0 * aa * _complexRect.width / ((double)PlotRect.Width * zoom);
							double dy = panRect.y0 * aa * _complexRect.height / ((double)PlotRect.Height * zoom);
							double newWidth = _complexRect.width / zoom;
							double newHeight = _complexRect.height / zoom;
							//keep bits down to 2^-64 of a pixel and no further (otherwise each pan adds more bits)
							int quantum = (int)Math.Floor(Math.Log2(newWidth / PlotRect.Width)) - 64;
							_complexRect.x0B = (_complexRect.x0B + BigFloat.FromDouble(dx)).RoundToQuantum(quantum);
							_complexRect.y0B = (_complexRect.y0B + BigFloat.FromDouble(dy)).RoundToQuantum(quantum);
							_complexRect.width = newWidth;
							_complexRect.height = newHeight;
							break;
						}

						case eDataType.BigInteger:
							//not implemented yet
							break;
					}
					NormalizeGraph();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void CalcNextPlot(bool bContinue)
			{
				//calculates next Mandelbrot Plot - using nextPlotTrans
				try
				{
					//Set Status and timing
					SetRenderStatus(eRenderStatus.Render_InProgress);
					_renderTimeStart = DateTime.Now;
					_renderWatch.Restart();
					if (!bContinue)
					{
						RenderTimePartial = System.TimeSpan.Zero;	//Reset partials
						_aaResume = false;
					}

					//change settings if neccessary
					if (_mustResize)
					{
						ResizePlotNow(_newPlotRect.Width, _newPlotRect.Height, true);
					}
					if (_mustReset)
					{
						ResetCoordinatesNow();
					}
					if (_mustRecolor)
					{
						RecolorNow(false);		//the render that follows does the anti-aliasing
					}

					if (!bContinue)
					{
						//Calculate new Complex coordinates
						DetermineShortcutType();
						SetNextComplexCoordinates();
					}

					//Log Calculation
					string sMsg = string.Format("CalcNextPlot ({0},{1})={2}",
					PlotRect.Width, PlotRect.Height, _complexRect.ToString());
					Log.Info(sMsg);
					Console.WriteLine(sMsg);

					//Asynchronously call outer loop - calculating Columns
					//.NET 10 has no asynchronous delegate invocation, so run it on the thread pool instead
					_renderTask = Task.Run(() => CalcMandelbrotColumns(bContinue));
					_renderTask.ContinueWith(t => cErrlog.Log(t.Exception.GetBaseException()), TaskContinuationOptions.OnlyOnFaulted);

				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void ResetPanZoom()
			{
				//resets PanZoom to unzoomed
				try
				{
					zoom = 1.0;
					if (_isAa)
					{
						m_panRect = new MultiRect(0, 0, _plotRect.Width / 2.0, _plotRect.Width / 2.0);
					}
					else
					{
						m_panRect = new MultiRect(0, 0, (double)_plotRect.Width, (double)_plotRect.Height);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void GetIterationSteps()
			{
				//calculates iteration steps for Mandelbrot calculation loop
				const decimal MININCR = 0.000000000000000000000000001M;

				try
				{
					iterStep = new MultiPt();
					iterStep.x = (_complexRect.width / (double)PlotRect.Width);
					iterStep.xD = (_complexRect.widthD / (decimal)PlotRect.Width);
					if (iterStep.xD == 0M)
						iterStep.xD = MININCR;
					iterStep.y = (_complexRect.height / (double)PlotRect.Height);
					iterStep.yD = (_complexRect.heightD / (decimal)PlotRect.Height);
					if (iterStep.yD == 0M)
						iterStep.yD = MININCR;

					//double steps straight from the double width/height: deep views are far smaller than decimal can hold
					_pixStepX = _complexRect.width / (double)PlotRect.Width;
					_pixStepY = _complexRect.height / (double)PlotRect.Height;

				}
				catch (ArithmeticException ex) { cErrlog.Log(ex); }
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void CalcMandelbrotColumns(bool bContinue)
			{
				//calculates each column of a Mandelbrot
				int startCol = 0;

				try
				{
					GetIterationSteps();

					//start the pixel buffer from the current bitmap (keeps any panned preview)
					SyncPixelsFromBitmap();

					//imaginary value of each row, once per render instead of once per pixel
					int height = PlotRect.Height;
					if (_rowY == null || _rowY.Length != height)
						_rowY = new double[height];
					for (int row = 0; row < height; row++)
						_rowY[row] = (double)(_complexRect.y0D - iterStep.yD * row);

					if (bContinue)
					{
						startCol = continueCol;
					}

					//Perturbation: deep views need the reference orbit first
					_usePerturbation = (_dataType == eDataType.Perturbation) && IsDeepView();
					int refCol = PlotRect.Width / 2;
					int refRow = PlotRect.Height / 2;
					ReferenceOrbit orbit = null;
					if (_usePerturbation)
					{
						SetProgress(eProgressPhase.Reference, 0);
						orbit = PrepareReferenceOrbit(refCol, refRow);
						if (orbit == null)
						{
							//paused or stopped while computing the reference: nothing rendered yet
							_lastRenderTime = _renderWatch.Elapsed + RenderTimePartial;
							RenderTimePartial = _lastRenderTime;
							continueCol = startCol;
							Log.Info("Reference orbit cancelled");
							return;
						}
					}
					double pertStepX = _pixStepX;
					double pertStepY = _pixStepY;
					BlaTable bla = null;
					if (_usePerturbation)
						bla = PrepareBla(orbit);
					_bla = bla;

					//GPU: render the whole picture at once (falls back to the CPU below if it can't)
					bool gpuDone = false;
					if (!bContinue && UseGpuForThisRender())
					{
						int width = PlotRect.Width;
						if (_colX == null || _colX.Length != width)
							_colX = new double[width];
						for (int col = 0; col < width; col++)
							_colX[col] = (double)(_complexRect.x0D + iterStep.xD * col);

						int[] counts = new int[width * height];
						bool gpuDouble = (_gpuMode == eGpuMode.AlwaysDouble);
						gpuDone = MandelGpu.TryRender(_colX, _rowY, _numIterations, counts,
							() => RenderStatus != eRenderStatus.Render_InProgress, gpuDouble);
						if (gpuDone)
						{
							//split into columns and color them (on the CPU, in parallel)
							Parallel.For(0, width, col =>
							{
								int[] column = new int[height];
								for (int row = 0, idx = col; row < height; row++, idx += width)
									column[row] = counts[idx];
								nextPlot[col] = column;
								nextFrac[col] = null;	//the GPU gives whole counts only
								SetColPixelsInBmp(col, column, null);
							});
							_lastEngine = (gpuDouble ? "GPU double (" : "GPU float (") + MandelGpu.DeviceName + ")";
						}
					}

					//GPU perturbation (deep views): the whole picture at once, falls back to the CPU below if it can't.
					//Use GPU (Auto) renders deep views in float down to MandelGpu.MIN_FLOAT_PERTURB_STEP; DeepDouble is for tests.
					if (startCol == 0)
						_gpuPerturbFloat = false;		//(a resumed AA pass keeps the engine its picture had)
					bool deepFloatOk = Math.Min(Math.Abs(pertStepX), Math.Abs(pertStepY)) >= MandelGpu.MIN_FLOAT_PERTURB_STEP;
					bool wantGpuFloat = deepFloatOk && (_gpuMode == eGpuMode.DeepFloat ||
						((_gpuMode == eGpuMode.Auto || _gpuMode == eGpuMode.Always) && MandelGpu.IsAvailable));
					bool gpuStopped = false;
					if (!gpuDone && startCol < PlotRect.Width && _usePerturbation && (_gpuMode == eGpuMode.DeepDouble || wantGpuFloat))
					{
						//The picture goes to the GPU in vertical strips (about GPU_STRIP_PIXELS pixels each), and each strip is
						//colored as it finishes so the screen fills from left to right like the CPU path. A pause keeps the
						//finished strips (Continue resumes at the next one); a failure leaves the rest to the CPU.
						int width = PlotRect.Width;
						double[] dcrs = new double[width];
						double[] dcis = new double[height];
						for (int col = 0; col < width; col++)
							dcrs[col] = (col - refCol) * pertStepX;		//same expressions as MandelPerturb.ComputeColumn
						for (int row = 0; row < height; row++)
							dcis[row] = -(row - refRow) * pertStepY;
						bool smoothGpu = _smooth;
						bool gpuFloat = _gpuMode != eGpuMode.DeepDouble;
						int scaleExp = MandelGpu.DeltaScaleExp(Math.Min(Math.Abs(pertStepX), Math.Abs(pertStepY)));
						int maxIt = _numIterations;
						double cr1 = orbit.Zr[1], ci1 = orbit.Zi[1];		//Z(1) = C, the reference point
						int stripW = Math.Max(1, Math.Min(width, Math.Max((GPU_STRIP_PIXELS + height - 1) / height, (width + GPU_MAX_STRIPS - 1) / GPU_MAX_STRIPS)));
						int[] counts = new int[stripW * height];
						double[] escZr = smoothGpu ? new double[stripW * height] : null;
						double[] escZi = smoothGpu ? new double[stripW * height] : null;
						//progress: the GPU reports the pixels still running after each dispatch
						long totalPx = (long)width * height;
						SetProgress(eProgressPhase.Calculating, totalPx);
						System.Threading.Interlocked.Exchange(ref _progressDone, (long)startCol * height);
						int doneCol = startCol;
						string info = "";
						while (doneCol < width)
						{
							int col0 = doneCol;
							int sw = Math.Min(stripW, width - col0);
							int stripPx = sw * height;
							double[] sdcrs = new double[sw];
							Array.Copy(dcrs, col0, sdcrs, 0, sw);
							long before = (long)col0 * height;
							Action<int> gpuProgress = running =>
								System.Threading.Interlocked.Exchange(ref _progressDone, before + stripPx - running);
							Func<bool> stop = () => RenderStatus != eRenderStatus.Render_InProgress;
							bool ok = gpuFloat ? MandelGpu.TryRenderPerturbationFloat(orbit, sdcrs, dcis, maxIt, scaleExp, counts, escZr, escZi, stop, gpuProgress)
								: MandelGpu.TryRenderPerturbation(orbit, sdcrs, dcis, maxIt, counts, escZr, escZi, stop, gpuProgress);
							if (!ok)
							{
								gpuStopped = RenderStatus != eRenderStatus.Render_InProgress;
								break;
							}
							info = MandelGpu.LastPerturbInfo;
							Parallel.For(0, sw, c =>
							{
								int col = col0 + c;
								int[] column = new int[height];
								byte[] frac = smoothGpu ? new byte[height] : null;
								for (int row = 0, idx = c; row < height; row++, idx += sw)
								{
									int cnt = counts[idx];
									column[row] = cnt;
									if (smoothGpu && cnt < maxIt)
										frac[row] = SmoothIter.Fraction(escZr[idx], escZi[idx], cr1 + dcrs[col], ci1 + dcis[row]);
								}
								nextPlot[col] = column;
								nextFrac[col] = frac;
								SetColPixelsInBmp(col, column, frac);
							});
							doneCol = col0 + sw;
							System.Threading.Interlocked.Exchange(ref _progressDone, (long)doneCol * height);
						}
						if (doneCol >= width)
						{
							gpuDone = true;
							_lastEngine = string.Format("GPU perturbation {6} ({0}; reference {1:#,0} iter{2}, {3} bits, {4:0} ms; {5}; {7} strips)",
								MandelGpu.DeviceName, orbit.Length - 1, orbit.ReferenceInSet ? " in set" : " escaped",
								orbit.PrecisionBits, orbit.ComputeTime.TotalMilliseconds, info, gpuFloat ? "float" : "double",
								(width + stripW - 1) / stripW);
							_gpuPerturbFloat = gpuFloat;
						}
						else if (gpuStopped)
						{
							//paused or stopped between or inside strips: the finished strips stay, Continue resumes at doneCol
							continueCol = doneCol;
							Log.Info("GPU perturbation render paused or stopped at column {0}", doneCol);
						}
						else
						{
							startCol = doneCol;		//the GPU failed: the CPU does the rest
							Log.Info("GPU perturbation failed at column {0}: the CPU does the rest", doneCol);
						}
					}

					ParallelLoopResult result = default;
					if (!gpuStopped)
						SetProgress(eProgressPhase.Calculating, PlotRect.Width - startCol);
					if (!gpuDone && !gpuStopped)
					{
					if (startCol >= PlotRect.Width)
						{ }		//nothing left but a resumed anti-aliasing pass: keep the engine of the picture
					else if (_usePerturbation)
						_lastEngine = string.Format("CPU perturbation {4} (reference {0:#,0} iter{1}, {2} bits, {3:0} ms{5})",
							orbit.Length - 1, orbit.ReferenceInSet ? " in set" : " escaped", orbit.PrecisionBits,
							orbit.ComputeTime.TotalMilliseconds,
							bla != null ? "BLA scalar" : MandelPerturb.Description,
							bla != null ? string.Format(", BLA {0} levels {1:0} ms, samples skip {2:0}%", bla.Levels,
								bla.BuildTime.TotalMilliseconds, 100.0 * bla.SampleSkipFraction) :
							_useBla && _blaTable != null && ReferenceEquals(_blaTable.Orbit, orbit) ?
								string.Format(", BLA not used: samples skip {0:0}%", 100.0 * _blaTable.SampleSkipFraction) : "");
					else if (_dataType == eDataType.Double || _dataType == eDataType.Perturbation)
						_lastEngine = "CPU " + MandelSimd.Description;
					else
						_lastEngine = "CPU " + _dataType;
					Console.WriteLine(string.Format("Starting CalcMandelColumns from {0} to {1}", startCol, PlotRect.Width - 1));
					bool smooth = _smooth;
					result =
						Parallel.For(startCol, PlotRect.Width, (col, ColState) =>

					//for (col = startCol; col < PlotRect.Width; col++)			//for each column in plot
					{
						//Calc for each point in column
						if (orbit != null)
						{
							int[] column = new int[height];
							byte[] frac = smooth ? new byte[height] : null;
							if (bla != null)
								MandelPerturb.ComputeColumn(bla, col, refCol, refRow, pertStepX, pertStepY, column, frac, _numIterations);
							else
								MandelPerturb.ComputeColumn(orbit, col, refCol, refRow, pertStepX, pertStepY, column, frac, _numIterations);
							nextPlot[col] = column;
							nextFrac[col] = frac;
						}
						else
						{
							MultiFloat colVal = new MultiFloat(_complexRect.x0D + iterStep.xD * col);
							nextPlot[col] = CalcSingleColumn(col, colVal, smooth, out byte[] frac);
							nextFrac[col] = frac;
						}

						//set pixels for this col in bmpPlot
						SetColPixelsInBmp(col, nextPlot[col], nextFrac[col]);
						System.Threading.Interlocked.Increment(ref _progressDone);

						//test if we want to pause
						if (RenderStatus == eRenderStatus.Render_Paused)
						{
							continueCol = col + 1;
							ColState.Break();
						}

						//test if we want to quit early
						if (RenderStatus == eRenderStatus.Render_Finished)
						{
							ColState.Break();
						}

					}	//close lambda expression
					);	//close parallel For
					}	//close CPU path

					//now we are finished
					int lastCol;

					//adaptive anti-aliasing: extra samples where neighboring colors differ (whole picture done only).
					//Paused during it: keep the picture, and Continue redoes the anti-aliasing from the plain pixels.
					bool mainDone = gpuDone || result.IsCompleted;
					bool aaPaused = false;
					if (_adaptiveAa && mainDone)
					{
						if (_aaResume)
						{
							//resumed after a pause in the AA: put back the pixels without anti-aliasing first
							_aaResume = false;
							Parallel.For(0, PlotRect.Width, col => SetColPixelsInBmp(col, nextPlot[col], nextFrac[col]));
						}
						if (!RefineAdaptiveAa() && RenderStatus == eRenderStatus.Render_Paused)
							aaPaused = true;
					}
					SetProgress(eProgressPhase.None, 0);

					//copy all the colors into the bitmap
					_pixDirty = true;
					FlushPixelsToBitmap();

					//Set RenderTime
					_lastRenderTime = _renderWatch.Elapsed + RenderTimePartial;

					//did we finish?
					if (aaPaused)
					{
						//every column is computed; only the anti-aliasing is left for Continue
						continueCol = PlotRect.Width;
						_aaResume = true;
						RenderTimePartial = _lastRenderTime;
						Log.Info("CalcPlot paused during anti-aliasing");
					}
					else if (mainDone)
					{	//we finished
						lastCol = PlotRect.Width;
						//clear partials
						RenderTimePartial = System.TimeSpan.Zero;
						continueCol = 0;
						ResetPanZoom();
						forceTotalRecalc = false;

						//copy from nextPlot to plot (before telling the GUI we're done); from column 0, because after
						//a pause and Continue the columns before startCol were computed by the earlier part of this render
						for (int col = 0; col < lastCol; col++)
						{
							plot[col] = nextPlot[col];
							fracPlot[col] = nextFrac[col];
						}
						Log.Info("Render finished in {0:0} ms on {1}", _lastRenderTime.TotalMilliseconds, _lastEngine);

						OnRenderFinishedEvent(new EventArgs());
					}
					else
					{
						//we paused
						if (result.LowestBreakIteration != null)
						{
							lastCol = (int)result.LowestBreakIteration;
						}
						else
						{
							//we stopped - indeterminate # cols finished
							lastCol = 1;
						}

						RenderTimePartial = _lastRenderTime;
						Log.Info("CalcPlot Paused");
					}

					
				}
				catch (Exception ex) { cErrlog.Log(ex);}
			}

			/// <summary>
			/// True if the pixels are too close together for double coordinates (see PERTURB_RELATIVE_STEP).
			/// </summary>
			private bool IsDeepView()
			{
				double step = Math.Min(Math.Abs(_pixStepX), Math.Abs(_pixStepY));
				double size = Math.Max(
					Math.Max(Math.Abs(_complexRect.x0), Math.Abs(_complexRect.x0 + _complexRect.width)),
					Math.Max(Math.Abs(_complexRect.y0), Math.Abs(_complexRect.y0 - _complexRect.height)));
				return step < PERTURB_RELATIVE_STEP * size;
			}

			/// <summary>
			/// Reference orbit for the pixel (refCol, refRow), reusing the last one if it is the same point.
			/// Returns null if the render was paused or stopped while computing it.
			/// </summary>
			private ReferenceOrbit PrepareReferenceOrbit(int refCol, int refRow)
			{
				BigFloat cr = _complexRect.x0B + BigFloat.FromDouble(_pixStepX * refCol);
				BigFloat ci = _complexRect.y0B - BigFloat.FromDouble(_pixStepY * refRow);
				int bits = ReferenceOrbit.BitsForStep(Math.Min(Math.Abs(_pixStepX), Math.Abs(_pixStepY)));

				ReferenceOrbit last = _refOrbit;
				if (last != null && last.Matches(cr, ci, bits, _numIterations))
				{
					Log.Info("Reusing reference orbit ({0:#,0} iterations)", last.Length - 1);
					return last;
				}

				_refOrbit = null;		//let the old one's memory go before allocating the new one
				Log.Info("Computing reference orbit: {0} bits, up to {1:#,0} iterations, at {2}", bits, _numIterations,
					new MultiPt(cr, ci).ToString(MultiRect.DigitsFor(_complexRect.width)));
				ReferenceOrbit orbit = ReferenceOrbit.Compute(cr, ci, bits, _numIterations,
					() => RenderStatus != eRenderStatus.Render_InProgress);
				if (orbit != null)
				{
					Log.Info("Reference orbit: {0:#,0} iterations ({1}) in {2:0} ms", orbit.Length - 1,
						orbit.ReferenceInSet ? "in the set" : "escaped", orbit.ComputeTime.TotalMilliseconds);
					_refOrbit = orbit;
				}
				return orbit;
			}

			/// <summary>
			/// BLA table for this render's orbit (null when BLA is off or the orbit can't have one), reusing the last
			/// table if it was built for the same orbit and picture size. Pixels (and AA samples, half a pixel further)
			/// are at most (W/2 + 1, H/2 + 1) pixels from the reference.
			/// </summary>
			private BlaTable PrepareBla(ReferenceOrbit orbit)
			{
				if (!_useBla || orbit == null)
					return null;
				double maxDc = Math.Sqrt(Math.Pow((PlotRect.Width / 2 + 1) * _pixStepX, 2) +
					Math.Pow((PlotRect.Height / 2 + 1) * _pixStepY, 2));
				BlaTable t = _blaTable;
				if (t == null || !t.Matches(orbit, maxDc))
				{
					_blaTable = null;
					t = BlaTable.Build(orbit, maxDc);
					if (t == null)
					{
						Log.Info("BLA off for this orbit ({0:#,0} points)", orbit.Length);
						return null;
					}
					//worth it? (the decision is kept with the table: same orbit and size, same sample pixels)
					var watch = System.Diagnostics.Stopwatch.StartNew();
					t.SampleSkipFraction = t.SkipFraction(PlotRect.Width, PlotRect.Height, PlotRect.Width / 2, PlotRect.Height / 2,
						_pixStepX, _pixStepY, _numIterations);
					Log.Info("BLA table: {0} levels, max |dc| {1:G3}, built in {2:0} ms; sample pixels skip {3:0.0}% of their iterations ({4:0} ms){5}",
						t.Levels, maxDc, t.BuildTime.TotalMilliseconds, 100.0 * t.SampleSkipFraction, watch.Elapsed.TotalMilliseconds,
						t.SampleSkipFraction >= BlaTable.MinSkipFraction ? "" : ": not used, the SIMD loop is faster here");
					_blaTable = t;
				}
				return (_forceBla || t.SampleSkipFraction >= BlaTable.MinSkipFraction) ? t : null;
			}

			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
			private int[] CalcSingleColumn(int curCol, MultiFloat rVal, bool smooth, out byte[] fracOut)
			{
				//calculate all points (i axis) for a single column in Mandelbrot plot - returning that column
				//(and, if smooth, each point's smooth-coloring fraction in fracOut)
				eShortCut colShortcut;
				int[] colOut = new int[PlotRect.Height];	//output array
				byte[] frac = smooth ? new byte[colOut.Length] : null;
				fracOut = frac;

				//rows that need a full Double calculation are collected and done together with SIMD
				int[] simdRows = null;
				int simdCount = 0;

				//try no error trapping to increase speed - must trap inside thread however
				//every outside variable used here needs a lock
				//		ReadOnly? - curCol, complexRect, iterStep, m_PanRect, PlotRect, rVal
				//					 - m_numIterations, plot[], m_dataType
				//		ReadWrite - no outside variables
		

				try
				{
					//check shortcuts vs column < panRect.x									left of last plot
					//						  column >= (panRect.x + panRect.width)			right of last plot
					if ((curCol >= m_panRect.x0) &&
							(curCol < m_panRect.x0 + m_panRect.width))
					{
						colShortcut = shortcut;
					}
					else
						colShortcut = eShortCut.RecalcAll;	//outside of previously calc values
					
					for (int row = 0; row < colOut.Length; row++)
					{
						eShortCut ptShortcut;
						int origRow, origCol;

						//check shortcuts vs. row   panRect.y < row < panRect.y + panRect.height
						if ((row >= m_panRect.y0) && (row < m_panRect.y0 + m_panRect.height))
						{
							//inside previously calculated values
							ptShortcut = colShortcut;
						}
						else
						{	//must recalc
							ptShortcut = eShortCut.RecalcAll;
						}

						switch (ptShortcut)
						{
							case eShortCut.Pan:
								//This doesn't work 
								origCol = curCol - (int)m_panRect.x0;
								origRow = row - (int)m_panRect.y0;
								if ((origCol < 0) || (origCol >= PlotRect.Width) ||
									(origRow < 0) || (origRow >= PlotRect.Height))
								{
									Console.WriteLine("invalid Pan copy ({0},{1}) to ({2},{3})",
										origCol, origRow, curCol, row);
									//just try double
									colOut[row] = MandNumber(rVal.val, _rowY[row], _numIterations, out byte f);
									if (frac != null) frac[row] = f;
								}
								else
									CopyOldPoint(origCol, origRow, row, colOut, frac);
								break;

							case eShortCut.ZoomOut:
								//this doesn't work - very messy result
								//TODO: fix it
								origCol = (int)((curCol - m_panRect.x0) / zoom);
								origRow = (int)((row - m_panRect.y0) / zoom);
								if ((origCol < 0) || (origCol >= PlotRect.Width) ||
									(origRow < 0) || (origRow >= PlotRect.Height))
								{
									Console.WriteLine("invalid ZoomOut copy ({0},{1}) to ({2},{3})",
										origCol, origRow, curCol, row);
									colOut[row] = MandNumber(rVal.val, _rowY[row], _numIterations, out byte f);
									if (frac != null) frac[row] = f;
								}
								else
									CopyOldPoint(origCol, origRow, row, colOut, frac);
								break;

							default:
								//calculate
								switch (_dataType)
								{
									case eDataType.Double:
									case eDataType.Perturbation:	//shallow view: plain double is exact enough
										//calculated after the loop, several rows at a time (MandelSimd)
										simdRows ??= ArrayPool<int>.Shared.Rent(colOut.Length);
										simdRows[simdCount++] = row;
										break;

								}
								break;
						}
					}//next row

					//Double rows: compute them together with SIMD
					if (simdCount > 0)
					{
						if (simdCount == colOut.Length)
						{
							//whole column (the usual case)
							MandelSimd.Compute(rVal.val, _rowY.AsSpan(0, colOut.Length), colOut, frac, _numIterations);
						}
						else
						{
							double[] ys = ArrayPool<double>.Shared.Rent(simdCount);
							int[] counts = ArrayPool<int>.Shared.Rent(simdCount);
							byte[] fr = ArrayPool<byte>.Shared.Rent(simdCount);
							try
							{
								for (int k = 0; k < simdCount; k++)
									ys[k] = _rowY[simdRows[k]];
								MandelSimd.Compute(rVal.val, ys.AsSpan(0, simdCount), counts.AsSpan(0, simdCount),
									frac != null ? fr.AsSpan(0, simdCount) : Span<byte>.Empty, _numIterations);
								for (int k = 0; k < simdCount; k++)
								{
									colOut[simdRows[k]] = counts[k];
									if (frac != null) frac[simdRows[k]] = fr[k];
								}
							}
							finally
							{
								ArrayPool<double>.Shared.Return(ys);
								ArrayPool<int>.Shared.Return(counts);
								ArrayPool<byte>.Shared.Return(fr);
							}
						}
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				finally
				{
					if (simdRows != null)
						ArrayPool<int>.Shared.Return(simdRows);
				}
				return colOut;
			}

			/// <summary>
			/// Adaptive anti-aliasing over the finished pixel buffer:
			/// 1. mark every pixel whose color differs (any channel > AA_COLOR_THRESHOLD) from one of its 8 neighbors;
			/// 2. replace each marked pixel by the average color of an S x S grid of samples inside it.
			/// Uses the same engine as the render (double SIMD, or perturbation from the same reference orbit).
			/// Stops early if the render is paused or stopped, and then returns false.
			/// </summary>
			private bool RefineAdaptiveAa()
			{
				try
				{
					Stopwatch watch = Stopwatch.StartNew();
					byte[] buf = _pixels;
					int w = _pixW, h = _pixH, stride = _pixStride;
					if (buf == null || w != PlotRect.Width || h != PlotRect.Height || _rowY == null || _rowY.Length < h)
						return true;
					int T = AA_COLOR_THRESHOLD;

					//1. mark (read-only pass: each pixel looks at its own neighbors)
					bool[] mark = new bool[w * h];
					Parallel.For(0, h, row =>
					{
						int r0 = Math.Max(0, row - 1), r1 = Math.Min(h - 1, row + 1);
						for (int col = 0; col < w; col++)
						{
							int o = row * stride + col * 3;
							int c0 = Math.Max(0, col - 1), c1 = Math.Min(w - 1, col + 1);
							bool m = false;
							for (int r2 = r0; r2 <= r1 && !m; r2++)
								for (int c2 = c0; c2 <= c1; c2++)
								{
									int o2 = r2 * stride + c2 * 3;
									if (Math.Abs(buf[o] - buf[o2]) > T || Math.Abs(buf[o + 1] - buf[o2 + 1]) > T ||
										Math.Abs(buf[o + 2] - buf[o2 + 2]) > T)
									{ m = true; break; }
								}
							mark[row * w + col] = m;
						}
					});

					//2. the marked rows of each column (kept for both passes)
					int S = _aaSamples;
					int[][] colRows = new int[w][];
					long totalMarked = 0;
					Parallel.For(0, w, () => 0L, (col, state, sub) =>
					{
						int m = 0;
						for (int row = 0; row < h; row++)
							if (mark[row * w + col]) m++;
						if (m == 0) return sub;
						int[] rows = new int[m];
						m = 0;
						for (int row = 0; row < h; row++)
							if (mark[row * w + col]) rows[m++] = row;
						colRows[col] = rows;
						return sub + m;
					},
					sub => System.Threading.Interlocked.Add(ref totalMarked, sub));

					//3. refine: first a quick 2 x 2 pass (shown as soon as it is done), then the rest of the S x S grid.
					//The 2 x 2 samples are part of the S x S grid (indices a and S-1-a in each direction), so the
					//fine pass only adds the other samples and the total work is the same as S x S alone.
					int[][] colSums = new int[w][];		//B, G, R sums per marked pixel, across both passes
					int[] all = new int[S];
					for (int i = 0; i < S; i++) all[i] = i;
					bool completed;
					if (S > 2)
					{
						int a = (S - 2) / 4;
						int[] quick = { a, S - 1 - a };
						var rest = new List<int>();
						for (int j = 0; j < S; j++)
							if (j != quick[0] && j != quick[1]) rest.Add(j);
						int[] restRows = rest.ToArray();

						SetProgress(eProgressPhase.AaQuick, totalMarked, 2);
						completed = RunAaSamples(colRows, colSums, S, quick, i => quick, 4);
						if (completed)
						{
							Log.Info("Adaptive AA 2x2 preview of {0:#,0} pixels in {1:0} ms", totalMarked, watch.Elapsed.TotalMilliseconds);
							SetProgress(eProgressPhase.AaFine, totalMarked, S);
							completed = RunAaSamples(colRows, colSums, S, all,
								i => (i == quick[0] || i == quick[1]) ? restRows : all, S * S);
						}
					}
					else
					{
						SetProgress(eProgressPhase.AaQuick, totalMarked, S);
						completed = RunAaSamples(colRows, colSums, S, all, i => all, S * S);
					}

					int refined = completed ? (int)totalMarked : 0;
					LastAaRefined = refined;
					LastAaTime = watch.Elapsed;
					Log.Info("Adaptive AA {0}x{0}: refined {1:#,0} of {2:#,0} pixels ({3:0.0}%) in {4:0} ms{5}", S, totalMarked,
						w * h, 100.0 * totalMarked / (w * h), watch.Elapsed.TotalMilliseconds, completed ? "" : " (stopped)");
					return completed;
				}
				catch (Exception ex) { cErrlog.Log(ex); return true; }
			}

			/// <summary>
			/// One anti-aliasing pass: for every marked pixel, adds the samples (xIdx[i], yIdxFor(xIdx[i])[j]) of the
			/// S x S grid to its sums, then writes sums / divisor into the pixel buffer (so the picture shows this pass).
			/// Returns false if the render was paused or stopped.
			/// </summary>
			private bool RunAaSamples(int[][] colRows, int[][] colSums, int S, int[] xIdx, Func<int, int[]> yIdxFor, int divisor)
			{
				byte[] buf = _pixels;
				int w = _pixW, h = _pixH, stride = _pixStride;
				double[] offs = new double[S];
				for (int i = 0; i < S; i++)
					offs[i] = (i + 0.5) / S - 0.5;		//sample centers inside the pixel, -0.5 .. 0.5
				bool pert = _usePerturbation && _refOrbit != null;
				ReferenceOrbit orbit = _refOrbit;
				if (pert && _gpuPerturbFloat)
				{
					int done = RunAaSamplesGpu(colRows, colSums, S, xIdx, yIdxFor, divisor, offs);
					if (done < 0) return false;			//paused or stopped
					if (done >= w) return true;
					Log.Info("GPU AA samples failed at column {0}: the CPU does the rest", done);
					_gpuPerturbFloat = false;
					return RunAaSamplesCpu(colRows, colSums, S, xIdx, yIdxFor, divisor, offs, done);
				}
				return RunAaSamplesCpu(colRows, colSums, S, xIdx, yIdxFor, divisor, offs, 0);
			}

			/// <summary>
			/// RunAaSamples on the GPU (float perturbation, like the picture): the samples of whole columns are gathered
			/// into batches of up to MandelGpu.POINT_BATCH points, computed in one GPU call each, then colored and summed
			/// on the CPU. Returns the number of columns done (w when all are), or -1 if paused or stopped.
			/// </summary>
			private int RunAaSamplesGpu(int[][] colRows, int[][] colSums, int S, int[] xIdx, Func<int, int[]> yIdxFor, int divisor,
				double[] offs)
			{
				byte[] buf = _pixels;
				int w = _pixW, h = _pixH, stride = _pixStride;
				ReferenceOrbit orbit = _refOrbit;
				int refCol = w / 2, refRow = h / 2;
				double sx = _pixStepX, sy = _pixStepY;
				int maxIt = _numIterations;
				bool smooth = _smooth;
				Coloring colors = _colorLookup;
				double cr1 = orbit.Zr[1], ci1 = orbit.Zi[1];
				//dc in the shader's scale (see MandelGpu.DeltaScaleExp): multiplying by a power of two is exact
				int scaleExp = MandelGpu.DeltaScaleExp(Math.Min(Math.Abs(sx), Math.Abs(sy)));
				double up = Math.ScaleB(1.0, scaleExp);
				const int B = MandelGpu.POINT_BATCH;

				//points per column (marked pixels x the samples of this pass)
				int perPixel = 0;
				foreach (int i in xIdx) perPixel += yIdxFor(i).Length;
				float[] dcr = new float[B], dci = new float[B], zr = smooth ? new float[B] : null, zi = smooth ? new float[B] : null;
				int[] cnts = new int[B];
				int[] start = new int[w + 1];

				int col0 = 0;
				while (col0 < w)
				{
					if (RenderStatus != eRenderStatus.Render_InProgress)
						return -1;
					//columns col0 .. col1-1 fit in one batch
					int col1 = col0, pts = 0;
					while (col1 < w)
					{
						int n = (colRows[col1]?.Length ?? 0) * perPixel;
						if (pts + n > B && col1 > col0) break;
						start[col1] = pts;
						pts += n;
						col1++;
					}
					start[col1] = pts;

					//sample positions: per column, sub-column i, marked pixel k, sub-row jj (the CPU path's order)
					Parallel.For(col0, col1, col =>
					{
						int[] rows = colRows[col];
						if (rows == null) return;
						int p = start[col];
						foreach (int i in xIdx)
						{
							int[] yIdx = yIdxFor(i);
							float x = (float)((col - refCol + offs[i]) * sx * up);
							foreach (int row in rows)
								foreach (int j in yIdx)
								{
									dcr[p] = x;
									dci[p] = (float)(-(row - refRow + offs[j]) * sy * up);
									p++;
								}
						}
					});

					if (!MandelGpu.TryComputePointsFloat(orbit, dcr, dci, pts, maxIt, scaleExp, cnts, zr, zi,
						() => RenderStatus != eRenderStatus.Render_InProgress))
						return RenderStatus != eRenderStatus.Render_InProgress ? -1 : col0;

					//color, sum, and show these columns
					Parallel.For(col0, col1, col =>
					{
						int[] rows = colRows[col];
						if (rows == null) return;
						int m = rows.Length;
						int[] sums = colSums[col] ??= new int[m * 3];
						int p = start[col];
						foreach (int i in xIdx)
						{
							int[] yIdx = yIdxFor(i);
							for (int k = 0; k < m; k++)
								foreach (int j in yIdx)
								{
									int cnt = cnts[p];
									Color c;
									if (smooth)
									{
										byte f = cnt < maxIt ? SmoothIter.Fraction(zr[p], zi[p], cr1 + dcr[p], ci1 + dci[p]) : (byte)0;
										c = colors.ColorLookupSmooth(cnt, f, maxIt);
									}
									else
										c = colors.ColorLookup(cnt, maxIt);
									sums[k * 3] += c.B; sums[k * 3 + 1] += c.G; sums[k * 3 + 2] += c.R;
									p++;
								}
						}
						for (int k = 0; k < m; k++)
						{
							int o = rows[k] * stride + col * 3;
							buf[o] = (byte)((sums[k * 3] + divisor / 2) / divisor);
							buf[o + 1] = (byte)((sums[k * 3 + 1] + divisor / 2) / divisor);
							buf[o + 2] = (byte)((sums[k * 3 + 2] + divisor / 2) / divisor);
						}
						System.Threading.Interlocked.Add(ref _progressDone, m);
					});
					_pixDirty = true;
					col0 = col1;
				}
				return w;
			}

			/// <summary>RunAaSamples on the CPU, for columns firstCol and up.</summary>
			private bool RunAaSamplesCpu(int[][] colRows, int[][] colSums, int S, int[] xIdx, Func<int, int[]> yIdxFor, int divisor,
				double[] offs, int firstCol)
			{
				byte[] buf = _pixels;
				int w = _pixW, h = _pixH, stride = _pixStride;
				bool pert = _usePerturbation && _refOrbit != null;
				ReferenceOrbit orbit = _refOrbit;
				BlaTable bla = (_bla != null && ReferenceEquals(_bla.Orbit, orbit)) ? _bla : null;
				int refCol = w / 2, refRow = h / 2;		//same reference pixel as the render
				double sx = _pixStepX, sy = _pixStepY;
				int maxIt = _numIterations;
				bool smooth = _smooth;
				Coloring colors = _colorLookup;

				ParallelLoopResult result = Parallel.For(firstCol, w, (col, state) =>
				{
					if (RenderStatus != eRenderStatus.Render_InProgress)
					{
						state.Stop();
						return;
					}
					int[] rows = colRows[col];
					if (rows == null) return;
					int m = rows.Length;
					int[] sums = colSums[col] ??= new int[m * 3];

					int maxPts = m * S;
					double[] ys = ArrayPool<double>.Shared.Rent(maxPts);
					int[] cnts = ArrayPool<int>.Shared.Rent(maxPts);
					byte[] fr = ArrayPool<byte>.Shared.Rent(maxPts);
					try
					{
						double x0 = pert ? 0.0 : (double)(_complexRect.x0D + iterStep.xD * col);
						foreach (int i in xIdx)
						{
							//one batch per sub-column: all marked pixels x its sub-rows, so the SIMD lanes stay full
							int[] yIdx = yIdxFor(i);
							int ny = yIdx.Length;
							if (ny == 0) continue;
							int pts = m * ny;
							for (int k = 0; k < m; k++)
							{
								int row = rows[k];
								for (int jj = 0; jj < ny; jj++)
								{
									double oy = offs[yIdx[jj]];
									ys[k * ny + jj] = pert ? -(row - refRow + oy) * sy : _rowY[row] - oy * sy;
								}
							}
							if (pert && bla != null)
								bla.ComputePoints((col - refCol + offs[i]) * sx, ys.AsSpan(0, pts),
									cnts.AsSpan(0, pts), fr.AsSpan(0, pts), maxIt);
							else if (pert)
								MandelPerturb.ComputePoints(orbit, (col - refCol + offs[i]) * sx, ys.AsSpan(0, pts),
									cnts.AsSpan(0, pts), fr.AsSpan(0, pts), maxIt);
							else
								MandelSimd.Compute(x0 + offs[i] * sx, ys.AsSpan(0, pts), cnts.AsSpan(0, pts),
									fr.AsSpan(0, pts), maxIt);
							for (int p = 0; p < pts; p++)
							{
								Color c = smooth ? colors.ColorLookupSmooth(cnts[p], fr[p], maxIt)
									: colors.ColorLookup(cnts[p], maxIt);
								int s3 = (p / ny) * 3;
								sums[s3] += c.B; sums[s3 + 1] += c.G; sums[s3 + 2] += c.R;
							}
						}
						for (int k = 0; k < m; k++)
						{
							int o = rows[k] * stride + col * 3;
							buf[o] = (byte)((sums[k * 3] + divisor / 2) / divisor);
							buf[o + 1] = (byte)((sums[k * 3 + 1] + divisor / 2) / divisor);
							buf[o + 2] = (byte)((sums[k * 3 + 2] + divisor / 2) / divisor);
						}
						_pixDirty = true;		//the screen picks up finished columns as they come
						System.Threading.Interlocked.Add(ref _progressDone, m);
					}
					finally
					{
						ArrayPool<double>.Shared.Return(ys);
						ArrayPool<int>.Shared.Return(cnts);
						ArrayPool<byte>.Shared.Return(fr);
					}
				});
				return result.IsCompleted;
			}

			/// <summary>Copies a point of the previous plot (count and, if wanted, its smooth fraction).</summary>
			private void CopyOldPoint(int origCol, int origRow, int row, int[] colOut, byte[] frac)
			{
				colOut[row] = plot[origCol][origRow];
				if (frac != null)
				{
					byte[] old = fracPlot[origCol];
					frac[row] = (old != null) ? old[origRow] : SmoothIter.NONE;
				}
			}

			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
			private void SetColPixelsInBmp(int col, int[] MandVal, byte[] frac)
			{
				//Set pixels for this col in the pixel buffer using color mapping.
				//No lock: each column touches only its own bytes. FlushPixelsToBitmap copies them to _bmpPlot.
				byte[] buf = _pixels;
				if (buf == null || col >= _pixW) return;

				int stride = _pixStride;
				int rows = Math.Min(_pixH, MandVal.Length);
				int offset = col * 3;
				bool smooth = _smooth && frac != null && frac.Length >= rows;
				for (int row = 0; row < rows; row++, offset += stride)
				{
					Color color = smooth
						? _colorLookup.ColorLookupSmooth(MandVal[row], frac[row], _numIterations)
						: _colorLookup.ColorLookup(MandVal[row], _numIterations);
					buf[offset] = color.B;
					buf[offset + 1] = color.G;
					buf[offset + 2] = color.R;
				}
				_pixDirty = true;
				_bmpChanged = true;
			}

			private void SyncPixelsFromBitmap()
			{
				//(re)creates the pixel buffer to match _bmpPlot and copies the bitmap into it
				try
				{
					lock (bitmapLock)
					{
						int w = _bmpPlot.Width, h = _bmpPlot.Height;
						BitmapData data = _bmpPlot.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
						try
						{
							int len = data.Stride * h;
							if (_pixels == null || _pixels.Length != len)
								_pixels = new byte[len];
							_pixStride = data.Stride;
							_pixW = w;
							_pixH = h;
							Marshal.Copy(data.Scan0, _pixels, 0, len);
						}
						finally
						{
							_bmpPlot.UnlockBits(data);
						}
						_pixDirty = false;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void FlushPixelsToBitmap()
			{
				//copies the pixel buffer into _bmpPlot in one go
				try
				{
					lock (bitmapLock)
					{
						if (!_pixDirty || _pixels == null) return;
						_pixDirty = false;
						int w = _bmpPlot.Width, h = _bmpPlot.Height;
						if (w != _pixW || h != _pixH) return;	//bitmap was resized since the buffer was made

						BitmapData data = _bmpPlot.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
						try
						{
							Marshal.Copy(_pixels, 0, data.Scan0, Math.Min(_pixels.Length, data.Stride * h));
						}
						finally
						{
							_bmpPlot.UnlockBits(data);
						}
						_bmpChanged = true;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
			private int MandNumber(double r0, double i0, int RenderDepth, out byte frac)
			{	//tests Complex number C to determine if it is in Mandelbrot set
				//limit n-> inf  Cn = Cn-1 ^ 2 + C0
				// if |Cn| >= 2, return n (and frac, its smooth-coloring fraction)
				//otherwise return RenderDepth
				frac = 0;

				//points inside the main cardioid or the period-2 bulb never escape: skip iterating
				double xq = r0 - 0.25;
				double i0sq = i0 * i0;
				double q = xq * xq + i0sq;
				if (q * (q + xq) <= 0.25 * i0sq)
					return RenderDepth;
				double xb = r0 + 1.0;
				if (xb * xb + i0sq <= 0.0625)
					return RenderDepth;

				int cnt = 1;
				double rnew = r0;
				double inew = i0;
				double rsq = r0 * r0;
				double isq = i0sq;

				while ((cnt < RenderDepth) &&
					((rsq + isq) < 4d))
				{
					//Cn+1 = Cn^2 + C0
					//		= x(n)^2 - y(n)^2 + x(0)  + i [2x(n)y(n) + y(0)]
					inew = 2 * rnew * inew + i0;
					rnew = rsq - isq + r0;
					rsq = rnew * rnew;
					isq = inew * inew;

					cnt++;
				}

				if (cnt < RenderDepth)
					frac = SmoothIter.Fraction(rnew, inew, r0, i0);
				return cnt;
			}

		#endregion //Private Methods

		#region dll calls

			[System.Runtime.InteropServices.DllImport("MandelFunc.dll")]
			private static extern int fnMandelPoint(double r0, double i0, int maxiter);


		#endregion //dll calls
	}
}
