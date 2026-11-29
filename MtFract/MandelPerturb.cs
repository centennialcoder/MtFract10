// MandelPerturb.cs - deep zoom by perturbation theory.
//
// One reference point C (the pixel at the middle of the picture) is iterated in arbitrary precision:
//     Z(0) = 0,  Z(n+1) = Z(n)^2 + C
// and every Z(n) is stored as a pair of doubles (|Z| <= 2, so doubles hold them fine).
//
// Every other pixel c = C + dc is then iterated as a small difference from the reference, in doubles:
//     z(n) = Z(n) + d(n)
//     d(n+1) = 2 Z(n) d(n) + d(n)^2 + dc
// dc is tiny (the distance between pixels) but has a normal double exponent down to about 1e-300,
// so plain double arithmetic works at zooms far past what double coordinates allow.
//
// Glitches (where d stops being small compared with z) are avoided by rebasing (Zhuoran, 2021):
// whenever |z| < |d|, or the reference orbit runs out, set d = z and restart the reference at Z(0) = 0.
//
// SIMD: 8 pixels at a time (AVX-512; 4 with AVX2). Each lane has its own position in the reference orbit
// (read with AVX2 gather instructions), rebases on its own, and gets the next pixel of the column as soon
// as its pixel finishes, so no lane waits for slow neighbors. The operations are the same, in the same
// order (no fused multiply-add), as the scalar Iterate, so the counts are bit-for-bit identical.
//
// The iteration counts match the scalar Plot.MandNumber definition: z(1) = c, the count is the first n
// with |z(n)|^2 >= 4, or maxIter if that never happens before n reaches maxIter.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace MtFract
{
	public sealed class ReferenceOrbit
	{
		/// <summary>Z(n) for n = 0 .. Length-1 (real parts).</summary>
		public double[] Zr { get; private set; }
		/// <summary>Z(n) for n = 0 .. Length-1 (imaginary parts).</summary>
		public double[] Zi { get; private set; }
		/// <summary>Number of stored points (Z(0) included). The last one may be outside |Z| = 2.</summary>
		public int Length { get; private set; }

		public BigFloat Cr { get; private set; }
		public BigFloat Ci { get; private set; }
		public int PrecisionBits { get; private set; }
		public int MaxIter { get; private set; }
		public TimeSpan ComputeTime { get; private set; }

		/// <summary>True if the reference point never escaped (it is in the set, as far as maxIter shows).</summary>
		public bool ReferenceInSet => Length == MaxIter + 1;

		/// <summary>Fractional bits needed so the reference is accurate for pixels this far apart.</summary>
		public static int BitsForStep(double pixelStep)
		{
			double s = Math.Abs(pixelStep);
			if (s == 0 || double.IsNaN(s)) s = 1e-300;
			int bits = (int)Math.Ceiling(-Math.Log2(s)) + 80;	//80 guard bits for the chaotic growth of errors
			bits = Math.Max(bits, 128);
			return (bits + 63) / 64 * 64;
		}

		/// <summary>True if this orbit can be reused for a render with this reference, precision and depth.</summary>
		public bool Matches(BigFloat cr, BigFloat ci, int precisionBits, int maxIter)
		{
			return Cr == cr && Ci == ci && PrecisionBits >= precisionBits && MaxIter == maxIter;
		}

		/// <summary>
		/// Iterates the reference point. Returns null if cancel() returned true before it finished.
		/// </summary>
		public static ReferenceOrbit Compute(BigFloat cr, BigFloat ci, int precisionBits, int maxIter, Func<bool> cancel)
		{
			var watch = System.Diagnostics.Stopwatch.StartNew();
			int P = precisionBits;
			BigInteger crF = cr.ToFixed(P);
			BigInteger ciF = ci.ToFixed(P);
			BigInteger zr = BigInteger.Zero, zi = BigInteger.Zero;

			//grow the arrays as needed: most reference points escape long before maxIter
			int capacity = Math.Min(maxIter + 1, 1 << 16);
			double[] Zr = new double[capacity];
			double[] Zi = new double[capacity];
			int length = 1;		//Z(0) = 0

			for (int n = 1; n <= maxIter; n++)
			{
				//Z = Z^2 + C in fixed point with P fractional bits
				BigInteger zr2 = (zr * zr) >> P;
				BigInteger zi2 = (zi * zi) >> P;
				BigInteger zri = (zr * zi) >> (P - 1);
				zr = zr2 - zi2 + crF;
				zi = zri + ciF;

				double dr = FixedToDouble(zr, P);
				double di = FixedToDouble(zi, P);
				if (length == Zr.Length)
				{
					int newSize = (int)Math.Min((long)maxIter + 1, (long)Zr.Length * 2);
					Array.Resize(ref Zr, newSize);
					Array.Resize(ref Zi, newSize);
				}
				Zr[length] = dr;
				Zi[length] = di;
				length++;

				if (dr * dr + di * di >= 4.0)
					break;		//escaped: the rest of the orbit is useless

				if ((n & 1023) == 0 && cancel != null && cancel())
					return null;
			}

			watch.Stop();
			return new ReferenceOrbit
			{
				Zr = Zr,
				Zi = Zi,
				Length = length,
				Cr = cr,
				Ci = ci,
				PrecisionBits = precisionBits,
				MaxIter = maxIter,
				ComputeTime = watch.Elapsed,
			};
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static double FixedToDouble(BigInteger v, int fracBits)
		{
			//keep the top 62 significant bits (full double precision even when Z is near 0,
			//and no overflow however big fracBits is)
			if (v.IsZero) return 0.0;
			int shift = (int)BigInteger.Abs(v).GetBitLength() - 62;
			if (shift > 0)
				v >>= shift;
			else
				shift = 0;
			return Math.ScaleB((double)(long)v, shift - fracBits);
		}
	}

	public static class MandelPerturb
	{
		/// <summary>Pixels per instruction on this machine: 8 (AVX-512), 4 (AVX2) or 1. Gathers need AVX2.</summary>
		public static readonly int HardwareLanes =
			!Avx2.IsSupported ? 1 :
			Vector512.IsHardwareAccelerated ? 8 : 4;

		/// <summary>
		/// Lanes to use: 0 = best for this machine, 1 = scalar, 4 = AVX2, 8 = AVX-512, 16 = AVX-512 with two
		/// independent groups of 8 in flight (hides the latency of the reference-orbit gathers).
		/// The benchmark sets it to compare the loops (they must all give identical counts).
		/// </summary>
		public static int ForceLanes = 0;

		/// <summary>Lanes actually used.</summary>
		public static int Lanes
		{
			get
			{
				int want = ForceLanes == 0 ? (HardwareLanes == 8 ? 16 : HardwareLanes) : ForceLanes;
				if (want >= 8 && HardwareLanes < 8) want = HardwareLanes;
				if (want == 4 && HardwareLanes < 4) want = 1;
				return want;
			}
		}

		/// <summary>Short description for logs and the benchmark file.</summary>
		public static string Description =>
			Lanes == 16 ? "AVX-512 2x8" : Lanes == 8 ? "AVX-512 x8" : Lanes == 4 ? "AVX2 x4" : "scalar";

		/// <summary>
		/// Iteration count for the pixel at c = reference + (dcr, dci).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public static int Iterate(ReferenceOrbit orbit, double dcr, double dci, int maxIter)
		{
			return Iterate(orbit, dcr, dci, maxIter, out _);
		}

		/// <summary>Same, plus the smooth-coloring fraction (SmoothIter.Fraction) of an escaped pixel.</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public static int Iterate(ReferenceOrbit orbit, double dcr, double dci, int maxIter, out byte frac)
		{
			double[] Zr = orbit.Zr;
			double[] Zi = orbit.Zi;
			int last = orbit.Length - 1;
			frac = 0;
			if (last < 1)
				return 1;

			double dzr = 0.0, dzi = 0.0;
			int m = 0;		//index into the reference orbit
			int n = 0;		//iteration count of this pixel

			while (true)
			{
				//d = 2 Z d + d^2 + dc
				double zr0 = Zr[m], zi0 = Zi[m];
				double ndr = 2.0 * (zr0 * dzr - zi0 * dzi) + (dzr * dzr - dzi * dzi) + dcr;
				double ndi = 2.0 * (zr0 * dzi + zi0 * dzr) + 2.0 * dzr * dzi + dci;
				dzr = ndr;
				dzi = ndi;
				m++;
				n++;

				//full value of this pixel's z
				double zr = Zr[m] + dzr;
				double zi = Zi[m] + dzi;
				double mag = zr * zr + zi * zi;

				if (n >= maxIter)
					return maxIter;
				if (mag >= 4.0)
				{
					frac = EscapeFraction(orbit, zr, zi, dcr, dci);
					return n;
				}

				//rebase: z is closer to 0 than to the reference, or the reference has run out
				if (mag < dzr * dzr + dzi * dzi || m == last)
				{
					dzr = zr;
					dzi = zi;
					m = 0;
				}
			}
		}

		/// <summary>
		/// One column of the picture. Pixel (col, row) is at reference + ((col - refCol) * stepX, -(row - refRow) * stepY).
		/// </summary>
		public static void ComputeColumn(ReferenceOrbit orbit, int col, int refCol, int refRow,
			double stepX, double stepY, Span<int> counts, int maxIter)
		{
			ComputeColumn(orbit, col, refCol, refRow, stepX, stepY, counts, Span<byte>.Empty, maxIter);
		}

		/// <summary>Same, and when frac is not empty also each escaped pixel's smooth-coloring fraction.</summary>
		public static void ComputeColumn(ReferenceOrbit orbit, int col, int refCol, int refRow,
			double stepX, double stepY, Span<int> counts, Span<byte> frac, int maxIter)
		{
			double dcr = (col - refCol) * stepX;
			int rows = counts.Length;
			double[] dcis = System.Buffers.ArrayPool<double>.Shared.Rent(rows);
			try
			{
				for (int row = 0; row < rows; row++)
					dcis[row] = RowDci(row, refRow, stepY);
				ComputePoints(orbit, dcr, dcis.AsSpan(0, rows), counts, frac, maxIter);
			}
			finally
			{
				System.Buffers.ArrayPool<double>.Shared.Return(dcis);
			}
		}

		/// <summary>One column with the bilinear approximation (scalar per pixel; see BlaTable).</summary>
		public static void ComputeColumn(BlaTable bla, int col, int refCol, int refRow,
			double stepX, double stepY, Span<int> counts, Span<byte> frac, int maxIter)
		{
			double dcr = (col - refCol) * stepX;
			bool smooth = !frac.IsEmpty;
			for (int row = 0; row < counts.Length; row++)
			{
				counts[row] = bla.Iterate(dcr, RowDci(row, refRow, stepY), maxIter, out byte f);
				if (smooth) frac[row] = f;
			}
		}

		/// <summary>
		/// Any set of points with the same real offset: point k is at reference + (dcr, dcis[k]).
		/// Used for whole columns and for the anti-aliasing samples. When frac is not empty it also
		/// gets each escaped point's smooth-coloring fraction.
		/// </summary>
		public static void ComputePoints(ReferenceOrbit orbit, double dcr, ReadOnlySpan<double> dcis,
			Span<int> counts, Span<byte> frac, int maxIter)
		{
			if (orbit.Length >= 2)
			{
				int lanes = Lanes;
				if (lanes == 16) { Column512x2(orbit, dcr, dcis, counts, frac, maxIter); return; }
				if (lanes == 8) { Column512(orbit, dcr, dcis, counts, frac, maxIter); return; }
				if (lanes == 4) { Column256(orbit, dcr, dcis, counts, frac, maxIter); return; }
			}
			bool smooth = !frac.IsEmpty;
			for (int k = 0; k < counts.Length; k++)
			{
				counts[k] = Iterate(orbit, dcr, dcis[k], maxIter, out byte f);
				if (smooth) frac[k] = f;
			}
		}

		/// <summary>
		/// Smooth-coloring fraction of a pixel that escaped at z. Past the escape |z| >= 2, so c in plain
		/// double (reference + dc) is plenty accurate for the few extra iterations.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static byte EscapeFraction(ReferenceOrbit orbit, double zr, double zi, double dcr, double dci)
		{
			//Z(1) = 0^2 + C, so Z(1) is the reference point C as a double
			return SmoothIter.Fraction(zr, zi, orbit.Zr[1] + dcr, orbit.Zi[1] + dci);
		}

		/// <summary>dc (imaginary) of a row: the same expression as the scalar loop, so the values match exactly.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static double RowDci(int row, int refRow, double stepY) => -(row - refRow) * stepY;

		/// <summary>One column, 8 pixels at a time with AVX-512 arithmetic (gathers done as two AVX2 gathers).</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static unsafe void Column512(ReferenceOrbit orbit, double dcr, ReadOnlySpan<double> dcis,
			Span<int> counts, Span<byte> frac, int maxIter)
		{
			const int L = 8;
			int rows = counts.Length;
			bool smooth = !frac.IsEmpty;
			Vector512<double> two = Vector512.Create(2.0);
			Vector512<double> four = Vector512.Create(4.0);
			Vector512<double> vdcr = Vector512.Create(dcr);
			Vector512<long> one = Vector512.Create(1L);
			Vector512<long> vLast = Vector512.Create((long)(orbit.Length - 1));
			Vector512<long> vMax = Vector512.Create((long)maxIter);

			//per lane: pixel's difference from the reference, the reference value Z(m), position m, count n
			Vector512<double> dzr = Vector512<double>.Zero, dzi = Vector512<double>.Zero;
			Vector512<double> zr0 = Vector512<double>.Zero, zi0 = Vector512<double>.Zero;
			Vector512<double> dci = Vector512<double>.Zero;
			Vector512<long> m = Vector512<long>.Zero, n = Vector512<long>.Zero;

			int* laneRow = stackalloc int[L];
			int nextRow = 0;
			uint active = 0;
			for (int lane = 0; lane < L; lane++)
			{
				if (nextRow < rows)
				{
					laneRow[lane] = nextRow;
					dci = dci.WithElement(lane, dcis[nextRow]);
					active |= 1u << lane;
					nextRow++;
				}
				else laneRow[lane] = -1;
			}

			fixed (double* pZr = orbit.Zr, pZi = orbit.Zi)
			{
				while (active != 0)
				{
					//d = 2 Z d + d^2 + dc  (same operations and order as Iterate)
					Vector512<double> ndr = two * (zr0 * dzr - zi0 * dzi) + (dzr * dzr - dzi * dzi) + vdcr;
					Vector512<double> ndi = two * (zr0 * dzi + zi0 * dzr) + two * dzr * dzi + dci;
					dzr = ndr;
					dzi = ndi;
					m += one;
					n += one;

					//Z(m) for each lane
					zr0 = Vector512.Create(
						Avx2.GatherVector256(pZr, m.GetLower(), 8),
						Avx2.GatherVector256(pZr, m.GetUpper(), 8));
					zi0 = Vector512.Create(
						Avx2.GatherVector256(pZi, m.GetLower(), 8),
						Avx2.GatherVector256(pZi, m.GetUpper(), 8));

					Vector512<double> zr = zr0 + dzr;
					Vector512<double> zi = zi0 + dzi;
					Vector512<double> mag = zr * zr + zi * zi;

					//finished: escaped, or out of iterations
					Vector512<double> doneMask = Vector512.GreaterThanOrEqual(mag, four)
						| Vector512.GreaterThanOrEqual(n, vMax).AsDouble();
					uint done = (uint)doneMask.ExtractMostSignificantBits() & active;

					//rebase: |z| < |d|, or the reference ran out
					Vector512<double> rebase = Vector512.LessThan(mag, dzr * dzr + dzi * dzi)
						| Vector512.Equals(m, vLast).AsDouble();
					dzr = Vector512.ConditionalSelect(rebase, zr, dzr);
					dzi = Vector512.ConditionalSelect(rebase, zi, dzi);
					zr0 = Vector512.ConditionalSelect(rebase, Vector512<double>.Zero, zr0);
					zi0 = Vector512.ConditionalSelect(rebase, Vector512<double>.Zero, zi0);
					m = Vector512.ConditionalSelect(rebase.AsInt64(), Vector512<long>.Zero, m);

					//store finished pixels, start the next ones
					while (done != 0)
					{
						int lane = System.Numerics.BitOperations.TrailingZeroCount(done);
						done &= done - 1;
						int cnt = (int)n.GetElement(lane);
						counts[laneRow[lane]] = cnt;
						if (smooth && cnt < maxIter)
							frac[laneRow[lane]] = EscapeFraction(orbit, zr.GetElement(lane), zi.GetElement(lane), dcr, dci.GetElement(lane));

						dzr = dzr.WithElement(lane, 0.0);
						dzi = dzi.WithElement(lane, 0.0);
						zr0 = zr0.WithElement(lane, 0.0);
						zi0 = zi0.WithElement(lane, 0.0);
						m = m.WithElement(lane, 0L);
						n = n.WithElement(lane, 0L);
						if (nextRow < rows)
						{
							laneRow[lane] = nextRow;
							dci = dci.WithElement(lane, dcis[nextRow]);
							nextRow++;
						}
						else
						{	//no pixels left: the lane idles (follows the reference with d = 0)
							laneRow[lane] = -1;
							dci = dci.WithElement(lane, 0.0);
							active &= ~(1u << lane);
						}
					}
				}
			}
		}

		/// <summary>
		/// One column, two independent groups of 8 pixels (A and B) per loop. Each group's next step waits for
		/// its gathers; interleaving two groups gives the CPU other work during that wait.
		/// Same arithmetic as Column512, so the same counts.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static unsafe void Column512x2(ReferenceOrbit orbit, double dcr, ReadOnlySpan<double> dcis,
			Span<int> counts, Span<byte> frac, int maxIter)
		{
			const int L = 8;
			int rows = counts.Length;
			bool smooth = !frac.IsEmpty;
			Vector512<double> two = Vector512.Create(2.0);
			Vector512<double> four = Vector512.Create(4.0);
			Vector512<double> vdcr = Vector512.Create(dcr);
			Vector512<long> one = Vector512.Create(1L);
			Vector512<long> vLast = Vector512.Create((long)(orbit.Length - 1));
			Vector512<long> vMax = Vector512.Create((long)maxIter);

			Vector512<double> aDzr = Vector512<double>.Zero, aDzi = Vector512<double>.Zero;
			Vector512<double> aZr0 = Vector512<double>.Zero, aZi0 = Vector512<double>.Zero;
			Vector512<double> aDci = Vector512<double>.Zero;
			Vector512<long> aM = Vector512<long>.Zero, aN = Vector512<long>.Zero;
			Vector512<double> bDzr = Vector512<double>.Zero, bDzi = Vector512<double>.Zero;
			Vector512<double> bZr0 = Vector512<double>.Zero, bZi0 = Vector512<double>.Zero;
			Vector512<double> bDci = Vector512<double>.Zero;
			Vector512<long> bM = Vector512<long>.Zero, bN = Vector512<long>.Zero;

			int* aRow = stackalloc int[L];
			int* bRow = stackalloc int[L];
			int nextRow = 0;
			uint aActive = 0, bActive = 0;
			for (int lane = 0; lane < L; lane++)
			{
				if (nextRow < rows)
				{
					aRow[lane] = nextRow;
					aDci = aDci.WithElement(lane, dcis[nextRow]);
					aActive |= 1u << lane;
					nextRow++;
				}
				else aRow[lane] = -1;
			}
			for (int lane = 0; lane < L; lane++)
			{
				if (nextRow < rows)
				{
					bRow[lane] = nextRow;
					bDci = bDci.WithElement(lane, dcis[nextRow]);
					bActive |= 1u << lane;
					nextRow++;
				}
				else bRow[lane] = -1;
			}

			fixed (double* pZr = orbit.Zr, pZi = orbit.Zi)
			{
				while ((aActive | bActive) != 0)
				{
					//both groups' arithmetic, then both groups' gathers
					Vector512<double> aNdr = two * (aZr0 * aDzr - aZi0 * aDzi) + (aDzr * aDzr - aDzi * aDzi) + vdcr;
					Vector512<double> aNdi = two * (aZr0 * aDzi + aZi0 * aDzr) + two * aDzr * aDzi + aDci;
					Vector512<double> bNdr = two * (bZr0 * bDzr - bZi0 * bDzi) + (bDzr * bDzr - bDzi * bDzi) + vdcr;
					Vector512<double> bNdi = two * (bZr0 * bDzi + bZi0 * bDzr) + two * bDzr * bDzi + bDci;
					aDzr = aNdr; aDzi = aNdi;
					bDzr = bNdr; bDzi = bNdi;
					aM += one; aN += one;
					bM += one; bN += one;

					aZr0 = Vector512.Create(Avx2.GatherVector256(pZr, aM.GetLower(), 8), Avx2.GatherVector256(pZr, aM.GetUpper(), 8));
					aZi0 = Vector512.Create(Avx2.GatherVector256(pZi, aM.GetLower(), 8), Avx2.GatherVector256(pZi, aM.GetUpper(), 8));
					bZr0 = Vector512.Create(Avx2.GatherVector256(pZr, bM.GetLower(), 8), Avx2.GatherVector256(pZr, bM.GetUpper(), 8));
					bZi0 = Vector512.Create(Avx2.GatherVector256(pZi, bM.GetLower(), 8), Avx2.GatherVector256(pZi, bM.GetUpper(), 8));

					Vector512<double> aZr = aZr0 + aDzr, aZi = aZi0 + aDzi;
					Vector512<double> bZr = bZr0 + bDzr, bZi = bZi0 + bDzi;
					Vector512<double> aMag = aZr * aZr + aZi * aZi;
					Vector512<double> bMag = bZr * bZr + bZi * bZi;

					uint aDone = (uint)(Vector512.GreaterThanOrEqual(aMag, four)
						| Vector512.GreaterThanOrEqual(aN, vMax).AsDouble()).ExtractMostSignificantBits() & aActive;
					uint bDone = (uint)(Vector512.GreaterThanOrEqual(bMag, four)
						| Vector512.GreaterThanOrEqual(bN, vMax).AsDouble()).ExtractMostSignificantBits() & bActive;

					Vector512<double> aRebase = Vector512.LessThan(aMag, aDzr * aDzr + aDzi * aDzi) | Vector512.Equals(aM, vLast).AsDouble();
					Vector512<double> bRebase = Vector512.LessThan(bMag, bDzr * bDzr + bDzi * bDzi) | Vector512.Equals(bM, vLast).AsDouble();
					aDzr = Vector512.ConditionalSelect(aRebase, aZr, aDzr);
					aDzi = Vector512.ConditionalSelect(aRebase, aZi, aDzi);
					aZr0 = Vector512.ConditionalSelect(aRebase, Vector512<double>.Zero, aZr0);
					aZi0 = Vector512.ConditionalSelect(aRebase, Vector512<double>.Zero, aZi0);
					aM = Vector512.ConditionalSelect(aRebase.AsInt64(), Vector512<long>.Zero, aM);
					bDzr = Vector512.ConditionalSelect(bRebase, bZr, bDzr);
					bDzi = Vector512.ConditionalSelect(bRebase, bZi, bDzi);
					bZr0 = Vector512.ConditionalSelect(bRebase, Vector512<double>.Zero, bZr0);
					bZi0 = Vector512.ConditionalSelect(bRebase, Vector512<double>.Zero, bZi0);
					bM = Vector512.ConditionalSelect(bRebase.AsInt64(), Vector512<long>.Zero, bM);

					while (aDone != 0)
					{
						int lane = System.Numerics.BitOperations.TrailingZeroCount(aDone);
						aDone &= aDone - 1;
						int cnt = (int)aN.GetElement(lane);
						counts[aRow[lane]] = cnt;
						if (smooth && cnt < maxIter)
							frac[aRow[lane]] = EscapeFraction(orbit, aZr.GetElement(lane), aZi.GetElement(lane), dcr, aDci.GetElement(lane));
						aDzr = aDzr.WithElement(lane, 0.0);
						aDzi = aDzi.WithElement(lane, 0.0);
						aZr0 = aZr0.WithElement(lane, 0.0);
						aZi0 = aZi0.WithElement(lane, 0.0);
						aM = aM.WithElement(lane, 0L);
						aN = aN.WithElement(lane, 0L);
						if (nextRow < rows)
						{
							aRow[lane] = nextRow;
							aDci = aDci.WithElement(lane, dcis[nextRow]);
							nextRow++;
						}
						else
						{
							aRow[lane] = -1;
							aDci = aDci.WithElement(lane, 0.0);
							aActive &= ~(1u << lane);
						}
					}
					while (bDone != 0)
					{
						int lane = System.Numerics.BitOperations.TrailingZeroCount(bDone);
						bDone &= bDone - 1;
						int cnt = (int)bN.GetElement(lane);
						counts[bRow[lane]] = cnt;
						if (smooth && cnt < maxIter)
							frac[bRow[lane]] = EscapeFraction(orbit, bZr.GetElement(lane), bZi.GetElement(lane), dcr, bDci.GetElement(lane));
						bDzr = bDzr.WithElement(lane, 0.0);
						bDzi = bDzi.WithElement(lane, 0.0);
						bZr0 = bZr0.WithElement(lane, 0.0);
						bZi0 = bZi0.WithElement(lane, 0.0);
						bM = bM.WithElement(lane, 0L);
						bN = bN.WithElement(lane, 0L);
						if (nextRow < rows)
						{
							bRow[lane] = nextRow;
							bDci = bDci.WithElement(lane, dcis[nextRow]);
							nextRow++;
						}
						else
						{
							bRow[lane] = -1;
							bDci = bDci.WithElement(lane, 0.0);
							bActive &= ~(1u << lane);
						}
					}
				}
			}
		}

		/// <summary>One column, 4 pixels at a time with AVX2.</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private static unsafe void Column256(ReferenceOrbit orbit, double dcr, ReadOnlySpan<double> dcis,
			Span<int> counts, Span<byte> frac, int maxIter)
		{
			const int L = 4;
			int rows = counts.Length;
			bool smooth = !frac.IsEmpty;
			Vector256<double> two = Vector256.Create(2.0);
			Vector256<double> four = Vector256.Create(4.0);
			Vector256<double> vdcr = Vector256.Create(dcr);
			Vector256<long> one = Vector256.Create(1L);
			Vector256<long> vLast = Vector256.Create((long)(orbit.Length - 1));
			Vector256<long> vMax = Vector256.Create((long)maxIter);

			Vector256<double> dzr = Vector256<double>.Zero, dzi = Vector256<double>.Zero;
			Vector256<double> zr0 = Vector256<double>.Zero, zi0 = Vector256<double>.Zero;
			Vector256<double> dci = Vector256<double>.Zero;
			Vector256<long> m = Vector256<long>.Zero, n = Vector256<long>.Zero;

			int* laneRow = stackalloc int[L];
			int nextRow = 0;
			uint active = 0;
			for (int lane = 0; lane < L; lane++)
			{
				if (nextRow < rows)
				{
					laneRow[lane] = nextRow;
					dci = dci.WithElement(lane, dcis[nextRow]);
					active |= 1u << lane;
					nextRow++;
				}
				else laneRow[lane] = -1;
			}

			fixed (double* pZr = orbit.Zr, pZi = orbit.Zi)
			{
				while (active != 0)
				{
					Vector256<double> ndr = two * (zr0 * dzr - zi0 * dzi) + (dzr * dzr - dzi * dzi) + vdcr;
					Vector256<double> ndi = two * (zr0 * dzi + zi0 * dzr) + two * dzr * dzi + dci;
					dzr = ndr;
					dzi = ndi;
					m += one;
					n += one;

					zr0 = Avx2.GatherVector256(pZr, m, 8);
					zi0 = Avx2.GatherVector256(pZi, m, 8);

					Vector256<double> zr = zr0 + dzr;
					Vector256<double> zi = zi0 + dzi;
					Vector256<double> mag = zr * zr + zi * zi;

					Vector256<double> doneMask = Vector256.GreaterThanOrEqual(mag, four)
						| Vector256.GreaterThanOrEqual(n, vMax).AsDouble();
					uint done = doneMask.ExtractMostSignificantBits() & active;

					Vector256<double> rebase = Vector256.LessThan(mag, dzr * dzr + dzi * dzi)
						| Vector256.Equals(m, vLast).AsDouble();
					dzr = Vector256.ConditionalSelect(rebase, zr, dzr);
					dzi = Vector256.ConditionalSelect(rebase, zi, dzi);
					zr0 = Vector256.ConditionalSelect(rebase, Vector256<double>.Zero, zr0);
					zi0 = Vector256.ConditionalSelect(rebase, Vector256<double>.Zero, zi0);
					m = Vector256.ConditionalSelect(rebase.AsInt64(), Vector256<long>.Zero, m);

					while (done != 0)
					{
						int lane = System.Numerics.BitOperations.TrailingZeroCount(done);
						done &= done - 1;
						int cnt = (int)n.GetElement(lane);
						counts[laneRow[lane]] = cnt;
						if (smooth && cnt < maxIter)
							frac[laneRow[lane]] = EscapeFraction(orbit, zr.GetElement(lane), zi.GetElement(lane), dcr, dci.GetElement(lane));

						dzr = dzr.WithElement(lane, 0.0);
						dzi = dzi.WithElement(lane, 0.0);
						zr0 = zr0.WithElement(lane, 0.0);
						zi0 = zi0.WithElement(lane, 0.0);
						m = m.WithElement(lane, 0L);
						n = n.WithElement(lane, 0L);
						if (nextRow < rows)
						{
							laneRow[lane] = nextRow;
							dci = dci.WithElement(lane, dcis[nextRow]);
							nextRow++;
						}
						else
						{
							laneRow[lane] = -1;
							dci = dci.WithElement(lane, 0.0);
							active &= ~(1u << lane);
						}
					}
				}
			}
		}
	}
}
