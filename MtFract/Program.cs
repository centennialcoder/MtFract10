//The MIT License(MIT)
//Copyright(c) 2016 Mark Scherer

//Permission is hereby granted, free of charge, to any person obtaining a copy of this
//software and associated documentation files (the "Software"), to deal in the Software
//without restriction, including without limitation the rights to use, copy, modify, merge, 
//publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
//to whom the Software is furnished to do so, subject to the following conditions:

//The above copyright notice and this permission notice shall be included in all copies or
//substantial portions of the Software.

//THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, 
//INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
//PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
//FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
//OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
//OTHER DEALINGS IN THE SOFTWARE. 


using System;
using System.Drawing;
using System.Windows.Forms;

namespace MtFract
{
	static class Program
	{
		/// <summary>
		/// Number of timed renders to run in benchmark mode (0 = normal interactive run).
		/// Start with:  MtFract.exe --bench [runs]
		/// </summary>
		public static int BenchRuns = 0;

		/// <summary>Only this benchmark view (MtFract.exe --bench [runs] [view]), or null for all of them.</summary>
		public static string BenchView = null;

		/// <summary>Start at the whole set instead of the last rendered picture (MtFract.exe --fresh).</summary>
		public static bool Fresh = false;

		/// <summary>A fractal file to open at startup (MtFract.exe file.mtfract, or a PNG saved by MtFract, or an old .txt).</summary>
		public static string OpenFile = null;

		/// <summary>
		/// The main entry point for the application.
		/// </summary>
		[STAThread]
		static void Main(string[] args)
		{
			for (int i = 0; i < args.Length; i++)
			{
				if (string.Equals(args[i], "--nogpu", StringComparison.OrdinalIgnoreCase))
					MandelGpu.Disabled = true;
				if (string.Equals(args[i], "--fresh", StringComparison.OrdinalIgnoreCase))
					Fresh = true;
				else if (!args[i].StartsWith("--") && System.IO.File.Exists(args[i]))
					OpenFile = System.IO.Path.GetFullPath(args[i]);
				if (string.Equals(args[i], "--bench", StringComparison.OrdinalIgnoreCase))
				{
					BenchRuns = 5;
					if (i + 1 < args.Length && int.TryParse(args[i + 1], out int runs) && runs > 0)
					{
						BenchRuns = runs;
						i++;
					}
					//optional view name: run only that view's phases (full, zoom, deep, deep121g)
					if (i + 1 < args.Length && !args[i + 1].StartsWith("--") && !System.IO.File.Exists(args[i + 1]))
						BenchView = args[++i];
				}
			}

			Application.SetHighDpiMode(HighDpiMode.SystemAware);
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			// .NET 10 changed the default WinForms font to Segoe UI 9pt; keep the .NET Framework font so the forms lay out as before
			Application.SetDefaultFont(new Font("Microsoft Sans Serif", 8.25F));
			Application.Run(new frmMain());
		}
	}
}
