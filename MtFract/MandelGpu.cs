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
