//The MIT License(MIT)
//Copyright(c) 2016 Mark Scherer
//(see license.txt)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MtFract
{
	/// <summary>
	/// Everything needed to reproduce a picture (and optionally a zoom series), saved as JSON (.mtfract).
	/// The same layout is used for File > Save Fractal, the automatic "last render" in settings.json,
	/// the zoom-only file from the Save Zoom Series form, and the copy stored inside saved PNGs.
	/// Every section is optional when reading: missing sections leave the current settings alone.
	/// Coordinates are strings so deep-zoom views keep all their digits.
	/// </summary>
	public class FractalFile
	{
		public const string FORMAT_NAME = "MtFract";
		public const int CURRENT_VERSION = 1;
		public const string EXTENSION = ".mtfract";

		public string Format { get; set; } = FORMAT_NAME;
		public int Version { get; set; } = CURRENT_VERSION;
		public PictureInfo Picture { get; set; }
		public ViewInfo View { get; set; }
		public RenderInfo Render { get; set; }
		public ColorInfo Colors { get; set; }
		public ZoomSeriesInfo ZoomSeries { get; set; }

		public class PictureInfo
		{
			public int Width { get; set; }
			public int Height { get; set; }
		}

		public class ViewInfo
		{
			/// <summary>Center of the picture, real part.</summary>
			public string CenterRe { get; set; }
			/// <summary>Center of the picture, imaginary part.</summary>
			public string CenterIm { get; set; }
			/// <summary>Height of the picture on the complex plane (the width follows from the picture's aspect ratio).</summary>
			public double Height { get; set; }
			/// <summary>For people reading the file (2.6 / height); ignored when loading.</summary>
			public string Magnification { get; set; }
		}

		public class AntiAliasInfo
		{
			public bool Enabled { get; set; }
			/// <summary>N for N x N samples on edge pixels (2-8).</summary>
			public int Samples { get; set; } = 4;
		}

		public class RenderInfo
		{
			public int MaxIterations { get; set; }
			/// <summary>"Double" or "Perturbation".</summary>
			public string Precision { get; set; }
			public bool Gpu { get; set; }
			public bool Smooth { get; set; }
			public AntiAliasInfo AntiAlias { get; set; }
			/// <summary>Bilinear approximation for perturbation (null in older files: on).</summary>
			public bool? Bla { get; set; }
		}

		public class ColorInfo
		{
			/// <summary>Color map file: just the name for maps in the ColorMaps folder, otherwise the full path.</summary>
			public string Map { get; set; }
			/// <summary>"Linear", "Geometric" or "Exponential".</summary>
			public string Cycling { get; set; }
			public double Factor { get; set; }
			public int Start { get; set; }
			/// <summary>The map's colors as "#rrggbb #rrggbb ..." (one line), so the file still works if the map is moved or edited.</summary>
			public string Palette { get; set; }

			public static string PaletteText(IEnumerable<Color> colors)
			{
				var sb = new StringBuilder();
				foreach (Color c in colors)
				{
					if (sb.Length > 0) sb.Append(' ');
					sb.Append(ColorToHex(c));
				}
				return sb.ToString();
			}

			/// <summary>The palette's colors, or null if it is missing or has a bad entry.</summary>
			public Color[] PaletteColors()
			{
				if (string.IsNullOrWhiteSpace(Palette)) return null;
				string[] parts = Palette.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
				var pal = new Color[parts.Length];
				for (int i = 0; i < parts.Length; i++)
					if (!TryParseHex(parts[i], out pal[i])) return null;
				return pal.Length > 0 ? pal : null;
			}
		}

		public class ZoomSeriesInfo
		{
			/// <summary>"ZoomIn", "ZoomOut" or "Pan" (a running series is saved as stopped).</summary>
			public string Type { get; set; }
			/// <summary>Zoom per frame, e.g. 1.01.</summary>
			public double Factor { get; set; }
			public string CenterRe { get; set; }
			public string CenterIm { get; set; }
			public int PanPixels { get; set; }
			public string Folder { get; set; }
			public string Prefix { get; set; }
			public int NextNumber { get; set; }
			/// <summary>"png" or "bmp".</summary>
			public string ImageFormat { get; set; }
			public AntiAliasInfo AntiAlias { get; set; }
		}

		#region JSON

			private static readonly JsonSerializerOptions _json = new JsonSerializerOptions
			{
				WriteIndented = true,
				PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
				DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
				PropertyNameCaseInsensitive = true,
				ReadCommentHandling = JsonCommentHandling.Skip,
				AllowTrailingCommas = true,
				NumberHandling = JsonNumberHandling.AllowReadingFromString,
			};

			public static JsonSerializerOptions JsonOptions => _json;

			public string ToJson() => JsonSerializer.Serialize(this, _json);

			/// <summary>Parses JSON; throws a FormatException with a readable message if it is not an MtFract file.</summary>
			public static FractalFile FromJson(string json)
			{
				FractalFile f;
				try
				{
					//the "format" property must be there (the class's default would otherwise accept any JSON)
					using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
					{
						string format = null;
						if (doc.RootElement.ValueKind == JsonValueKind.Object)
							foreach (JsonProperty p in doc.RootElement.EnumerateObject())
								if (string.Equals(p.Name, "format", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
									format = p.Value.GetString();
						if (!string.Equals(format, FORMAT_NAME, StringComparison.OrdinalIgnoreCase))
							throw new FormatException("Not an MtFract file (no \"format\": \"MtFract\").");
					}
					f = JsonSerializer.Deserialize<FractalFile>(json, _json);
				}
				catch (JsonException ex) { throw new FormatException("Not a valid MtFract file: " + ex.Message, ex); }
				if (f == null) throw new FormatException("Not an MtFract file.");
				return f;
			}

			public void Save(string path) => File.WriteAllText(path, ToJson(), new UTF8Encoding(false));

			/// <summary>
			/// Reads a .mtfract (JSON) file, or the MtFract data stored in a PNG saved by MtFract.
			/// Returns null for anything else (e.g. the old .txt format, which frmMain reads itself).
			/// </summary>
			public static FractalFile TryLoad(string path)
			{
				byte[] bytes = File.ReadAllBytes(path);
				if (PngText.IsPng(bytes))
				{
					string json = PngText.Read(bytes, PngText.KEYWORD);
					if (json == null) throw new FormatException("This PNG has no MtFract data (it was not saved by this version of MtFract).");
					return FromJson(json);
				}
				string text = Encoding.UTF8.GetString(bytes).TrimStart('﻿', ' ', '\t', '\r', '\n');
				if (text.StartsWith("{")) return FromJson(text);
				return null;
			}

		#endregion

		#region Helpers

			public static string ColorToHex(Color c) => string.Format("#{0:x2}{1:x2}{2:x2}", c.R, c.G, c.B);

			public static bool TryParseHex(string s, out Color c)
			{
				c = Color.Black;
				if (string.IsNullOrEmpty(s)) return false;
				s = s.Trim().TrimStart('#');
				if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
				c = Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
				return true;
			}

			/// <summary>
			/// A coordinate as plain decimal text with this many significant digits, e.g. "-0.74364388703715870475"
			/// (trailing zeros removed). Very large or small numbers stay in scientific notation, e.g. "1.5e-25".
			/// </summary>
			public static string ToPlain(BigFloat value, int digits)
			{
				string s = value.ToString(digits);		//e.g. "-7.4364388703715870475e-0001"
				int e = s.IndexOfAny(new[] { 'e', 'E' });
				if (e < 0) return s;
				int exp = int.Parse(s.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
				string mant = s.Substring(0, e);
				bool neg = mant.StartsWith("-");
				string allDigits = mant.TrimStart('-', '+').Replace(".", "").TrimEnd('0');
				if (allDigits.Length == 0) return "0";
				string sign = neg ? "-" : "";
				if (exp < -20 || exp > 40)
				{
					string m = allDigits.Length > 1 ? allDigits[0] + "." + allDigits.Substring(1) : allDigits;
					return sign + m + "e" + exp.ToString(CultureInfo.InvariantCulture);
				}
				if (exp < 0)
					return sign + "0." + new string('0', -exp - 1) + allDigits;
				if (allDigits.Length <= exp + 1)
					return sign + allDigits + new string('0', exp + 1 - allDigits.Length);
				return sign + allDigits.Substring(0, exp + 1) + "." + allDigits.Substring(exp + 1);
			}

			/// <summary>Center coordinates with enough digits for a view of this height (plus a few to spare).</summary>
			public static int DigitsForView(double height) => MultiRect.DigitsFor(height) + 3;

		#endregion
	}

	/// <summary>
	/// App preferences and the last rendered picture, in %APPDATA%\MtFract\settings.json.
	/// Written after every finished render and on exit; read on startup.
	/// </summary>
	public class AppSettings
	{
		public int Version { get; set; } = 1;
		/// <summary>Window position (top left, screen pixels); null = center on the screen.</summary>
		public int? WindowX { get; set; }
		public int? WindowY { get; set; }
		/// <summary>Folder last used for Open/Save Fractal and Export.</summary>
		public string FractalFolder { get; set; }
		/// <summary>Options > Use GPU as last set by the user; null (never set) = on when there is a GPU.</summary>
		public bool? UseGpu { get; set; }
		/// <summary>Window Size menu: fixed picture size; null = same as the window.</summary>
		public int? PictureWidth { get; set; }
		public int? PictureHeight { get; set; }
		/// <summary>The last finished render, restored on startup (unless started with --fresh).</summary>
		public FractalFile LastFractal { get; set; }

		public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MtFract");
		public static string FilePath => Path.Combine(Folder, "settings.json");

		public static AppSettings Load()
		{
			try
			{
				if (File.Exists(FilePath))
					return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), FractalFile.JsonOptions) ?? new AppSettings();
			}
			catch (Exception ex)
			{
				//a damaged file is ignored (and replaced on the next save)
				Log.Info("settings.json could not be read, ignored: " + ex.Message);
			}
			return new AppSettings();
		}

		public void Save()
		{
			try
			{
				Directory.CreateDirectory(Folder);
				//write to a temp file first, so a crash mid-write can't leave a half-written settings file
				string tmp = FilePath + ".tmp";
				File.WriteAllText(tmp, JsonSerializer.Serialize(this, FractalFile.JsonOptions), new UTF8Encoding(false));
				File.Move(tmp, FilePath, true);
			}
			catch (Exception ex) { Log.Info("settings.json could not be saved: " + ex.Message); }
		}
	}

	/// <summary>
	/// Stores and reads text in a PNG's iTXt chunk (compressed), so a saved picture carries its own MtFract data.
	/// GDI+ can't write custom PNG chunks, so the chunk is inserted into the encoded file.
	/// </summary>
	public static class PngText
	{
		public const string KEYWORD = "MtFract";
		private static readonly byte[] SIGNATURE = { 137, 80, 78, 71, 13, 10, 26, 10 };

		public static bool IsPng(byte[] data)
		{
			if (data == null || data.Length < 8) return false;
			for (int i = 0; i < 8; i++) if (data[i] != SIGNATURE[i]) return false;
			return true;
		}

		/// <summary>Saves the bitmap as PNG with the text in an iTXt chunk just before IEND.</summary>
		public static void SaveWithText(Bitmap bmp, string path, string keyword, string text)
		{
			byte[] png;
			using (var ms = new MemoryStream())
			{
				bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
				png = ms.ToArray();
			}
			File.WriteAllBytes(path, InsertText(png, keyword, text));
		}

		public static byte[] InsertText(byte[] png, string keyword, string text)
		{
			int iend = FindChunk(png, "IEND");
			if (iend < 0) return png;

			//iTXt: keyword 0 compressionFlag(1) method(0) language 0 translatedKeyword 0 zlib(text)
			var body = new MemoryStream();
			byte[] kw = Encoding.Latin1.GetBytes(keyword);
			body.Write(kw, 0, kw.Length);
			body.WriteByte(0);
			body.WriteByte(1);
			body.WriteByte(0);
			body.WriteByte(0);
			body.WriteByte(0);
			using (var z = new ZLibStream(body, CompressionLevel.Optimal, true))
			{
				byte[] utf8 = Encoding.UTF8.GetBytes(text);
				z.Write(utf8, 0, utf8.Length);
			}
			byte[] data = body.ToArray();

			var outMs = new MemoryStream(png.Length + data.Length + 12);
			outMs.Write(png, 0, iend);
			WriteChunk(outMs, "iTXt", data);
			outMs.Write(png, iend, png.Length - iend);
			return outMs.ToArray();
		}

		/// <summary>Text of the first tEXt/iTXt chunk with this keyword, or null.</summary>
		public static string Read(byte[] png, string keyword)
		{
			if (!IsPng(png)) return null;
			int pos = 8;
			while (pos + 12 <= png.Length)
			{
				int len = ReadInt(png, pos);
				if (len < 0 || pos + 12 + len > png.Length) break;
				string type = Encoding.ASCII.GetString(png, pos + 4, 4);
				int dataStart = pos + 8;
				if (type == "iTXt" || type == "tEXt")
				{
					int zero = Array.IndexOf(png, (byte)0, dataStart, len);
					if (zero > 0 && Encoding.Latin1.GetString(png, dataStart, zero - dataStart) == keyword)
					{
						if (type == "tEXt")
							return Encoding.Latin1.GetString(png, zero + 1, dataStart + len - zero - 1);
						int p = zero + 1;
						bool compressed = png[p] == 1;
						p += 2;
						p = Array.IndexOf(png, (byte)0, p, dataStart + len - p) + 1;		//language tag
						p = Array.IndexOf(png, (byte)0, p, dataStart + len - p) + 1;		//translated keyword
						if (p <= 0) return null;
						if (!compressed) return Encoding.UTF8.GetString(png, p, dataStart + len - p);
						using (var z = new ZLibStream(new MemoryStream(png, p, dataStart + len - p), CompressionMode.Decompress))
						using (var sr = new StreamReader(z, Encoding.UTF8))
							return sr.ReadToEnd();
					}
				}
				if (type == "IEND") break;
				pos += 12 + len;
			}
			return null;
		}

		private static int FindChunk(byte[] png, string wanted)
		{
			int pos = 8;
			while (pos + 12 <= png.Length)
			{
				int len = ReadInt(png, pos);
				if (len < 0) return -1;
				if (Encoding.ASCII.GetString(png, pos + 4, 4) == wanted) return pos;
				pos += 12 + len;
			}
			return -1;
		}

		private static int ReadInt(byte[] b, int pos) => (b[pos] << 24) | (b[pos + 1] << 16) | (b[pos + 2] << 8) | b[pos + 3];

		private static void WriteChunk(Stream s, string type, byte[] data)
		{
			byte[] typeBytes = Encoding.ASCII.GetBytes(type);
			WriteInt(s, data.Length);
			s.Write(typeBytes, 0, 4);
			s.Write(data, 0, data.Length);
			uint crc = Crc32(typeBytes, 0xFFFFFFFFu);
			crc = Crc32(data, crc) ^ 0xFFFFFFFFu;
			WriteInt(s, (int)crc);
		}

		private static void WriteInt(Stream s, int v)
		{
			s.WriteByte((byte)(v >> 24));
			s.WriteByte((byte)(v >> 16));
			s.WriteByte((byte)(v >> 8));
			s.WriteByte((byte)v);
		}

		private static uint[] _crcTable;

		private static uint Crc32(byte[] data, uint crc)
		{
			if (_crcTable == null)
			{
				var t = new uint[256];
				for (uint n = 0; n < 256; n++)
				{
					uint c = n;
					for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
					t[n] = c;
				}
				_crcTable = t;
			}
			foreach (byte b in data) crc = _crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
			return crc;
		}
	}

	/// <summary>
	/// Writes the current view in other programs' parameter formats (File > Export).
	/// Only the location, iteration limit and colors carry over: other programs color differently.
	/// </summary>
	public static class FractalExport
	{
		/// <summary>
		/// Kalle's Fraktaler .kfr. Zoom is 2 / (half the picture height), so the full set (height 4) is zoom 1;
		/// in MtFract terms zoom = 4 / height.
		/// </summary>
		public static string ToKfr(string centerRe, string centerIm, double height, int maxIter, IList<Color> palette, bool smooth)
		{
			var ci = CultureInfo.InvariantCulture;
			var sb = new StringBuilder();
			sb.Append("Re: ").Append(centerRe).Append("\r\n");
			sb.Append("Im: ").Append(centerIm).Append("\r\n");
			sb.Append("Zoom: ").Append((4.0 / height).ToString("E10", ci)).Append("\r\n");
			sb.Append("Iterations: ").Append(maxIter.ToString(ci)).Append("\r\n");
			sb.Append("IterDiv: 1.000000\r\n");
			sb.Append("SmoothMethod: 0\r\n");
			sb.Append("ColorMethod: 0\r\n");
			sb.Append("Differences: 0\r\n");
			sb.Append("ColorOffset: 0\r\n");
			sb.Append("Rotate: 0.000000\r\n");
			sb.Append("Ratio: 360.000000\r\n");
			sb.Append("Colors: ");
			//up to 1024 key colors, as r,g,b,
			int n = Math.Min(palette.Count, 1024);
			for (int i = 0; i < n; i++)
				sb.Append(palette[i].R).Append(',').Append(palette[i].G).Append(',').Append(palette[i].B).Append(',');
			sb.Append("\r\n");
			sb.Append("InteriorColor: 0,0,0,\r\n");
			sb.Append("Smooth: ").Append(smooth ? 1 : 0).Append("\r\n");
			sb.Append("MultiColor: 0\r\n");
			sb.Append("BlendMC: 0\r\n");
			sb.Append("MultiColors: \r\n");
			sb.Append("Power: 2\r\n");
			sb.Append("FractalType: 0\r\n");
			return sb.ToString();
		}

		/// <summary>
		/// Fractint .par entry. Uses corners= (unambiguous for any aspect ratio) and the 256 colors
		/// in Fractint's 6-bits-per-channel encoding.
		/// </summary>
		public static string ToPar(string entryName, string left, string right, string bottom, string top,
			int maxIter, IList<Color> palette, string sourceComment)
		{
			var ci = CultureInfo.InvariantCulture;
			var sb = new StringBuilder();
			sb.Append(entryName).Append(" {  ; ").Append(sourceComment).Append("\r\n");
			sb.Append("  reset=2004 type=mandel\r\n");
			sb.Append("  corners=").Append(left).Append('/').Append(right).Append('/')
				.Append(bottom).Append('/').Append(top).Append("\r\n");
			sb.Append("  params=0/0 float=y maxiter=").Append(maxIter.ToString(ci)).Append(" inside=0\r\n");
			if (palette != null && palette.Count > 0)
			{
				string colors = FractintColors(palette);
				//Fractint lines are kept short; continue with a trailing backslash
				sb.Append("  colors=");
				int col = 9;
				for (int i = 0; i < colors.Length; i++)
				{
					if (col >= 72 && i % 3 == 0)
					{
						sb.Append("\\\r\n  ");
						col = 2;
					}
					sb.Append(colors[i]);
					col++;
				}
				sb.Append("\r\n");
			}
			sb.Append("  }\r\n");
			return sb.ToString();
		}

		/// <summary>Fractint's colors= encoding: 256 colors, each as 3 characters (6-bit R, G, B).</summary>
		private static string FractintColors(IList<Color> palette)
		{
			const string DIGITS = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_`abcdefghijklmnopqrstuvwxyz";
			var sb = new StringBuilder(768);
			for (int i = 0; i < 256; i++)
			{
				Color c = palette[(int)((long)i * palette.Count / 256)];		//stretch or shrink to 256 colors
				sb.Append(DIGITS[c.R >> 2]).Append(DIGITS[c.G >> 2]).Append(DIGITS[c.B >> 2]);
			}
			return sb.ToString();
		}

		/// <summary>A Fractint entry name: letters, digits and _ only, at most 30 characters.</summary>
		public static string ParEntryName(string fileName)
		{
			var sb = new StringBuilder();
			foreach (char c in Path.GetFileNameWithoutExtension(fileName))
				if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
			string s = sb.Length > 0 ? sb.ToString() : "MtFract";
			return s.Length > 30 ? s.Substring(0, 30) : s;
		}
	}
}
