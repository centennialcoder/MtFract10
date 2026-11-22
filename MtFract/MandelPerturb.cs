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
// The iteration counts match the scalar Plot.MandNumber definition: z(1) = c, the count is the first n
// with |z(n)|^2 >= 4, or maxIter if that never happens before n reaches maxIter.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;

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
		/// <summary>
		/// Iteration count for the pixel at c = reference + (dcr, dci).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public static int Iterate(ReferenceOrbit orbit, double dcr, double dci, int maxIter)
		{
			double[] Zr = orbit.Zr;
			double[] Zi = orbit.Zi;
			int last = orbit.Length - 1;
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
					return n;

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
			double dcr = (col - refCol) * stepX;
			for (int row = 0; row < counts.Length; row++)
			{
				double dci = -(row - refRow) * stepY;
				counts[row] = Iterate(orbit, dcr, dci, maxIter);
			}
		}
	}
}
