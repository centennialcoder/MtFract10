// BigFloat.cs - arbitrary-precision binary floating point number: value = Mantissa * 2^Exponent.
//
// Used for the coordinates of deep-zoom views (beyond what decimal's 28 digits can hold) and for
// computing the perturbation reference orbit. Addition and subtraction are exact; multiplication
// and conversions round to a requested number of bits.

using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace MtFract
{
	public readonly struct BigFloat : IEquatable<BigFloat>, IComparable<BigFloat>
	{
		public readonly BigInteger Mantissa;
		public readonly int Exponent;

		/// <summary>Bits kept when converting from decimal or parsing text (at least).</summary>
		public const int DEFAULT_PARSE_BITS = 128;

		public static readonly BigFloat Zero = new BigFloat(BigInteger.Zero, 0);

		public BigFloat(BigInteger mantissa, int exponent)
		{
			//normalize: no trailing zero bits, so equal values compare equal field by field
			if (mantissa.IsZero)
			{
				Mantissa = BigInteger.Zero;
				Exponent = 0;
				return;
			}
			int tz = TrailingZeros(mantissa);
			if (tz > 0)
			{
				mantissa >>= tz;
				exponent += tz;
			}
			Mantissa = mantissa;
			Exponent = exponent;
		}

		#region Properties

		public bool IsZero => Mantissa.IsZero;
		public int Sign => Mantissa.Sign;

		/// <summary>Number of significant bits in the mantissa.</summary>
		public int Bits => Mantissa.IsZero ? 0 : (int)BigInteger.Abs(Mantissa).GetBitLength();

		/// <summary>floor(log2(|value|)), or int.MinValue for zero.</summary>
		public int Log2Floor => Mantissa.IsZero ? int.MinValue : Exponent + Bits - 1;

		#endregion

		#region Conversions

		public static BigFloat FromDouble(double d)
		{
			if (double.IsNaN(d) || double.IsInfinity(d))
				throw new ArgumentOutOfRangeException(nameof(d), "BigFloat cannot hold NaN or infinity");
			if (d == 0.0) return Zero;

			long bits = BitConverter.DoubleToInt64Bits(d);
			bool negative = bits < 0;
			int exp = (int)((bits >> 52) & 0x7FF);
			long frac = bits & 0xFFFFFFFFFFFFFL;
			if (exp == 0)
				exp++;				//subnormal
			else
				frac |= 1L << 52;	//implicit leading 1
			BigInteger m = negative ? -frac : frac;
			return new BigFloat(m, exp - 1075);
		}

		public static BigFloat FromDecimal(decimal d)
		{
			if (d == 0m) return Zero;
			int[] parts = decimal.GetBits(d);
			int scale = (parts[3] >> 16) & 0xFF;
			bool negative = parts[3] < 0;
			BigInteger m = new BigInteger((uint)parts[0])
				| (new BigInteger((uint)parts[1]) << 32)
				| (new BigInteger((uint)parts[2]) << 64);
			if (negative) m = -m;
			return FromRational(m, BigInteger.Pow(10, scale), DEFAULT_PARSE_BITS);
		}

		/// <summary>num / den rounded to at least precisionBits significant bits.</summary>
		public static BigFloat FromRational(BigInteger num, BigInteger den, int precisionBits)
		{
			if (num.IsZero) return Zero;
			if (den.Sign < 0) { num = -num; den = -den; }
			//shift so the quotient has precisionBits bits
			long shift = precisionBits + den.GetBitLength() - BigInteger.Abs(num).GetBitLength() + 2;
			if (shift < 0) shift = 0;
			BigInteger q = BigInteger.Divide(num << (int)shift, den);
			return new BigFloat(q, -(int)shift);
		}

		public double ToDouble()
		{
			if (Mantissa.IsZero) return 0.0;
			int bits = Bits;
			BigInteger m = Mantissa;
			int e = Exponent;
			if (bits > 62)
			{
				m >>= (bits - 62);
				e += bits - 62;
			}
			//(double)long is exact up to 53 bits and correctly rounded beyond
			return Math.ScaleB((double)(long)m, e);
		}

		public decimal ToDecimal()
		{
			if (Mantissa.IsZero) return 0m;
			double d = ToDouble();
			if (Math.Abs(d) >= 7.9e28) throw new OverflowException("BigFloat too large for decimal");
			if (Math.Abs(d) < 1e-28) return 0m;
			decimal.TryParse(ToString(29), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal result);
			return result;
		}

		/// <summary>
		/// Fixed-point integer value * 2^fracBits (rounded toward minus infinity).
		/// </summary>
		public BigInteger ToFixed(int fracBits)
		{
			int shift = Exponent + fracBits;
			return shift >= 0 ? Mantissa << shift : Mantissa >> -shift;
		}

		public static BigFloat FromFixed(BigInteger value, int fracBits)
		{
			return new BigFloat(value, -fracBits);
		}

		public static implicit operator BigFloat(double d) => FromDouble(d);
		public static explicit operator double(BigFloat b) => b.ToDouble();

		#endregion

		#region Arithmetic

		public static BigFloat operator +(BigFloat a, BigFloat b)
		{
			if (a.Mantissa.IsZero) return b;
			if (b.Mantissa.IsZero) return a;
			if (a.Exponent == b.Exponent) return new BigFloat(a.Mantissa + b.Mantissa, a.Exponent);
			if (a.Exponent > b.Exponent)
				return new BigFloat((a.Mantissa << (a.Exponent - b.Exponent)) + b.Mantissa, b.Exponent);
			return new BigFloat(a.Mantissa + (b.Mantissa << (b.Exponent - a.Exponent)), a.Exponent);
		}

		public static BigFloat operator -(BigFloat a) => new BigFloat(-a.Mantissa, a.Exponent);

		public static BigFloat operator -(BigFloat a, BigFloat b) => a + (-b);

		/// <summary>Exact product (the mantissa grows: use Multiply to round).</summary>
		public static BigFloat operator *(BigFloat a, BigFloat b)
		{
			return new BigFloat(a.Mantissa * b.Mantissa, a.Exponent + b.Exponent);
		}

		public static BigFloat Multiply(BigFloat a, BigFloat b, int precisionBits)
		{
			return (a * b).RoundToBits(precisionBits);
		}

		/// <summary>Keeps at most precisionBits significant bits (truncates).</summary>
		public BigFloat RoundToBits(int precisionBits)
		{
			int excess = Bits - precisionBits;
			if (excess <= 0) return this;
			return new BigFloat(Mantissa >> excess, Exponent + excess);
		}

		/// <summary>Drops bits below 2^quantumExp (truncates). Used to keep coordinates a sensible size.</summary>
		public BigFloat RoundToQuantum(int quantumExp)
		{
			if (Exponent >= quantumExp) return this;
			return new BigFloat(Mantissa >> (quantumExp - Exponent), quantumExp);
		}

		public static BigFloat Abs(BigFloat a) => a.Sign < 0 ? -a : a;

		#endregion

		#region Comparison

		public int CompareTo(BigFloat other) => (this - other).Sign;
		public bool Equals(BigFloat other) => Exponent == other.Exponent && Mantissa.Equals(other.Mantissa);
		public override bool Equals(object obj) => obj is BigFloat b && Equals(b);
		public override int GetHashCode() => HashCode.Combine(Mantissa, Exponent);
		public static bool operator ==(BigFloat a, BigFloat b) => a.Equals(b);
		public static bool operator !=(BigFloat a, BigFloat b) => !a.Equals(b);
		public static bool operator <(BigFloat a, BigFloat b) => a.CompareTo(b) < 0;
		public static bool operator >(BigFloat a, BigFloat b) => a.CompareTo(b) > 0;

		#endregion

		#region Text

		/// <summary>
		/// Parses "-1.2345", "1.2e-150", "-0.000000000000000000000000000e000" (the old save format), etc.
		/// Uses the invariant culture ('.' decimal point); spaces are ignored. Use TryParseCulture for text
		/// that may use the current culture's decimal separator.
		/// </summary>
		public static bool TryParse(string s, out BigFloat result)
		{
			result = Zero;
			if (string.IsNullOrWhiteSpace(s)) return false;
			s = s.Trim().Replace(" ", "");

			int pos = 0;
			bool negative = false;
			if (pos < s.Length && (s[pos] == '+' || s[pos] == '-'))
			{
				negative = s[pos] == '-';
				pos++;
			}

			BigInteger digits = BigInteger.Zero;
			int decExp = 0;
			bool anyDigit = false, afterPoint = false;
			for (; pos < s.Length; pos++)
			{
				char c = s[pos];
				if (c >= '0' && c <= '9')
				{
					digits = digits * 10 + (c - '0');
					if (afterPoint) decExp--;
					anyDigit = true;
				}
				else if (c == '.' && !afterPoint)
				{
					afterPoint = true;
				}
				else break;
			}
			if (!anyDigit) return false;

			if (pos < s.Length)
			{
				if (s[pos] != 'e' && s[pos] != 'E') return false;
				if (!int.TryParse(s.Substring(pos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int e))
					return false;
				decExp += e;
			}

			if (negative) digits = -digits;
			if (digits.IsZero) { result = Zero; return true; }

			if (decExp >= 0)
			{
				result = new BigFloat(digits * BigInteger.Pow(10, decExp), 0);
			}
			else
			{
				//enough bits for every digit given, plus margin
				int digitCount = BigInteger.Abs(digits).ToString(CultureInfo.InvariantCulture).Length;
				int bits = Math.Max(DEFAULT_PARSE_BITS, (int)Math.Ceiling(digitCount * 3.3219280948873622) + 16);
				result = FromRational(digits, BigInteger.Pow(10, -decExp), bits);
			}
			return true;
		}

		/// <summary>
		/// Like TryParse, but also accepts the current culture's decimal separator (files saved by older
		/// versions of MtFract used the current culture).
		/// </summary>
		public static bool TryParseCulture(string s, out BigFloat result)
		{
			if (TryParse(s, out result)) return true;
			string sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
			if (s != null && sep != ".")
				return TryParse(s.Replace(sep, "."), out result);
			return false;
		}

		public static BigFloat Parse(string s)
		{
			if (!TryParse(s, out BigFloat b)) throw new FormatException("Not a number: " + s);
			return b;
		}

		/// <summary>Number of decimal digits that represent this value's bits.</summary>
		public int SignificantDigits => Math.Max(17, (int)Math.Ceiling(Bits * 0.30102999566398120) + 1);

		public override string ToString() => ToString(SignificantDigits);

		/// <summary>Scientific notation with the given number of significant digits, e.g. "-1.2345e-0103".</summary>
		public string ToString(int digits)
		{
			if (digits < 1) digits = 1;
			if (Mantissa.IsZero) return "0." + new string('0', Math.Max(0, digits - 1)) + "e+000";

			bool negative = Mantissa.Sign < 0;
			BigInteger m = BigInteger.Abs(Mantissa);

			//estimate the decimal exponent, then fix it up
			int decExp = (int)Math.Floor((Exponent + (double)m.GetBitLength() - 1) * 0.30102999566398120);
			BigInteger n = ScaledDigits(m, Exponent, digits - 1 - decExp);
			BigInteger upper = BigInteger.Pow(10, digits);
			BigInteger lower = BigInteger.Pow(10, digits - 1);
			while (n >= upper) { decExp++; n = ScaledDigits(m, Exponent, digits - 1 - decExp); }
			while (n < lower) { decExp--; n = ScaledDigits(m, Exponent, digits - 1 - decExp); }

			string ds = n.ToString(CultureInfo.InvariantCulture);
			if (ds.Length > digits)
			{	//rounding carried into a new digit (999.. -> 1000..)
				ds = ds.Substring(0, digits);
				decExp++;
			}
			StringBuilder sb = new StringBuilder(digits + 8);
			if (negative) sb.Append('-');
			sb.Append(ds[0]);
			if (digits > 1)
			{
				sb.Append('.');
				sb.Append(ds, 1, ds.Length - 1);
			}
			sb.Append('e');
			sb.Append(decExp < 0 ? '-' : '+');
			sb.Append(Math.Abs(decExp).ToString("000", CultureInfo.InvariantCulture));
			return sb.ToString();
		}

		/// <summary>round(m * 2^e * 10^p)</summary>
		private static BigInteger ScaledDigits(BigInteger m, int e, int p)
		{
			BigInteger num = m, den = BigInteger.One;
			if (p >= 0) num *= BigInteger.Pow(10, p); else den *= BigInteger.Pow(10, -p);
			if (e >= 0) num <<= e; else den <<= -e;
			return BigInteger.Divide(num * 2 + den, den * 2);	//round half up
		}

		#endregion

		private static int TrailingZeros(BigInteger m)
		{
			if (m.IsZero) return 0;
			if (m.Sign < 0) m = -m;
			int count = 0;
			//whole 64-bit chunks first
			while ((m & ulong.MaxValue).IsZero)
			{
				m >>= 64;
				count += 64;
			}
			ulong low = (ulong)(m & ulong.MaxValue);
			return count + BitOperations.TrailingZeroCount(low);
		}
	}
}
