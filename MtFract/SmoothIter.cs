// SmoothIter.cs - fractional ("smooth") iteration counts, so colors blend instead of stepping in bands.
//
// A pixel that escapes at count n (|z(n)|^2 >= 4) has the continuous value
//     s = n - t,   t = log2(ln|z(n+K)|) - K - log2(ln 2)
// where z is iterated K more times past the escape so |z| is large and the formula is accurate.
// s is continuous across band edges: as |z(n)| grows from 2 toward 4 the pixel "nearly escaped one
// iteration earlier", t goes from 0 toward 1, and s slides from n down toward n-1.
//
// The integer counts are not changed (benchmark checksums stay the same); t is stored next to them
// in one byte per pixel and used only for coloring.

using System;
using System.Runtime.CompilerServices;

namespace MtFract
{
	public static class SmoothIter
	{
		/// <summary>Extra iterations past the escape: |z| goes from 2 to about 2^16, enough for the formula.</summary>
		private const int EXTRA = 4;

		/// <summary>t is stored as a byte: t = b / SCALE - 1, covering -1 .. 2 (t is normally 0 .. 1).</summary>
		private const double SCALE = 85.0;

		/// <summary>Stored value meaning t = 0: the plain whole-count color.</summary>
		public const byte NONE = 85;

		private static readonly double LOG2_LN2 = Math.Log2(Math.Log(2.0));

		/// <summary>
		/// Encoded t for a pixel at c = (cr, ci) whose first z with |z|^2 >= 4 is (zr, zi).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static byte Fraction(double zr, double zi, double cr, double ci)
		{
			for (int k = 0; k < EXTRA; k++)
			{
				double r = zr * zr - zi * zi + cr;
				zi = 2.0 * zr * zi + ci;
				zr = r;
			}
			double mag2 = zr * zr + zi * zi;
			//ln|z| = ln(|z|^2) / 2
			double t = Math.Log2(0.5 * Math.Log(mag2)) - EXTRA - LOG2_LN2;
			double b = (t + 1.0) * SCALE + 0.5;
			if (!(b > 0.0)) return 0;		//also NaN
			if (b >= 255.0) return 255;
			return (byte)b;
		}

		/// <summary>Decodes a stored fraction back to t.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static double Decode(byte b) => b / SCALE - 1.0;
	}
}
