using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace MtFract
{
	public class Coloring
	{
		//supports coloring algorithms for Mandelbrot set

		#region enums

			public enum eCycleType
			{
				Linear = 0,
				Geometric = 1,
				Exponential = 2,
			}

		#endregion //enums

		#region Private Data

			private int _numColors;
			private int _cycleStart;
			private double _cycleFactor;
			private eCycleType _cycleType;
			private string _colorFile;
			private string _name;
			private Color[] _colorMap;
			private volatile Color[] _colorCache;				//cache for ColorLookup results
			private int _colorCacheMaxIter;			//max iteration value for current cache

		#endregion //Private Data

		#region Properties

			/// <summary>
			/// size of ColorMap array
			/// </summary>
			public int NumColors
			{	
				get { return _numColors; }
			}								//size of colorMap array

			/// <summary>
			/// where non-linear color functions start
			/// </summary>
			public int CycleStart
			{
				get { return _cycleStart; }
				set {
					if (value >= 1)
						_cycleStart = value;
					else
						_cycleStart = 1;
					InvalidateColorCache();
				}
			}							//where non-linear color functions start

			/// <summary>
			/// scaling coefficient
			/// </summary>
			public double CycleFactor
			{
				get { return _cycleFactor; }
				set {
					if (value > 0d)
						_cycleFactor = value;
					else
						_cycleFactor = 1d;
					InvalidateColorCache();
				}
			}						

			/// <summary>
			/// color Scaling method
			/// </summary>
			public eCycleType CycleType
			{
				get { return _cycleType; }
				set { 
					_cycleType = value;
					InvalidateColorCache();
				}
			}					

			/// <summary>
			/// Full path of color file
			/// </summary>
			public string ColorFile
			{
				get { return _colorFile; }
				set { _colorFile = value; }
			}

			public string Name
			{
				get
				{
					return _name;
				}
			}
			/// <summary>
			/// array of rgb color values
			/// </summary>
			public Color[] ColorMap
			{
				get { return _colorMap; }
				set 
				{ 
					_colorMap = value;
					_numColors = _colorMap.Length;
					InvalidateColorCache();
				}
			}							

		#endregion //Properties

		#region Methods

			//Constructor
			public Coloring(eCycleType type, 
									int cyclestart,
									double cyclefactor,
									string sColorFile)
			{
				_cycleStart = cyclestart;
				_cycleFactor = cyclefactor;
				_cycleType = type;
				_colorFile = sColorFile;
				LoadColorMap(sColorFile);
			}

			public const string DEFAULT_COLOR_MAP = "Mark1024.map";

			/// <summary>
			/// Folder of the color maps, shared by MtFract and the map editor. When running from a build inside the
			/// source tree this is the source's ColorMaps folder, so edited maps are seen by both programs and are not
			/// lost by a rebuild; otherwise it is the ColorMaps folder next to the exe.
			/// </summary>
			public static string MapsFolder
			{
				get
				{
					try
					{
						for (DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
						{
							string sMaps = Path.Combine(dir.FullName, "ColorMaps");
							if (File.Exists(Path.Combine(dir.FullName, "MtFract.sln")) && Directory.Exists(sMaps))
								return sMaps;
						}
					}
					catch (Exception ex) { cErrlog.Log(ex); }
					return Path.Combine(AppContext.BaseDirectory, "ColorMaps");
				}
			}

			public Coloring() : this(eCycleType.Linear, 1, 1.0, DEFAULT_COLOR_MAP)
			{
				//default constructor
			}


			//public methods

			/// <summary>
			/// load a map file as defined by fractint into m_ColorMap
			/// Each line is a color tuplet of r g b (decimal byte) seperated by spaces
			/// can have header [CycleType]
			//		next line is cycleType|CycleStart|CycleFactor
			/// </summary>
			/// <param name="sColorFile"></param>
			public void LoadColorMap(string sColorFile)
			{
				//
				Color[] tempColor;
				string[] sLines;
				int r,g,b;
				bool bNextIsHeader = false;

				try
				{
					//Check File
					if (!File.Exists(sColorFile))
					{
						sColorFile = FindAnyColorMap();
						if (sColorFile == "")
							return;
					}

					//find name
					_name = Path.GetFileName(sColorFile);

					//Load all lines of Color File
					sLines = File.ReadAllLines(sColorFile);
					_numColors = sLines.Length;
					tempColor = new Color[_numColors];

					//convert line of r,g,b into a Color
					//Map file define by fractint or with header
					int ColorNum = 0;
					for (int i = 0; i < _numColors; i++)
					{
						//check for header
						if (sLines[i] == "[CycleType]")
						{
							bNextIsHeader = true;
							continue;
						}

						if (bNextIsHeader)
						{
							ParseHeader(sLines[i]);
							bNextIsHeader = false;
							continue;
						}

						//skip blank rows
						if (sLines[i] =="")
						{
							Console.WriteLine("Skipping " + i.ToString());
							continue;	//skip blank rows
						}

						//load color
						r = 0; g = 0; b = 0;	//defaults to black
						int.TryParse(fnParseWord(ref sLines[i]), out r);
						int.TryParse(fnParseWord(ref sLines[i]), out g);
						int.TryParse(fnParseWord(ref sLines[i]), out b);
						tempColor[ColorNum] = Color.FromArgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
						ColorNum++;
					}

					//set ColorMap
					_colorMap = tempColor;
					_numColors = _colorMap.Length;

					//remove empty colors
					if (ColorNum < _numColors)
					{
						ChangeNumColors(ColorNum);
					}
					InvalidateColorCache();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			/// <summary>
			/// Writes the colors and cycling to a map file, which becomes the current ColorFile.
			/// Throws if the file can't be written.
			/// </summary>
			public void SaveColorMap(string sFile)
			{
				System.Text.StringBuilder sOut = new System.Text.StringBuilder(NumColors * 13 + 40);
				sOut.AppendLine("[CycleType]");
				sOut.AppendLine(((int)CycleType).ToString() + "," + CycleStart.ToString() + "," + CycleFactor.ToString("0.000"));
				foreach (Color c in ColorMap)
					sOut.AppendLine(c.R.ToString("000") + " " + c.G.ToString("000") + " " + c.B.ToString("000"));
				File.WriteAllText(sFile, sOut.ToString());
				_colorFile = sFile;
				_name = Path.GetFileName(sFile);
			}

			public System.Drawing.Color ColorLookup(int NumIter, int MaxIter)
			{	//returns a color based on chosen color function - OPTIMIZED WITH CACHING

				try
				{
					//always black if >= MaxIterations
					if ((NumIter >= MaxIter) || (NumIter < 1) || (NumColors == 0))
						return Color.Black;

					//Check if cache is valid and can be used
					//(read the array once: render threads call this in parallel; the cache length is its MaxIter)
					Color[] cache = _colorCache;
					if ((cache != null) && (cache.Length == MaxIter))
					{
						return cache[NumIter];
					}

					//Cache miss - compute and store result
					Color colorOut = ComputeColorForIteration(NumIter);
					
					//If this is first time seeing this MaxIter, build cache
					if ((cache == null) || (cache.Length != MaxIter))
					{
						BuildColorCache(MaxIter);
					}

					return colorOut;
				}
				catch (Exception ex) { cErrlog.Log(ex); return Color.Black; }
			}

			/// <summary>
			/// Color for a smooth iteration value s = NumIter - t (t decoded from frac): the blend of the
			/// colors of the two whole counts around s. Points in the set stay black.
			/// </summary>
			public System.Drawing.Color ColorLookupSmooth(int NumIter, byte frac, int MaxIter)
			{
				if ((NumIter >= MaxIter) || (NumIter < 1) || (NumColors == 0))
					return Color.Black;

				double s = NumIter - SmoothIter.Decode(frac);
				int lo = (int)Math.Floor(s);
				double w = s - lo;
				//stay on real colors: count 0 is black and MaxIter means "in the set"
				if (lo < 1) { lo = 1; w = 0; }
				int hi = lo + 1;
				if (hi > MaxIter - 1) { hi = MaxIter - 1; if (lo > hi) lo = hi; }

				Color a = ColorLookup(lo, MaxIter);
				Color b = ColorLookup(hi, MaxIter);
				int r = (int)(a.R + (b.R - a.R) * w + 0.5);
				int g = (int)(a.G + (b.G - a.G) * w + 0.5);
				int bl = (int)(a.B + (b.B - a.B) * w + 0.5);
				return Color.FromArgb(r, g, bl);
			}

			private Color ComputeColorForIteration(int NumIter)
			{	//Compute color for a single iteration count - extracted for reuse
				double pos;		//position in the color map before wrapping

				//linear below cycleStart
				if ((NumIter < _cycleStart) || (_cycleFactor <= 0))
				{
					//cannot process functions with cycleFactor of 0 (1/cf)
					pos = NumIter;
				}
				else
				{
					//remove iterations before cycleStart
					int adjustedIter = NumIter - _cycleStart;

					switch (CycleType)
					{
						case eCycleType.Geometric:
							pos = _cycleStart + System.Math.Pow(adjustedIter, 1d / _cycleFactor);
							break;

						case eCycleType.Exponential:
						{
							//Log base (cyclefactor) of the iterations past cycleStart: ln(x)/ln(factor).
							//x is at least 1 (log(0) is -infinity, which made a negative color index at cycleStart),
							//and a factor of 1 or less (log base <= 1 is undefined) uses base e.
							double logBase = (_cycleFactor > 1.000001) ? System.Math.Log(_cycleFactor) : 1d;
							pos = _cycleStart + System.Math.Log(System.Math.Max(adjustedIter, 1)) / logBase;
							break;
						}

						default:	//Linear
							pos = _cycleStart + adjustedIter / _cycleFactor;
							break;
					}
				}

				//wrap into the map (never negative, never past the end, 0 for NaN or infinity)
				long colorIdx = (double.IsNaN(pos) || double.IsInfinity(pos)) ? 0 : (long)System.Math.Floor(pos);
				Color[] map = _colorMap;	//read once: the color form may replace the map while render threads run
				int n = map.Length;
				colorIdx %= n;
				if (colorIdx < 0) colorIdx += n;
				return map[colorIdx];
			}

			private void BuildColorCache(int MaxIter)
			{	//Build cache of all possible color lookups for current MaxIter and color parameters
				try
				{
					//fill a new array first, then publish it in one step so other threads never see it half-built
					Color[] cache = new Color[MaxIter];
					for (int i = 1; i < MaxIter; i++)
					{
						cache[i] = ComputeColorForIteration(i);
					}
					cache[0] = Color.Black;
					_colorCacheMaxIter = MaxIter;
					_colorCache = cache;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void InvalidateColorCache()
			{	//Clear cache when color parameters change
				_colorCache = null;
				_colorCacheMaxIter = -1;
			}

			public void ChangeNumColors(int newNumColors)
			{
				Color[] newArray;
				int NumToCopy;

				//changes NumColors, length of ColorMap
				try
				{
					newArray = new Color[newNumColors];

					//How many elements can we copy
					NumToCopy = newNumColors;
					if (NumToCopy > _colorMap.Length)
						NumToCopy = _colorMap.Length;

					//Copy elements from colorMap to new array
					Array.Copy(_colorMap, newArray, NumToCopy);

					//set colorMap to new array
					_colorMap = newArray;

					//initialize any extra colors to black
					if (newNumColors > _numColors)
					{
						for (int i = _numColors; i < newNumColors; i++)
						{
							_colorMap[i] = Color.Black;
						}
					}

					//set NumColors
					_numColors = newNumColors;
					InvalidateColorCache();

				}
				catch (InvalidCastException ex) { cErrlog.Log(ex); }
			}

		#endregion //public Methods

		#region Private Methods
			
			private string FindAnyColorMap()
			{	//tries to find a color map in ColorMaps subdirectory
				string sOut = "";
				string sPath;
				string[] sPatterns;
				string[] sFiles;
				System.Windows.Forms.OpenFileDialog OpenDialog1 = new System.Windows.Forms.OpenFileDialog();

				try
				{
					//get path (next to the exe, not the current directory)
					sPath = MapsFolder;

					//use the default map if it's there
					string sDefault = Path.Combine(sPath, DEFAULT_COLOR_MAP);
					if (File.Exists(sDefault))
						return sDefault;

					//otherwise find first file
					sPatterns = new string[1];
					sPatterns[0]= "*.map";
					sFiles = Directory.GetFiles(sPath,"*.map");
					if (sFiles.Length > 0)
						sOut = sFiles[0];
				}
				catch(Exception ex){cErrlog.Log(ex);}
				return sOut;
			}

			private string fnParseWord(ref string sLine)
			{
				//Destructively parses a word (whitespace or comma seperated) from sLine
				//Returns the trimmed word
				string sOut = "";
				char sChar = (char)0;
				bool bWhiteLast = true;

				try
				{
					sLine = sLine.Trim();
					if (sLine.Length < 1)
						return sOut;
					else
				
					do
					{
						sChar = sLine[0];

						//Check if we are at a seperator (or whitespace only if last wasn't whitespace)
						if ((sChar == ',') || (sChar == '\n') || (sChar == '\r') ||
							((!bWhiteLast) && (sChar == ' ')) ||
							((!bWhiteLast) && (sChar == '\t')))
							break;	//leave loop
						else
							sOut += sChar;

						//Check if this is whitespace
						if ((sChar == ' ') || (sChar == '\t'))
							bWhiteLast = true;
						else
							bWhiteLast = false;

						if (sLine.Length < 2)
							break;		//this is last char

						//remove first char
						sLine = sLine.Substring(1);

					} while (true);
					
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return sOut;
			}

			public static string fnGetDelimitedWord(string sInput, int WordNum, string Delimiter)
			{
				string sOut = "";
				int LastPos, CurPos;
				int Cnt;

				try
				{
					//Default Delimiter
					if (Delimiter == "")
						Delimiter = "|";

					if (WordNum >= 1)
					{
						CurPos = -1;
						LastPos = -1;

						for (Cnt = 1; Cnt <= WordNum; Cnt++)
						{
							LastPos = CurPos;
							CurPos = sInput.IndexOf(Delimiter, LastPos + 1);
							if (CurPos == -1)
								break;	//no more delimiters
						}

						if (CurPos == -1)
						{
							if (Cnt < WordNum)
								return sOut;  //Not enough words
							else
							{	//Go from LastPos to end of string
								sOut = sInput.Substring(LastPos + 1);
							}
						}
						else
						{
							//Go from LastPos to CurPos
							sOut = sInput.Substring(LastPos + 1, CurPos - LastPos - 1);
						}

					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				return sOut;
			}

			private void ParseHeader(string sLine)
			{
				//parses this header line into CycleType, CycleStart, CycleFactor
				string sType, sStart, sFactor;
				int type, start;
				float factor;

				try
				{
					sType = fnGetDelimitedWord(sLine, 1, ",");
					sStart = fnGetDelimitedWord(sLine, 2, ",");
					sFactor = fnGetDelimitedWord(sLine, 3, ",");

					int.TryParse(sType, out type);
					if ((type >= 0) && (type <= 2))
					{
						_cycleType = (eCycleType)type;
					}

					int.TryParse(sStart, out start);
					if (start > 0)
					{
						_cycleStart = start;
					}

					float.TryParse(sFactor, out factor);
					if (factor >= 1.0)
					{
						_cycleFactor = factor;
					}
				}
				catch(Exception ex){cErrlog.Log(ex);}
			}

		#endregion //Private Methods
	}
}
