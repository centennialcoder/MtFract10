// MandelGpu.cs - renders Mandelbrot iteration counts on the GPU with a DirectX 12 compute shader (ComputeSharp).
//
// The shader works in float (single precision), which consumer GPUs run very fast (the RTX 4060 runs
// double at only 1/64 of its float speed). Float is only accurate enough for shallow views, so Plot
// decides when to use it (see Plot.GpuMode) and falls back to the CPU otherwise.

using System;
using System.Linq;
using ComputeSharp;

namespace MtFract
{
	public static class MandelGpu
	{
		private static readonly object _lock = new object();
		private static bool _initialized;
		private static GraphicsDevice _device;

		/// <summary>Set before first use to keep DirectX entirely out of the process (MtFract.exe --nogpu).</summary>
		public static bool Disabled;

		//buffers kept between renders (re-made only when the size changes)
		private static ReadOnlyBuffer<float> _xsBuffer;
		private static ReadOnlyBuffer<float> _ysBuffer;
		private static ReadOnlyBuffer<double> _xsBufferD;
		private static ReadOnlyBuffer<double> _ysBufferD;
		private static ReadWriteBuffer<int> _countsBuffer;

		/// <summary>
		/// Most iterations one GPU dispatch may do (pixels x iteration limit). Bigger renders are split into
		/// bands of rows, so no single dispatch runs long enough to trip Windows' 2-second GPU watchdog.
		/// </summary>
		private const double MAX_WORK_PER_DISPATCH = 2e10;

		/// <summary>True when a hardware GPU (not the WARP software fallback) is available.</summary>
		public static bool IsAvailable
		{
			get { Initialize(); return _device != null; }
		}

		/// <summary>True when the GPU can run double-precision shaders.</summary>
		public static bool IsDoubleAvailable
		{
			get { Initialize(); return _device != null && _device.IsDoublePrecisionSupportAvailable(); }
		}

		/// <summary>Name of the GPU in use, or "none".</summary>
		public static string DeviceName
		{
			get { Initialize(); return _device?.Name ?? "none"; }
		}

		private static void Initialize()
		{
			lock (_lock)
			{
				if (_initialized) return;
				_initialized = true;
				if (Disabled)
				{
					Log.Info("GPU: disabled (--nogpu)");
					return;
				}
				try
				{
					//use the hardware GPU with the most dedicated memory (the RTX 4060, not the CPU's built-in Radeon)
					_device = GraphicsDevice.EnumerateDevices()
						.Where(d => d.IsHardwareAccelerated)
						.OrderByDescending(d => (ulong)d.DedicatedMemorySize)
						.FirstOrDefault();
					Log.Info("GPU: {0}", _device?.Name ?? "none found, rendering on the CPU only");
				}
				catch (Exception ex)
				{
					Log.Info("GPU not available: {0}", ex.Message);
					_device = null;
				}
			}
		}

		/// <summary>
		/// Renders every pixel: counts[row * xs.Length + col] = iteration count of (xs[col], ys[row]).
		/// Returns false (and leaves the CPU to do it) if the GPU is not available or fails.
		/// shouldStop is checked between bands so Pause/Stop still work on big renders.
		/// </summary>
		public static bool TryRender(double[] xs, double[] ys, int maxIter, int[] counts, Func<bool> shouldStop,
			bool useDouble = false)
		{
			Initialize();
			if (_device == null) return false;
			if (useDouble)
				return TryRenderDouble(xs, ys, maxIter, counts, shouldStop);

			int width = xs.Length;
			int height = ys.Length;
			lock (_lock)
			{
				try
				{
					float[] xf = new float[width];
					float[] yf = new float[height];
					for (int i = 0; i < width; i++) xf[i] = (float)xs[i];
					for (int i = 0; i < height; i++) yf[i] = (float)ys[i];

					if (_xsBuffer == null || _xsBuffer.Length != width)
					{
						_xsBuffer?.Dispose();
						_xsBuffer = _device.AllocateReadOnlyBuffer<float>(width);
					}
					if (_ysBuffer == null || _ysBuffer.Length != height)
					{
						_ysBuffer?.Dispose();
						_ysBuffer = _device.AllocateReadOnlyBuffer<float>(height);
					}
					if (_countsBuffer == null || _countsBuffer.Length != width * height)
					{
						_countsBuffer?.Dispose();
						_countsBuffer = _device.AllocateReadWriteBuffer<int>(width * height);
					}
					_xsBuffer.CopyFrom(xf);
					_ysBuffer.CopyFrom(yf);

					//rows per dispatch, so each dispatch stays well under the GPU watchdog limit
					int bandRows = (int)Math.Max(1, Math.Min(height, MAX_WORK_PER_DISPATCH / ((double)width * maxIter)));
					for (int row0 = 0; row0 < height; row0 += bandRows)
					{
						if (shouldStop != null && shouldStop())
							return false;
						int rows = Math.Min(bandRows, height - row0);
						_device.For(width, rows, new MandelFloatShader(_countsBuffer, _xsBuffer, _ysBuffer, width, row0, maxIter));
					}

					_countsBuffer.CopyTo(counts.AsSpan(0, width * height));
					return true;
				}
				catch (Exception ex)
				{
					//don't try again this session: render on the CPU instead
					cErrlog.Log(ex);
					Log.Info("GPU render failed, using the CPU from now on: {0}", ex.Message);
					_device = null;
					return false;
				}
			}
		}

		//perturbation buffers (kept between renders; the orbit is re-uploaded only for a new orbit)
		private static ReferenceOrbit _gpuOrbit;
		private static ReadOnlyBuffer<double> _orbitZr, _orbitZi;
		private static ReadOnlyBuffer<double> _pertDcr, _pertDci;
		private static ReadWriteBuffer<double> _pertDr, _pertDi;
		private static ReadWriteBuffer<int> _pertM, _pertN, _pertActive;

		/// <summary>Longest reference orbit uploaded to the GPU (16 bytes per point, so 128 MB).</summary>
		public const int MAX_GPU_ORBIT = 1 << 23;

		/// <summary>Wanted time of one perturbation dispatch (well under the 2 s watchdog, short enough to pause).</summary>
		private const double PERTURB_DISPATCH_MS = 150;

		/// <summary>Number of dispatches and the last chunk size of the last perturbation render (for the log).</summary>
		public static string LastPerturbInfo { get; private set; } = "";

		/// <summary>
		/// Deep view by perturbation, in double, every pixel on the GPU: pixel (col, row) is at
		/// reference + (dcrs[col], dcis[row]). counts[row * width + col] gets its count; if escZr/escZi are given
		/// they get z at the escape (for the smooth-coloring fraction). Same arithmetic as MandelPerturb.Iterate.
		/// Pixel state stays on the GPU, and each dispatch runs every unfinished pixel for a chunk of iterations
		/// sized to take about PERTURB_DISPATCH_MS, so the whole picture is in flight yet no dispatch trips the watchdog.
		/// Returns false if there's no GPU, it fails, or shouldStop() returns true.
		/// </summary>
		public static bool TryRenderPerturbation(ReferenceOrbit orbit, double[] dcrs, double[] dcis, int maxIter,
			int[] counts, double[] escZr, double[] escZi, Func<bool> shouldStop, Action<int> progress = null)
		{
			Initialize();
			if (_device == null || !_device.IsDoublePrecisionSupportAvailable() || orbit.Length < 2 || orbit.Length > MAX_GPU_ORBIT)
				return false;
			int width = dcrs.Length, height = dcis.Length, total = width * height;
			lock (_lock)
			{
				try
				{
					var watch = System.Diagnostics.Stopwatch.StartNew();
					if (!ReferenceEquals(_gpuOrbit, orbit))
					{
						_gpuOrbit = null;
						_orbitZr?.Dispose();
						_orbitZi?.Dispose();
						_orbitZr = _device.AllocateReadOnlyBuffer<double>(orbit.Zr.AsSpan(0, orbit.Length));
						_orbitZi = _device.AllocateReadOnlyBuffer<double>(orbit.Zi.AsSpan(0, orbit.Length));
						_gpuOrbit = orbit;
					}
					Realloc(ref _pertDcr, width);
					Realloc(ref _pertDci, height);
					Realloc(ref _pertDr, total);
					Realloc(ref _pertDi, total);
					Realloc(ref _pertM, total);
					Realloc(ref _pertN, total);
					Realloc(ref _pertActive, 1);
					Realloc(ref _countsBuffer, total);
					_pertDcr.CopyFrom(dcrs);
					_pertDci.CopyFrom(dcis);
					_device.For(width, height, new PerturbInitShader(_countsBuffer, _pertDr, _pertDi, _pertM, _pertN, width));

					//iterations per dispatch: start small, then aim at PERTURB_DISPATCH_MS per dispatch
					int chunk = 64;
					int[] active = new int[1];
					int[] zero = new int[1];
					int dispatches = 0;
					while (true)
					{
						if (shouldStop != null && shouldStop())
							return false;
						_pertActive.CopyFrom(zero);
						var t = System.Diagnostics.Stopwatch.StartNew();
						_device.For(width, height, new PerturbDoubleShader(_countsBuffer, _pertDr, _pertDi, _pertM, _pertN, _pertActive,
							_orbitZr, _orbitZi, _pertDcr, _pertDci, width, orbit.Length - 1, maxIter, chunk));
						_pertActive.CopyTo(active);
						double ms = t.Elapsed.TotalMilliseconds;
						dispatches++;
						progress?.Invoke(active[0]);
						if (active[0] == 0)
							break;
						double scale = Math.Clamp(PERTURB_DISPATCH_MS / Math.Max(ms, 1.0), 0.5, 4.0);
						chunk = (int)Math.Clamp(chunk * scale, 16, 1 << 20);
					}

					_countsBuffer.CopyTo(counts.AsSpan(0, total));
					if (escZr != null) _pertDr.CopyTo(escZr.AsSpan(0, total));
					if (escZi != null) _pertDi.CopyTo(escZi.AsSpan(0, total));
					LastPerturbInfo = string.Format("{0} dispatches, last chunk {1:#,0} iter", dispatches, chunk);
					Log.Info("GPU perturbation: {0}, {1:0} ms", LastPerturbInfo, watch.Elapsed.TotalMilliseconds);
					return true;
				}
				catch (Exception ex)
				{
					cErrlog.Log(ex);
					Log.Info("GPU perturbation failed: {0}", ex.Message);
					return false;
				}
			}
		}

		//float perturbation: one set of buffers for the whole picture, one for point lists (AA samples)
		private static ReferenceOrbit _gpuOrbitF;
		private static ReadOnlyBuffer<float> _orbitZrF, _orbitZiF;

		private sealed class FloatJob
		{
			public ReadOnlyBuffer<float> Dcr, Dci;
			public ReadWriteBuffer<float> Dr, Di;
			public ReadWriteBuffer<int> M, N, Counts;
		}
		private static readonly FloatJob _imageJob = new FloatJob(), _pointJob = new FloatJob();

		/// <summary>
		/// Smallest pixel spacing for the float perturbation shader. Float's exponent ends near 1e-38 (and GPUs flush
		/// smaller values to 0), so the shader keeps dc and the deltas scaled up by 2^DeltaScaleExp (see there). With
		/// the scale at its limit of 2^MAX_DELTA_SCALE_EXP, a one-pixel dc at this spacing is still about 2^-91 in the
		/// shader, far enough above float's 2^-126 for the products in the loop.
		/// </summary>
		public const double MIN_FLOAT_PERTURB_STEP = 1e-45;

		/// <summary>
		/// Largest scale exponent. A delta is at most about 32 (|z|, |Z| &lt;= 2 before the escape), so a scaled delta
		/// is at most 2^(S + 5). The loop computes the d^2 term as (d * 2^-S) * d, but the shader compiler may reorder
		/// that to d * d * 2^-S, so the square of a scaled delta must also fit in float: 2^(2 * (58 + 5)) = 2^126.
		/// (Measured: on the deep bench view S = 63 gives the same picture as S = 40, S = 64 differs, S = 70 is wrong.)
		/// </summary>
		public const int MAX_DELTA_SCALE_EXP = 58;

		/// <summary>
		/// The shader stores dc and the deltas times 2^S, with S chosen from the pixel spacing so a one-pixel dc is
		/// about 1. Multiplying by a power of two is exact, so this changes nothing except that values which would
		/// underflow float (below ~1e-38) no longer do. Callers of TryComputePointsFloat scale their dc with this too.
		/// </summary>
		public static int DeltaScaleExp(double pixelStep)
		{
			double s = Math.Abs(pixelStep);
			if (!(s > 0) || s >= 1e-20) return 0;		//no scaling needed (and none used before deep views needed it)
			return Math.Clamp(-Math.ILogB(s), 0, MAX_DELTA_SCALE_EXP);
		}

		private const int POINT_ROW_WIDTH = 4096;
		/// <summary>Points per TryComputePointsFloat call (POINT_ROW_WIDTH x 1024). Callers pass arrays of this length.</summary>
		public const int POINT_BATCH = POINT_ROW_WIDTH * 1024;

		/// <summary>
		/// Same as TryRenderPerturbation, with the reference orbit, dc and the deltas in float: consumer GPUs run
		/// float about 64x faster than double. Perturbation only needs relative precision in the deltas, which float
		/// has (24 bits). The counts differ from the double loops only in chaotic pixels (see plan.md part 5).
		/// </summary>
		/// scaleExp: DeltaScaleExp of the pixel spacing (dc is passed unscaled).
		public static bool TryRenderPerturbationFloat(ReferenceOrbit orbit, double[] dcrs, double[] dcis, int maxIter, int scaleExp,
			int[] counts, double[] escZr, double[] escZi, Func<bool> shouldStop, Action<int> progress = null)
		{
			int width = dcrs.Length, height = dcis.Length, total = width * height;
			float[] dcrF = new float[width], dciF = new float[height];
			double up = Math.ScaleB(1.0, scaleExp);		//exact: a power of two
			for (int i = 0; i < width; i++) dcrF[i] = (float)(dcrs[i] * up);
			for (int i = 0; i < height; i++) dciF[i] = (float)(dcis[i] * up);
			float[] fr = escZr != null ? new float[total] : null;
			float[] fi = escZi != null ? new float[total] : null;
			if (!RunFloat(_imageJob, orbit, dcrF, dciF, width, height, 0, total, maxIter, scaleExp, counts, fr, fi, shouldStop, "picture", progress))
				return false;
			if (fr != null)
				for (int i = 0; i < total; i++)
				{
					escZr[i] = fr[i];
					escZi[i] = fi[i];
				}
			return true;
		}

		/// <summary>
		/// Float perturbation for a list of points: point k is at reference + (dcr[k], dci[k]), k &lt; n.
		/// All arrays must have POINT_BATCH elements. escZr/escZi (optional) get z at the escape.
		/// dcr and dci are already scaled by 2^scaleExp (DeltaScaleExp of the pixel spacing).
		/// </summary>
		public static bool TryComputePointsFloat(ReferenceOrbit orbit, float[] dcr, float[] dci, int n, int maxIter, int scaleExp,
			int[] counts, float[] escZr, float[] escZi, Func<bool> shouldStop)
		{
			if (n <= 0) return true;
			if (dcr.Length != POINT_BATCH || dci.Length != POINT_BATCH || counts.Length != POINT_BATCH)
				throw new ArgumentException("arrays must have POINT_BATCH elements");
			int rows = (n + POINT_ROW_WIDTH - 1) / POINT_ROW_WIDTH;
			return RunFloat(_pointJob, orbit, dcr, dci, POINT_ROW_WIDTH, rows, 1, n, maxIter, scaleExp, counts, escZr, escZi, shouldStop, "points", null);
		}

		/// <summary>
		/// Runs the float shader over a width x height grid. pointMode 0: pixel (col, row) has dc (dcr[col], dci[row]);
		/// pointMode 1: thread k = row * width + col (k &lt; n) has dc (dcr[k], dci[k]).
		/// </summary>
		private static bool RunFloat(FloatJob job, ReferenceOrbit orbit, float[] dcr, float[] dci, int width, int height,
			int pointMode, int n, int maxIter, int scaleExp, int[] counts, float[] escZr, float[] escZi, Func<bool> shouldStop, string what, Action<int> progress)
		{
			Initialize();
			if (_device == null || orbit.Length < 2 || orbit.Length > MAX_GPU_ORBIT)
				return false;
			int cells = pointMode == 0 ? width * height : dcr.Length;		//buffer sizes (a point job always uses POINT_BATCH)
			lock (_lock)
			{
				try
				{
					var watch = System.Diagnostics.Stopwatch.StartNew();
					if (!ReferenceEquals(_gpuOrbitF, orbit))
					{
						_gpuOrbitF = null;
						_orbitZrF?.Dispose();
						_orbitZiF?.Dispose();
						float[] zr = new float[orbit.Length], zi = new float[orbit.Length];
						for (int i = 0; i < orbit.Length; i++)
						{
							zr[i] = (float)orbit.Zr[i];
							zi[i] = (float)orbit.Zi[i];
						}
						_orbitZrF = _device.AllocateReadOnlyBuffer<float>(zr);
						_orbitZiF = _device.AllocateReadOnlyBuffer<float>(zi);
						_gpuOrbitF = orbit;
					}
					Realloc(ref job.Dcr, dcr.Length);
					Realloc(ref job.Dci, dci.Length);
					Realloc(ref job.Dr, cells);
					Realloc(ref job.Di, cells);
					Realloc(ref job.M, cells);
					Realloc(ref job.N, cells);
					Realloc(ref job.Counts, cells);
					Realloc(ref _pertActive, 1);
					job.Dcr.CopyFrom(dcr);
					job.Dci.CopyFrom(dci);
					_device.For(width, height, new PerturbInitFloatShader(job.Counts, job.Dr, job.Di, job.M, job.N, width));

					//iterations per dispatch: start small, then aim at PERTURB_DISPATCH_MS per dispatch
					int chunk = 256;
					int[] active = new int[1];
					int[] zero = new int[1];
					int dispatches = 0;
					while (true)
					{
						if (shouldStop != null && shouldStop())
							return false;
						_pertActive.CopyFrom(zero);
						var t = System.Diagnostics.Stopwatch.StartNew();
						_device.For(width, height, new PerturbFloatShader(job.Counts, job.Dr, job.Di, job.M, job.N, _pertActive,
							_orbitZrF, _orbitZiF, job.Dcr, job.Dci, width, orbit.Length - 1, maxIter, chunk, pointMode, n,
							(float)Math.ScaleB(1.0, -scaleExp), (float)Math.ScaleB(1.0, scaleExp)));
						_pertActive.CopyTo(active);
						double ms = t.Elapsed.TotalMilliseconds;
						dispatches++;
						progress?.Invoke(active[0]);
						if (active[0] == 0)
							break;
						double scale = Math.Clamp(PERTURB_DISPATCH_MS / Math.Max(ms, 1.0), 0.5, 4.0);
						chunk = (int)Math.Clamp(chunk * scale, 16, 1 << 20);
					}

					job.Counts.CopyTo(counts.AsSpan(0, cells));
					if (escZr != null) job.Dr.CopyTo(escZr.AsSpan(0, cells));
					if (escZi != null) job.Di.CopyTo(escZi.AsSpan(0, cells));
					LastPerturbInfo = string.Format("{0} dispatches, last chunk {1:#,0} iter", dispatches, chunk);
					Log.Info("GPU perturbation (float, {0}): {1:#,0} points, {2}, {3:0} ms", what, n, LastPerturbInfo,
						watch.Elapsed.TotalMilliseconds);
					return true;
				}
				catch (Exception ex)
				{
					cErrlog.Log(ex);
					Log.Info("GPU float perturbation failed: {0}", ex.Message);
					return false;
				}
			}
		}

		private static void Realloc<T>(ref ReadOnlyBuffer<T> buffer, int length) where T : unmanaged
		{
			if (buffer != null && buffer.Length == length) return;
			buffer?.Dispose();
			buffer = _device.AllocateReadOnlyBuffer<T>(length);
		}

		private static void Realloc<T>(ref ReadWriteBuffer<T> buffer, int length) where T : unmanaged
		{
			if (buffer != null && buffer.Length == length) return;
			buffer?.Dispose();
			buffer = _device.AllocateReadWriteBuffer<T>(length);
		}

		private static bool TryRenderDouble(double[] xs, double[] ys, int maxIter, int[] counts, Func<bool> shouldStop)
		{
			if (!_device.IsDoublePrecisionSupportAvailable()) return false;
			int width = xs.Length;
			int height = ys.Length;
			lock (_lock)
			{
				try
				{
					if (_xsBufferD == null || _xsBufferD.Length != width)
					{
						_xsBufferD?.Dispose();
						_xsBufferD = _device.AllocateReadOnlyBuffer<double>(width);
					}
					if (_ysBufferD == null || _ysBufferD.Length != height)
					{
						_ysBufferD?.Dispose();
						_ysBufferD = _device.AllocateReadOnlyBuffer<double>(height);
					}
					if (_countsBuffer == null || _countsBuffer.Length != width * height)
					{
						_countsBuffer?.Dispose();
						_countsBuffer = _device.AllocateReadWriteBuffer<int>(width * height);
					}
					_xsBufferD.CopyFrom(xs);
					_ysBufferD.CopyFrom(ys);

					//double runs far slower than float on consumer GPUs: smaller bands keep each dispatch short
					int bandRows = (int)Math.Max(1, Math.Min(height, MAX_WORK_PER_DISPATCH / 32 / ((double)width * maxIter)));
					for (int row0 = 0; row0 < height; row0 += bandRows)
					{
						if (shouldStop != null && shouldStop())
							return false;
						int rows = Math.Min(bandRows, height - row0);
						_device.For(width, rows, new MandelDoubleShader(_countsBuffer, _xsBufferD, _ysBufferD, width, row0, maxIter));
					}

					_countsBuffer.CopyTo(counts.AsSpan(0, width * height));
					return true;
				}
				catch (Exception ex)
				{
					cErrlog.Log(ex);
					Log.Info("GPU double render failed: {0}", ex.Message);
					return false;
				}
			}
		}
	}

	/// <summary>
	/// One GPU thread per pixel. Same algorithm as Plot.MandNumber, in double
	/// (consumer GPUs run double much slower than float: the RTX 4060 at 1/64 speed).
	/// </summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	[RequiresDoublePrecisionSupport]
	internal readonly partial struct MandelDoubleShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadOnlyBuffer<double> xs;
		private readonly ReadOnlyBuffer<double> ys;
		private readonly int width;
		private readonly int rowOffset;
		private readonly int maxIter;

		public MandelDoubleShader(ReadWriteBuffer<int> counts, ReadOnlyBuffer<double> xs, ReadOnlyBuffer<double> ys,
			int width, int rowOffset, int maxIter)
		{
			this.counts = counts;
			this.xs = xs;
			this.ys = ys;
			this.width = width;
			this.rowOffset = rowOffset;
			this.maxIter = maxIter;
		}

		public void Execute()
		{
			int col = ThreadIds.X;
			int row = ThreadIds.Y + rowOffset;
			double x = xs[col];
			double y = ys[row];

			double ysq = y * y;
			double xq = x - 0.25;
			double q = xq * xq + ysq;
			double xb = x + 1.0;
			if ((q * (q + xq) <= 0.25 * ysq) || (xb * xb + ysq <= 0.0625))
			{
				counts[row * width + col] = maxIter;
				return;
			}

			int cnt = 1;
			double zr = x;
			double zi = y;
			double zr2 = x * x;
			double zi2 = ysq;
			while ((cnt < maxIter) && ((zr2 + zi2) < 4.0))
			{
				zi = 2.0 * zr * zi + y;
				zr = zr2 - zi2 + x;
				zr2 = zr * zr;
				zi2 = zi * zi;
				cnt++;
			}
			counts[row * width + col] = cnt;
		}
	}

	/// <summary>Perturbation start state: d = 0, m = 0, n = 0, count 0 (= still running).</summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	[RequiresDoublePrecisionSupport]
	internal readonly partial struct PerturbInitShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadWriteBuffer<double> dr;
		private readonly ReadWriteBuffer<double> di;
		private readonly ReadWriteBuffer<int> ms;
		private readonly ReadWriteBuffer<int> ns;
		private readonly int width;

		public PerturbInitShader(ReadWriteBuffer<int> counts, ReadWriteBuffer<double> dr, ReadWriteBuffer<double> di,
			ReadWriteBuffer<int> ms, ReadWriteBuffer<int> ns, int width)
		{
			this.counts = counts;
			this.dr = dr;
			this.di = di;
			this.ms = ms;
			this.ns = ns;
			this.width = width;
		}

		public void Execute()
		{
			int idx = ThreadIds.Y * width + ThreadIds.X;
			counts[idx] = 0;
			dr[idx] = 0.0;
			di[idx] = 0.0;
			ms[idx] = 0;
			ns[idx] = 0;
		}
	}

	/// <summary>
	/// Up to `chunk` perturbation iterations for every unfinished pixel, continuing from the state in the buffers.
	/// The same operations in the same order as MandelPerturb.Iterate (d = 2 Z d + d^2 + dc, escape, maxIter, rebase).
	/// A finished pixel gets its count, and dr/di then hold z at the escape. Pixels still running add 1 to active[0].
	/// </summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	[RequiresDoublePrecisionSupport]
	[CompileOptions(CompileOptions.IeeeStrictness | CompileOptions.OptimizationLevel3)]
	internal readonly partial struct PerturbDoubleShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadWriteBuffer<double> dr;
		private readonly ReadWriteBuffer<double> di;
		private readonly ReadWriteBuffer<int> ms;
		private readonly ReadWriteBuffer<int> ns;
		private readonly ReadWriteBuffer<int> active;
		private readonly ReadOnlyBuffer<double> zrs;
		private readonly ReadOnlyBuffer<double> zis;
		private readonly ReadOnlyBuffer<double> dcrs;
		private readonly ReadOnlyBuffer<double> dcis;
		private readonly int width;
		private readonly int last;
		private readonly int maxIter;
		private readonly int chunk;

		public PerturbDoubleShader(ReadWriteBuffer<int> counts, ReadWriteBuffer<double> dr, ReadWriteBuffer<double> di,
			ReadWriteBuffer<int> ms, ReadWriteBuffer<int> ns, ReadWriteBuffer<int> active,
			ReadOnlyBuffer<double> zrs, ReadOnlyBuffer<double> zis, ReadOnlyBuffer<double> dcrs, ReadOnlyBuffer<double> dcis,
			int width, int last, int maxIter, int chunk)
		{
			this.counts = counts;
			this.dr = dr;
			this.di = di;
			this.ms = ms;
			this.ns = ns;
			this.active = active;
			this.zrs = zrs;
			this.zis = zis;
			this.dcrs = dcrs;
			this.dcis = dcis;
			this.width = width;
			this.last = last;
			this.maxIter = maxIter;
			this.chunk = chunk;
		}

		public void Execute()
		{
			int col = ThreadIds.X;
			int row = ThreadIds.Y;
			int idx = row * width + col;
			if (counts[idx] != 0)
				return;

			double dcr = dcrs[col];
			double dci = dcis[row];
			double dzr = dr[idx];
			double dzi = di[idx];
			int m = ms[idx];
			int n = ns[idx];

			for (int k = 0; k < chunk; k++)
			{
				double zr0 = zrs[m];
				double zi0 = zis[m];
				double ndr = 2.0 * (zr0 * dzr - zi0 * dzi) + (dzr * dzr - dzi * dzi) + dcr;
				double ndi = 2.0 * (zr0 * dzi + zi0 * dzr) + 2.0 * dzr * dzi + dci;
				dzr = ndr;
				dzi = ndi;
				m++;
				n++;

				double zr = zrs[m] + dzr;
				double zi = zis[m] + dzi;
				double mag = zr * zr + zi * zi;

				if (n >= maxIter)
				{
					counts[idx] = maxIter;
					return;
				}
				if (mag >= 4.0)
				{
					counts[idx] = n;
					dr[idx] = zr;
					di[idx] = zi;
					return;
				}
				if (mag < dzr * dzr + dzi * dzi || m == last)
				{
					dzr = zr;
					dzi = zi;
					m = 0;
				}
			}

			dr[idx] = dzr;
			di[idx] = dzi;
			ms[idx] = m;
			ns[idx] = n;
			Hlsl.InterlockedAdd(ref active[0], 1);
		}
	}

	/// <summary>Float perturbation start state (see PerturbInitShader).</summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	internal readonly partial struct PerturbInitFloatShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadWriteBuffer<float> dr;
		private readonly ReadWriteBuffer<float> di;
		private readonly ReadWriteBuffer<int> ms;
		private readonly ReadWriteBuffer<int> ns;
		private readonly int width;

		public PerturbInitFloatShader(ReadWriteBuffer<int> counts, ReadWriteBuffer<float> dr, ReadWriteBuffer<float> di,
			ReadWriteBuffer<int> ms, ReadWriteBuffer<int> ns, int width)
		{
			this.counts = counts;
			this.dr = dr;
			this.di = di;
			this.ms = ms;
			this.ns = ns;
			this.width = width;
		}

		public void Execute()
		{
			int idx = ThreadIds.Y * width + ThreadIds.X;
			counts[idx] = 0;
			dr[idx] = 0.0f;
			di[idx] = 0.0f;
			ms[idx] = 0;
			ns[idx] = 0;
		}
	}

	/// <summary>
	/// PerturbDoubleShader in float (orbit, dc and deltas). pointMode 0: thread (col, row) is pixel (col, row) with
	/// dc (dcrs[col], dcis[row]); pointMode 1: thread idx = row * width + col is point idx with dc (dcrs[idx], dcis[idx]),
	/// and threads from count on do nothing.
	/// </summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	internal readonly partial struct PerturbFloatShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadWriteBuffer<float> dr;
		private readonly ReadWriteBuffer<float> di;
		private readonly ReadWriteBuffer<int> ms;
		private readonly ReadWriteBuffer<int> ns;
		private readonly ReadWriteBuffer<int> active;
		private readonly ReadOnlyBuffer<float> zrs;
		private readonly ReadOnlyBuffer<float> zis;
		private readonly ReadOnlyBuffer<float> dcrs;
		private readonly ReadOnlyBuffer<float> dcis;
		private readonly int width;
		private readonly int last;
		private readonly int maxIter;
		private readonly int chunk;
		private readonly int pointMode;
		private readonly int count;
		private readonly float down;		//2^-S: scaled delta to real
		private readonly float up;			//2^S: real to scaled delta

		public PerturbFloatShader(ReadWriteBuffer<int> counts, ReadWriteBuffer<float> dr, ReadWriteBuffer<float> di,
			ReadWriteBuffer<int> ms, ReadWriteBuffer<int> ns, ReadWriteBuffer<int> active,
			ReadOnlyBuffer<float> zrs, ReadOnlyBuffer<float> zis, ReadOnlyBuffer<float> dcrs, ReadOnlyBuffer<float> dcis,
			int width, int last, int maxIter, int chunk, int pointMode, int count, float down, float up)
		{
			this.down = down;
			this.up = up;
			this.counts = counts;
			this.dr = dr;
			this.di = di;
			this.ms = ms;
			this.ns = ns;
			this.active = active;
			this.zrs = zrs;
			this.zis = zis;
			this.dcrs = dcrs;
			this.dcis = dcis;
			this.width = width;
			this.last = last;
			this.maxIter = maxIter;
			this.chunk = chunk;
			this.pointMode = pointMode;
			this.count = count;
		}

		public void Execute()
		{
			int col = ThreadIds.X;
			int row = ThreadIds.Y;
			int idx = row * width + col;
			if (idx >= count)
				return;
			if (counts[idx] != 0)
				return;

			float dcr = 0.0f;
			float dci = 0.0f;
			if (pointMode == 0)
			{
				dcr = dcrs[col];
				dci = dcis[row];
			}
			else
			{
				dcr = dcrs[idx];
				dci = dcis[idx];
			}
			float dzr = dr[idx];
			float dzi = di[idx];
			int m = ms[idx];
			int n = ns[idx];

			//dcr, dci, dzr and dzi are scaled by 2^S (up), so deep views don't underflow float; real = scaled * down.
			//With S = 0 (up = down = 1) this is the plain loop. Powers of two scale exactly, so the results only
			//differ where the unscaled values would have underflowed.
			for (int k = 0; k < chunk; k++)
			{
				float zr0 = zrs[m];
				float zi0 = zis[m];
				float rdr = dzr * down;		//real delta (only for the d^2 term: it underflows to 0 where it doesn't matter)
				float rdi = dzi * down;
				float ndr = 2.0f * (zr0 * dzr - zi0 * dzi) + (rdr * dzr - rdi * dzi) + dcr;
				float ndi = 2.0f * (zr0 * dzi + zi0 * dzr) + 2.0f * rdr * dzi + dci;
				dzr = ndr;
				dzi = ndi;
				m++;
				n++;

				rdr = dzr * down;
				rdi = dzi * down;
				float zr = zrs[m] + rdr;
				float zi = zis[m] + rdi;
				float mag = zr * zr + zi * zi;

				if (n >= maxIter)
				{
					counts[idx] = maxIter;
					return;
				}
				if (mag >= 4.0f)
				{
					counts[idx] = n;
					dr[idx] = zr;
					di[idx] = zi;
					return;
				}
				//rebase test |z| < |d|: below about 1e-19 the squares underflow (GPUs flush them to 0), so compare
				//them scaled by 1/max(|dr|, |di|) instead (z brought to the deltas' scale first; if that overflows,
				//|z| is far larger than |d| and the comparison is rightly false)
				float dd = rdr * rdr + rdi * rdi;
				bool rebase = mag < dd;
				if (!rebase && dd < 1e-24f)
				{
					float ar = dzr < 0.0f ? -dzr : dzr;
					float ai = dzi < 0.0f ? -dzi : dzi;
					float big = ar > ai ? ar : ai;
					if (big > 0.0f)
					{
						float s = 1.0f / big;
						float szr = (zr * up) * s;
						float szi = (zi * up) * s;
						float sdr = dzr * s;
						float sdi = dzi * s;
						rebase = szr * szr + szi * szi < sdr * sdr + sdi * sdi;
					}
				}
				if (rebase || m == last)
				{
					dzr = zr * up;
					dzi = zi * up;
					m = 0;
				}
			}

			dr[idx] = dzr;
			di[idx] = dzi;
			ms[idx] = m;
			ns[idx] = n;
			Hlsl.InterlockedAdd(ref active[0], 1);
		}
	}

	/// <summary>
	/// One GPU thread per pixel. Same algorithm as Plot.MandNumber, in float.
	/// </summary>
	[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
	[GeneratedComputeShaderDescriptor]
	internal readonly partial struct MandelFloatShader : IComputeShader
	{
		private readonly ReadWriteBuffer<int> counts;
		private readonly ReadOnlyBuffer<float> xs;
		private readonly ReadOnlyBuffer<float> ys;
		private readonly int width;
		private readonly int rowOffset;
		private readonly int maxIter;

		public MandelFloatShader(ReadWriteBuffer<int> counts, ReadOnlyBuffer<float> xs, ReadOnlyBuffer<float> ys,
			int width, int rowOffset, int maxIter)
		{
			this.counts = counts;
			this.xs = xs;
			this.ys = ys;
			this.width = width;
			this.rowOffset = rowOffset;
			this.maxIter = maxIter;
		}

		public void Execute()
		{
			int col = ThreadIds.X;
			int row = ThreadIds.Y + rowOffset;
			float x = xs[col];
			float y = ys[row];

			//points inside the main cardioid or the period-2 bulb never escape
			float ysq = y * y;
			float xq = x - 0.25f;
			float q = xq * xq + ysq;
			float xb = x + 1.0f;
			if ((q * (q + xq) <= 0.25f * ysq) || (xb * xb + ysq <= 0.0625f))
			{
				counts[row * width + col] = maxIter;
				return;
			}

			int cnt = 1;
			float zr = x;
			float zi = y;
			float zr2 = x * x;
			float zi2 = ysq;
			while ((cnt < maxIter) && ((zr2 + zi2) < 4.0f))
			{
				zi = 2.0f * zr * zi + y;
				zr = zr2 - zi2 + x;
				zr2 = zr * zr;
				zi2 = zi * zi;
				cnt++;
			}
			counts[row * width + col] = cnt;
		}
	}
}
