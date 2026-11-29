// Bla.cs - bilinear approximation (BLA) for perturbation rendering (Zhuoran 2021; mathr, "Deep zoom theory
// and practice (again)", 2022).
//
// One perturbation step is d' = 2 Z(m) d + d^2 + dc. While |d| is tiny compared with |Z(m)| the d^2 term
// is negligible and the step is linear: d' = A d + B dc with A = 2 Z(m), B = 1. Linear steps compose:
// doing x and then y is again linear, so one table entry can skip l iterations at once:
//     d(m + l) = A d(m) + B dc,  valid while |d(m)| < r.
//
// Single step at m:   A = 2 Z(m), B = 1, r = max(0, eps * (|Z(m)|/2 - max|dc|) / (|2 Z(m)| + 1))
//                     (mathr divides |Z| by 2 "to be extra safe"; max|dc| is the largest |dc| of the picture)
// x then y:           A = Ay Ax, B = Ay Bx + By, r = min(rx, max(0, (ry - |Bx| max|dc|) / |Ax|))
//
// The table is a binary tree over the reference iterations 1 .. last-1 (iteration 0 starts at the critical
// point 0, where r is 0): level 0 holds the single steps, level j merges pairs of level j-1, so the entry
// i of level j skips 2^j iterations starting at m = 1 + i * 2^j (the last entry of a level may be shorter).
// While iterating, the pixel takes the longest valid entry that starts at its reference position m;
// when none is valid it does one ordinary perturbation step, with the escape and rebase checks.
//
// The results are not bit-identical to plain perturbation (each skip drops terms of relative size eps),
// so a few pixels next to iteration-band edges can get a different count.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace MtFract
{
	public sealed class BlaTable
	{
		/// <summary>
		/// Relative size of the dropped d^2 term that is accepted (the "hardware precision" of the BLA papers).
		/// 2^-24 (the papers' float value) changed 26-32% of the pixels of Mark's 121G and 428G Seahorse views
		/// (65,536 iterations, many passes near 0 amplify the error); 2^-40 changed 0% and 0.001%.
		/// Static so a test program can try other values.
		/// </summary>
		public static double Epsilon = 1.0 / (1L << 40);

		/// <summary>
		/// The render uses the table only if the sample pixels skip at least this fraction of their iterations.
		/// Shallow views (pixel deltas not far below Epsilon) skip almost nothing, and the scalar BLA loop is then
		/// slower than the SIMD perturbation loops.
		/// </summary>
		public const double MinSkipFraction = 0.8;

		/// <summary>Longest reference orbit a table is built for (80 bytes per orbit point, so about 340 MB).</summary>
		public const int MaxOrbitLength = 1 << 22;

		//entry layout in each level's array: Ar, Ai, Br, Bi, r^2
		private const int STRIDE = 5;

		/// <summary>The orbit this table was built for.</summary>
		public ReferenceOrbit Orbit { get; private set; }
		/// <summary>Largest |dc| the table is valid for.</summary>
		public double MaxDc { get; private set; }
		public TimeSpan BuildTime { get; private set; }
		/// <summary>SkipFraction of the render's sample pixels (set by Plot), NaN until measured.</summary>
		public double SampleSkipFraction { get; set; } = double.NaN;
		/// <summary>Number of levels (the top one skips up to 2^(Levels-1) iterations).</summary>
		public int Levels => _levels.Length;

		private double[][] _levels;		//level j: entries for m = 1 + i * 2^j
		private int[] _counts;			//entries per level
		private int _steps;				//single steps in level 0 (= last - 1)

		/// <summary>True if this table can be used for this orbit and largest |dc|.</summary>
		public bool Matches(ReferenceOrbit orbit, double maxDc) => ReferenceEquals(Orbit, orbit) && MaxDc == maxDc;

		/// <summary>Builds the table, or returns null if the orbit is too short or too long for one.</summary>
		public static BlaTable Build(ReferenceOrbit orbit, double maxDc)
		{
			int last = orbit.Length - 1;
			int steps = last - 1;		//single steps m = 1 .. last-1
			if (steps < 2 || orbit.Length > MaxOrbitLength)
				return null;

			var watch = System.Diagnostics.Stopwatch.StartNew();
			int levels = 1;
			while ((1 << (levels - 1)) < steps) levels++;
			double[][] lv = new double[levels][];
			int[] counts = new int[levels];
			double[] Zr = orbit.Zr, Zi = orbit.Zi;
			double eps = Epsilon;
			double c = maxDc;

			//level 0: single steps
			counts[0] = steps;
			double[] l0 = new double[steps * STRIDE];
			lv[0] = l0;
			Parallel.For(0, (steps + 4095) / 4096, chunk =>
			{
				int end = Math.Min(steps, (chunk + 1) * 4096);
				for (int i = chunk * 4096; i < end; i++)
				{
					int m = i + 1;
					double zr = Zr[m], zi = Zi[m];
					double az = Math.Sqrt(zr * zr + zi * zi);
					double r = Math.Max(0.0, eps * (az * 0.5 - c) / (2.0 * az + 1.0));
					int o = i * STRIDE;
					l0[o] = 2.0 * zr;
					l0[o + 1] = 2.0 * zi;
					l0[o + 2] = 1.0;
					l0[o + 3] = 0.0;
					l0[o + 4] = r * r;
				}
			});

			//level j: pairs of level j-1
			for (int j = 1; j < levels; j++)
			{
				double[] prev = lv[j - 1];
				int prevCount = counts[j - 1];
				int count = (prevCount + 1) / 2;
				double[] cur = new double[count * STRIDE];
				lv[j] = cur;
				counts[j] = count;
				Parallel.For(0, (count + 4095) / 4096, chunk =>
				{
					int end = Math.Min(count, (chunk + 1) * 4096);
					for (int i = chunk * 4096; i < end; i++)
					{
						int x = 2 * i * STRIDE, o = i * STRIDE;
						if (2 * i + 1 >= prevCount)
						{	//odd one out: copied up unchanged
							Array.Copy(prev, x, cur, o, STRIDE);
							continue;
						}
						int y = x + STRIDE;
						double axr = prev[x], axi = prev[x + 1], bxr = prev[x + 2], bxi = prev[x + 3];
						double ayr = prev[y], ayi = prev[y + 1], byr = prev[y + 2], byi = prev[y + 3];
						double ar = ayr * axr - ayi * axi;
						double ai = ayr * axi + ayi * axr;
						double br = ayr * bxr - ayi * bxi + byr;
						double bi = ayr * bxi + ayi * bxr + byi;
						double rx = Math.Sqrt(prev[x + 4]);
						double ry = Math.Sqrt(prev[y + 4]);
						double absAx = Math.Sqrt(axr * axr + axi * axi);
						double absBx = Math.Sqrt(bxr * bxr + bxi * bxi);
						double r = Math.Min(rx, Math.Max(0.0, (ry - absBx * c) / absAx));
						if (!double.IsFinite(ar) || !double.IsFinite(ai) || !double.IsFinite(br) || !double.IsFinite(bi) ||
							!double.IsFinite(r))
						{	//overflowed: never valid
							ar = ai = br = bi = 0.0;
							r = 0.0;
						}
						cur[o] = ar;
						cur[o + 1] = ai;
						cur[o + 2] = br;
						cur[o + 3] = bi;
						cur[o + 4] = r * r;
					}
				});
			}

			watch.Stop();
			return new BlaTable
			{
				Orbit = orbit,
				MaxDc = maxDc,
				BuildTime = watch.Elapsed,
				_levels = lv,
				_counts = counts,
				_steps = steps,
			};
		}

		/// <summary>
		/// Iteration count of the pixel at reference + (dcr, dci), skipping iterations with the table where it can.
		/// The ordinary steps are the same arithmetic as MandelPerturb.Iterate.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public int Iterate(double dcr, double dci, int maxIter, out byte frac)
		{
			return Iterate(dcr, dci, maxIter, out frac, out _);
		}

		/// <summary>
		/// Fraction of the iterations the table skips for a grid of cols x rows sample pixels spread over the picture
		/// (pixel (col, row) at ((col - refCol) * stepX, -(row - refRow) * stepY), as in the render).
		/// </summary>
		public double SkipFraction(int width, int height, int refCol, int refRow, double stepX, double stepY, int maxIter,
			int cols = 16, int rows = 9)
		{
			long total = 0, skippedTotal = 0;
			object sync = new object();
			Parallel.For(0, cols * rows, p =>
			{
				int col = (int)((p % cols + 0.5) * width / cols);
				int row = (int)((p / cols + 0.5) * height / rows);
				int n = Iterate((col - refCol) * stepX, -(row - refRow) * stepY, maxIter, out _, out int skipped);
				lock (sync) { total += n; skippedTotal += skipped; }
			});
			return total == 0 ? 0.0 : (double)skippedTotal / total;
		}

		/// <summary>Same as Iterate, plus how many of the iterations were skipped with the table.</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public int Iterate(double dcr, double dci, int maxIter, out byte frac, out int skippedIters)
		{
			skippedIters = 0;
			ReferenceOrbit orbit = Orbit;
			double[] Zr = orbit.Zr;
			double[] Zi = orbit.Zi;
			int last = orbit.Length - 1;
			frac = 0;
			if (last < 1)
				return 1;

			double[][] levels = _levels;
			int[] counts = _counts;
			int topLevel = levels.Length - 1;
			int steps = _steps;

			double dzr = 0.0, dzi = 0.0;
			int m = 0;		//index into the reference orbit
			int n = 0;		//iteration count of this pixel

			while (true)
			{
				bool skipped = false;
				if (m >= 1 && m <= steps)
				{
					//longest valid entry starting at m: level j needs (m-1) to be a multiple of 2^j
					int k = m - 1;
					int j = k == 0 ? topLevel : Math.Min(topLevel, BitOperations.TrailingZeroCount(k));
					double d2 = dzr * dzr + dzi * dzi;
					for (; j >= 0; j--)
					{
						int i = k >> j;
						double[] lv = levels[j];
						int o = i * STRIDE;
						if (!(d2 < lv[o + 4]))
							continue;
						int len = Math.Min(1 << j, steps - k);
						if (n + len > maxIter)
							continue;
						double ar = lv[o], ai = lv[o + 1], br = lv[o + 2], bi = lv[o + 3];
						double ndr = ar * dzr - ai * dzi + br * dcr - bi * dci;
						double ndi = ar * dzi + ai * dzr + br * dci + bi * dcr;
						dzr = ndr;
						dzi = ndi;
						m += len;
						n += len;
						skippedIters += len;
						skipped = true;
						break;
					}
				}

				if (!skipped)
				{
					//d = 2 Z d + d^2 + dc
					double zr0 = Zr[m], zi0 = Zi[m];
					double ndr = 2.0 * (zr0 * dzr - zi0 * dzi) + (dzr * dzr - dzi * dzi) + dcr;
					double ndi = 2.0 * (zr0 * dzi + zi0 * dzr) + 2.0 * dzr * dzi + dci;
					dzr = ndr;
					dzi = ndi;
					m++;
					n++;
				}

				//full value of this pixel's z
				double zr = Zr[m] + dzr;
				double zi = Zi[m] + dzi;
				double mag = zr * zr + zi * zi;

				if (n >= maxIter)
					return maxIter;
				if (mag >= 4.0)
				{
					frac = SmoothIter.Fraction(zr, zi, Zr[1] + dcr, Zi[1] + dci);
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

		/// <summary>Points with the same real offset: point k is at reference + (dcr, dcis[k]) (see MandelPerturb.ComputePoints).</summary>
		public void ComputePoints(double dcr, ReadOnlySpan<double> dcis, Span<int> counts, Span<byte> frac, int maxIter)
		{
			bool smooth = !frac.IsEmpty;
			for (int k = 0; k < counts.Length; k++)
			{
				counts[k] = Iterate(dcr, dcis[k], maxIter, out byte f);
				if (smooth) frac[k] = f;
			}
		}
	}
}
