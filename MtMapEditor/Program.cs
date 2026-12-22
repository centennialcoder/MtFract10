using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MtFract
{
	static class MapEditorProgram
	{
		/// <summary>
		/// Stand-alone color map editor:  MtMapEditor.exe [file.map]
		/// Shows the same form as MtFract's Options > Colors.
		/// </summary>
		[STAThread]
		static void Main(string[] args)
		{
			Application.SetHighDpiMode(HighDpiMode.SystemAware);
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			//same font as MtFract, so the form lays out the same
			Application.SetDefaultFont(new Font("Microsoft Sans Serif", 8.25F));

			string sFile = (args.Length > 0 && File.Exists(args[0]))
				? Path.GetFullPath(args[0])
				: Path.Combine(Coloring.MapsFolder, Coloring.DEFAULT_COLOR_MAP);
			Coloring coloring = new Coloring(Coloring.eCycleType.Linear, 1, 1.0, sFile);
			if (coloring.ColorMap == null || coloring.NumColors == 0)
				coloring.ColorMap = frmColorMap.NewMap();	//no map files at all

			Application.Run(new frmColorMap(coloring, true));
		}
	}
}
