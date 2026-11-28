// MandelSimd.cs - computes Mandelbrot iteration counts several pixels at a time with SIMD
// (AVX-512: 8 doubles per instruction, AVX2: 4, otherwise one at a time).
//
// The arithmetic is the same as Plot.MandNumber(double,...), operation for operation and in the
// same order (no fused multiply-add), so the results are bit-for-bit identical to the scalar code.

using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace MtFract
{
	public static class MandelSimd
	{
		/// <summary>Number of pixels computed per instruction on this machine: 8, 4 or 1.</summary>
		public static readonly int Lanes =
			Vector512.IsHardwareAccelerated ? 8 :
			Vector256.IsHardwareAccelerated ? 4 : 1;

		/// <summary>Short description for logs and the benchmark file.</summary>
		public static string Description =>
			Lanes == 8 ? "AVX-512 x8" : Lanes == 4 ? "AVX2 x4" : "scalar";

		/// <summary>
		/// Iteration counts for the points (x, ys[k]), written to counts[k].
		/// Same result as calling MandNumber(x, ys[k], maxIter) for each k.
		/// </summary>
		public static void Compute(double x, ReadOnlySpan<double> ys, Span<int> counts, int maxIter)
		{
			Compute(x, ys, counts, Span<byte>.Empty, maxIter);
		}

		/// <summary>
		/// Same, and when frac is not empty also the smooth-coloring fraction of each escaped point
		/// (SmoothIter.Fraction). The counts are the same either way.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public static void Compute(double x, ReadOnlySpan<double> ys, Span<int> counts, Span<byte> frac, int maxIter)
		{
			int n = ys.Length;
			bool smooth = !frac.IsEmpty;
			int[] pendingRows = ArrayPool<int>.Shared.Rent(n);
			double[] pendingY = ArrayPool<double>.Shared.Rent(n + 8);
			try
			{
				//points inside the main cardioid or the period-2 bulb never escape: no need to iterate
				int pending = 0;
				double xq = x - 0.25;
				double xb = x + 1.0;
				for (int k = 0; k < n; k++)
				{
					double y = ys[k];
					double ysq = y * y;
					double q = xq * xq + ysq;
					if ((q * (q + xq) <= 0.25 * ysq) || (xb * xb + ysq <= 0.0625))
					{
						counts[k] = maxIter;
					}
					else
					{
						pendingRows[pending] = k;
						pendingY[pending] = y;
						pending++;
					}
				}

				//the rest in groups of Lanes; a short last group is padded with its last value
				int start = 0;
				if (Lanes == 8)
				{
					Span<double> group = stackalloc double[8];
					Span<int> result = stackalloc int[8];
					Span<byte> fr = stackalloc byte[8];
					for (; start < pending; start += 8)
					{
						FillGroup(pendingY, start, pending, group);
						Iterate512(x, group, result, fr, smooth, maxIter);
						Store(pendingRows, start, pending, result, counts, fr, frac);
					}
				}
				else if (Lanes == 4)
				{
					Span<double> group = stackalloc double[4];
					Span<int> result = stackalloc int[4];
					Span<byte> fr = stackalloc byte[4];
					for (; start < pending; start += 4)
					{
						FillGroup(pendingY, start, pending, group);
						Iterate256(x, group, result, fr, smooth, maxIter);
						Store(pendingRows, start, pending, result, counts, fr, frac);
					}
				}
				else
				{
					for (; start < pending; start++)
					{
						int row = pendingRows[start];
						counts[row] = IterateScalar(x, pendingY[start], maxIter, out byte f);
						if (smooth) frac[row] = f;
					}
				}
			}
			finally
			{
				ArrayPool<int>.Shared.Return(pendingRows);
				ArrayPool<double>.Shared.Return(pendingY);
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void FillGroup(double[] pendingY, int start, int pending, Span<double> group)
		{
			for (int lane = 0; lane < group.Length; lane++)
			{
				int idx = start + lane;
				group[lane] = pendingY[idx < pending ? idx : pending - 1];
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void Store(int[] pendingRows, int start, int pending, Span<int> result, Span<int> counts,
			Span<byte> fr, Span<byte> frac)
		{
			int take = Math.Min(result.Length, pending - start);
			for (int lane = 0; lane < take; lane++)
				counts[pendingRows[start + lane]] = result[lane];
			if (!frac.IsEmpty)
				for (int lane = 0; lane < take; lane++)
					frac[pendingRows[start + lane]] = fr[lane];
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static void Iterate512(double x, ReadOnlySpan<double> ys, Span<int> result, Span<byte> fr, bool smooth, int maxIter)
		{
			Vector512<double> cr = Vector512.Create(x);
			Vector512<double> ci = Vector512.Create(ys);
			Vector512<double> two = Vector512.Create(2.0);
			Vector512<double> four = Vector512.Create(4.0);
			Vector512<double> one = Vector512.Create(1.0);

			Vector512<double> zr = cr, zi = ci;
			Vector512<double> zr2 = zr * zr, zi2 = zi * zi;
			Vector512<double> count = one;
			Vector512<double> active = Vector512<double>.AllBitsSet;
			Vector512<double> escR = Vector512<double>.Zero, escI = Vector512<double>.Zero;	//z where each lane escaped
			ulong activeBits = 0xFF;

			for (int cnt = 1; cnt < maxIter; cnt++)
			{
				//a lane stops counting the first time |z|^2 >= 4 (checked before each step, like the scalar loop)
				Vector512<double> still = active & Vector512.LessThan(zr2 + zi2, four);
				ulong stillBits = Vector512.ExtractMostSignificantBits(still);
				if (smooth && stillBits != activeBits)
				{	//some lanes just escaped: keep their z (stopped lanes keep iterating and would overflow)
					Vector512<double> justDone = Vector512.AndNot(active, still);
					escR = Vector512.ConditionalSelect(justDone, zr, escR);
					escI = Vector512.ConditionalSelect(justDone, zi, escI);
				}
				active = still;
				activeBits = stillBits;
				if (stillBits == 0)
					break;

				//z = z^2 + c, same operations and order as MandNumber
				zi = two * zr * zi + ci;
				zr = zr2 - zi2 + cr;
				zr2 = zr * zr;
				zi2 = zi * zi;
				count += one & active;
			}

			for (int lane = 0; lane < 8; lane++)
			{
				int c = (int)count.GetElement(lane);
				result[lane] = c;
				if (smooth && c < maxIter)
					fr[lane] = SmoothIter.Fraction(escR.GetElement(lane), escI.GetElement(lane), x, ys[lane]);
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static void Iterate256(double x, ReadOnlySpan<double> ys, Span<int> result, Span<byte> fr, bool smooth, int maxIter)
		{
			Vector256<double> cr = Vector256.Create(x);
			Vector256<double> ci = Vector256.Create(ys);
			Vector256<double> two = Vector256.Create(2.0);
			Vector256<double> four = Vector256.Create(4.0);
			Vector256<double> one = Vector256.Create(1.0);

			Vector256<double> zr = cr, zi = ci;
			Vector256<double> zr2 = zr * zr, zi2 = zi * zi;
			Vector256<double> count = one;
			Vector256<double> active = Vector256<double>.AllBitsSet;
			Vector256<double> escR = Vector256<double>.Zero, escI = Vector256<double>.Zero;
			uint activeBits = 0xF;

			for (int cnt = 1; cnt < maxIter; cnt++)
			{
				Vector256<double> still = active & Vector256.LessThan(zr2 + zi2, four);
				uint stillBits = Vector256.ExtractMostSignificantBits(still);
				if (smooth && stillBits != activeBits)
				{
					Vector256<double> justDone = Vector256.AndNot(active, still);
					escR = Vector256.ConditionalSelect(justDone, zr, escR);
					escI = Vector256.ConditionalSelect(justDone, zi, escI);
				}
				active = still;
				activeBits = stillBits;
				if (stillBits == 0)
					break;

				zi = two * zr * zi + ci;
				zr = zr2 - zi2 + cr;
				zr2 = zr * zr;
				zi2 = zi * zi;
				count += one & active;
			}

			for (int lane = 0; lane < 4; lane++)
			{
				int c = (int)count.GetElement(lane);
				result[lane] = c;
				if (smooth && c < maxIter)
					fr[lane] = SmoothIter.Fraction(escR.GetElement(lane), escI.GetElement(lane), x, ys[lane]);
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static int IterateScalar(double r0, double i0, int maxIter, out byte frac)
		{
			int cnt = 1;
			double rnew = r0, inew = i0;
			double rsq = r0 * r0, isq = i0 * i0;
			while ((cnt < maxIter) && ((rsq + isq) < 4d))
			{
				inew = 2 * rnew * inew + i0;
				rnew = rsq - isq + r0;
				rsq = rnew * rnew;
				isq = inew * inew;
				cnt++;
			}
			frac = (cnt < maxIter) ? SmoothIter.Fraction(rnew, inew, r0, i0) : (byte)0;
			return cnt;
		}
	}
}
