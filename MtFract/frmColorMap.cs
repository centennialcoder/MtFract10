using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
//the form has a grid column named Color
using DColor = System.Drawing.Color;

namespace MtFract
{
	/// <summary>
	/// Color map editor. MtFract shows it from Options > Colors (edits go straight into its Coloring; Refresh recolors
	/// the picture), and MtMapEditor.exe runs it as its main window.
	/// </summary>
	public partial class frmColorMap : Form
	{
		#region Private

			private const int MAX_COLORS = 65536;
			private const int MAX_UNDO = 100;

			private Coloring _coloring;
			private bool bLoading = false;
			private readonly bool _standalone;				//main window of MtMapEditor, not a tool window of MtFract
			private bool _dirty;							//colors or cycling changed since the last load or save
			private readonly List<DColor[]> _undo = new List<DColor[]>();
			private int _stripAnchor;						//row where a drag on the strip started

		#endregion //Private

		#region Constructors

			public frmColorMap()
			{
				InitializeComponent();
			}

			public frmColorMap(Coloring aColoring) : this(aColoring, false)
			{
			}

			public frmColorMap(Coloring aColoring, bool standalone)
			{
				InitializeComponent();
				_coloring = aColoring;
				_standalone = standalone;
				if (_standalone)
				{
					cmdHide.Text = "Close";
					StartPosition = FormStartPosition.CenterScreen;
				}
				SetColoring();
				cmdUndo.Enabled = false;
			}

		#endregion //Constructors

		#region Grid and strip

			private void grdColor_CellValueChanged(object sender, DataGridViewCellEventArgs e)
			{
				if (bLoading)
					return;

				try
				{
					int row = e.RowIndex;
					if ((row < 0) || (row >= _coloring.NumColors) || (e.ColumnIndex < 1) || (e.ColumnIndex > 3))
						return;

					//anything that isn't a number puts the old color back
					DColor[] map = CopyMap();
					if (int.TryParse(Convert.ToString(grdColor[1, row].Value), out int r) &&
						int.TryParse(Convert.ToString(grdColor[2, row].Value), out int g) &&
						int.TryParse(Convert.ToString(grdColor[3, row].Value), out int b))
					{
						map[row] = DColor.FromArgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
						PushUndo();
						_coloring.ColorMap = map;
						SetDirty(true);
					}
					bLoading = true;
					ShowRow(row);
					picStrip.Invalidate();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				finally { bLoading = false; }
			}

			private void grdColor_DoubleClick(object sender, DataGridViewCellEventArgs e)
			{
				//Open ColorDialog to edit this row (red, green and blue cells are for typing)
				if ((e.RowIndex >= 0) && ((e.ColumnIndex == 0) || (e.ColumnIndex == 4)))
					PickColor(e.RowIndex, e.RowIndex);
			}

			private void grdColor_SelectionChanged(object sender, EventArgs e)
			{
				if (!bLoading)
					ShowSelection();
			}

			private void picStrip_Paint(object sender, PaintEventArgs e)
			{
				//the whole map, with the selected rows marked underneath
				if ((_coloring == null) || (_coloring.NumColors == 0))
					return;
				DColor[] map = _coloring.ColorMap;
				int w = picStrip.ClientSize.Width;
				int h = picStrip.ClientSize.Height - 6;
				using (SolidBrush brush = new SolidBrush(DColor.Black))
				{
					for (int x = 0; x < w; x++)
					{
						brush.Color = map[(int)((long)x * map.Length / w)];
						e.Graphics.FillRectangle(brush, x, 0, 1, h);
					}
				}
				if (GetSelectedRows(out int first, out int last))
				{
					int x1 = (int)((long)first * w / map.Length);
					int x2 = (int)((long)(last + 1) * w / map.Length);
					e.Graphics.FillRectangle(SystemBrushes.Highlight, x1, h + 1, Math.Max(x2 - x1, 3), 5);
				}
			}

			private void picStrip_Resize(object sender, EventArgs e)
			{
				picStrip.Invalidate();
			}

			private int StripRow(int x)
			{
				return Math.Clamp((int)((long)x * _coloring.NumColors / Math.Max(picStrip.ClientSize.Width, 1)), 0, _coloring.NumColors - 1);
			}

			private void picStrip_MouseDown(object sender, MouseEventArgs e)
			{
				if ((e.Button != MouseButtons.Left) || (_coloring.NumColors == 0))
					return;
				//Shift+click extends the selection
				if (((ModifierKeys & Keys.Shift) == 0) || !GetSelectedRows(out _stripAnchor, out _))
					_stripAnchor = StripRow(e.X);
				SelectRows(_stripAnchor, StripRow(e.X));
			}

			private void picStrip_MouseMove(object sender, MouseEventArgs e)
			{
				if ((e.Button == MouseButtons.Left) && (_coloring.NumColors > 0))
					SelectRows(_stripAnchor, StripRow(e.X));
			}

		#endregion //Grid and strip

		#region Selected colors

			private void cmdColor_Click(object sender, EventArgs e)
			{
				if (GetSelectedRows(out int first, out int last))
					PickColor(first, last);
			}

			private void cmdSmooth_Click(object sender, EventArgs e)
			{	//smooth colors in selected rows between top and bottom color
				if (!GetSelectedRows(out int first, out int last) || (last - first < 2))
					return;
				DColor[] map = CopyMap();
				for (int i = first + 1; i < last; i++)
					map[i] = Blend(map[first], map[last], (double)(i - first) / (last - first));
				ApplyMap(map, first, last);
			}

			private void cmdReverse_Click(object sender, EventArgs e)
			{
				if (!GetSelectedRows(out int first, out int last) || (first == last))
					return;
				DColor[] map = CopyMap();
				Array.Reverse(map, first, last - first + 1);
				ApplyMap(map, first, last);
			}

			private void cmdAdd_Click(object sender, EventArgs e)
			{
				//Insert colors after the selection, blending into the next one (the map wraps: after the last color comes the first)
				if (!GetSelectedRows(out _, out int last))
					last = _coloring.NumColors - 1;
				int count = Math.Min((int)nudAdd.Value, MAX_COLORS - _coloring.NumColors);
				if (count < 1)
					return;
				List<DColor> map = new List<DColor>(_coloring.ColorMap);
				DColor from = map[last];
				DColor to = map[(last + 1) % map.Count];
				map.InsertRange(last + 1, Enumerable.Range(1, count).Select(i => Blend(from, to, (double)i / (count + 1))));
				ApplyMap(map.ToArray(), last + 1, last + count);
			}

			private void cmdDel_Click(object sender, EventArgs e)
			{
				//Delete the selected colors (a map keeps at least one)
				if (!GetSelectedRows(out int first, out int last) || (last - first + 1 >= _coloring.NumColors))
					return;
				List<DColor> map = new List<DColor>(_coloring.ColorMap);
				map.RemoveRange(first, last - first + 1);
				int row = Math.Min(first, map.Count - 1);
				ApplyMap(map.ToArray(), row, row);
			}

		#endregion //Selected colors

		#region Whole map

			private void cmdStretch_Click(object sender, EventArgs e)
			{
				//Same color sequence over a different number of colors
				DColor[] old = _coloring.ColorMap;
				DColor[] map = new DColor[(int)nudStretch.Value];
				if (map.Length == old.Length)
					return;
				for (int i = 0; i < map.Length; i++)
				{
					double pos = (double)i * (old.Length - 1) / (map.Length - 1);
					int lo = (int)pos;
					map[i] = Blend(old[lo], old[Math.Min(lo + 1, old.Length - 1)], pos - lo);
				}
				ApplyMap(map, 0, 0);
			}

			private void cmdNew_Click(object sender, EventArgs e)
			{
				if (!ConfirmDiscard())
					return;
				ApplyMap(NewMap(), 0, 0);
				_coloring.ColorFile = "";
				txtFile.Text = "";
				SetDirty(true);
			}

			/// <summary>Starting point for a new map: 256 greys, black to white.</summary>
			public static DColor[] NewMap()
			{
				return Enumerable.Range(0, 256).Select(i => DColor.FromArgb(i, i, i)).ToArray();
			}

			private void cmdUndo_Click(object sender, EventArgs e)
			{
				if (_undo.Count == 0)
					return;
				bool hasRows = GetSelectedRows(out int first, out int last);
				_coloring.ColorMap = _undo[_undo.Count - 1];
				_undo.RemoveAt(_undo.Count - 1);
				cmdUndo.Enabled = _undo.Count > 0;
				ShowMap();
				if (hasRows)
					SelectRows(Math.Min(first, _coloring.NumColors - 1), Math.Min(last, _coloring.NumColors - 1));
				SetDirty(true);
			}

		#endregion //Whole map

		#region Files

			private void cmdLoad_Click(object sender, EventArgs e)
			{
				//load current file as colormap
				if (!string.IsNullOrEmpty(txtFile.Text) && File.Exists(txtFile.Text) && ConfirmDiscard())
					LoadFile(txtFile.Text);
			}

			/// <summary>Shows the Coloring's current map and cycling (after a fractal file changed them).</summary>
			public void RefreshFromColoring()
			{
				ClearUndo();
				SetColoring();
			}

			public void BrowseForColorMap()
			{
				//lets the main form's File > Open Color Map menu reuse the Browse button
				cmdBrowse_Click(this, EventArgs.Empty);
			}

			private void cmdBrowse_Click(object sender, EventArgs e)
			{
				try
				{
					if (!ConfirmDiscard())
						return;
					using (OpenFileDialog openDialog = new OpenFileDialog())
					{
						openDialog.InitialDirectory = CurrentFolder();
						openDialog.Title = "Color Map Location";
						openDialog.Filter = "Color Maps (*.map)|*.map|All Files (*.*)|*.*";
						if ((openDialog.ShowDialog(this) == DialogResult.OK) && File.Exists(openDialog.FileName))
							LoadFile(openDialog.FileName);
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void cmdSave_Click(object sender, EventArgs e)
			{	//Save Coloring to a file
				bool saved = string.IsNullOrWhiteSpace(txtFile.Text) ? SaveAs() : SaveColors(txtFile.Text);
				if (saved && !_standalone)
					this.Hide();
			}

			private void cmdSaveAs_Click(object sender, EventArgs e)
			{
				SaveAs();
			}

			private void cmdHide_Click(object sender, EventArgs e)
			{
				if (_standalone)
					Close();
				else
					this.Hide();
			}

			protected override void OnFormClosing(FormClosingEventArgs e)
			{
				if ((e.CloseReason == CloseReason.UserClosing) && !ConfirmDiscard())
					e.Cancel = true;
				base.OnFormClosing(e);
			}

		#endregion //Files

		#region Cycling

			private void optLinear_CheckedChanged(object sender, EventArgs e)
			{
				//select Linear color = n/factor
				if (optLinear.Checked)
					ChangeCycleType(Coloring.eCycleType.Linear);
			}

			private void optGeometric_CheckedChanged(object sender, EventArgs e)
			{
				//select Geometric color = n ^ (1/Fact)
				if (optGeometric.Checked)
					ChangeCycleType(Coloring.eCycleType.Geometric);
			}

			private void optExponential_CheckedChanged(object sender, EventArgs e)
			{
				//select exponential color = Log        n
				//											factor
				if (optExponential.Checked)
					ChangeCycleType(Coloring.eCycleType.Exponential);
			}

			private void txtCycleStart_Validating(object sender, CancelEventArgs e)
			{
				if (!int.TryParse(txtCycleStart.Text, out int cycleStart))
					e.Cancel = true;
				else if (cycleStart != _coloring.CycleStart)
				{
					_coloring.CycleStart = cycleStart;
					SetDirty(true);
				}
			}

			private void txtFactor_Validating(object sender, CancelEventArgs e)
			{
				bool ok = double.TryParse(txtFactor.Text, out double factor);
				switch (_coloring.CycleType)
				{
					case Coloring.eCycleType.Linear:
						ok = ok && (factor > 0);
						break;
					case Coloring.eCycleType.Exponential:
						ok = ok && (factor > 1d);
						break;
					default:
						ok = ok && (factor >= 1d);
						break;
				}
				if (!ok)
					e.Cancel = true;
				else if (factor != _coloring.CycleFactor)
				{
					_coloring.CycleFactor = factor;
					SetDirty(true);
				}
			}

		#endregion //Cycling

		#region Methods

			private void SetColoring()
			{
				//Set form Components based on Coloring
				try
				{
					ShowMap();
					bLoading = true;

					//txtFile
					txtFile.Text = _coloring.ColorFile;

					//fraColors
					if (_coloring.CycleStart < 1)
						_coloring.CycleStart = 1;
					txtCycleStart.Text = _coloring.CycleStart.ToString();
					if (_coloring.CycleFactor < 1d)
						_coloring.CycleFactor = 1d;
					txtFactor.Text = _coloring.CycleFactor.ToString();
					ChangeCycleType(_coloring.CycleType);
					SetDirty(false);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				bLoading = false;
			}

			/// <summary>Fills the grid and the strip from the Coloring's map.</summary>
			private void ShowMap()
			{
				bool wasLoading = bLoading;
				try
				{
					bLoading = true;
					grdColor.RowCount = _coloring.NumColors;
					for (int row = 0; row < _coloring.NumColors; row++)
						ShowRow(row);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				bLoading = wasLoading;
				ShowSelection();
			}

			private void ShowRow(int row)
			{
				DColor c = _coloring.ColorMap[row];
				grdColor[0, row].Value = row;
				grdColor[1, row].Value = (int)c.R;
				grdColor[2, row].Value = (int)c.G;
				grdColor[3, row].Value = (int)c.B;
				grdColor[4, row].Value = c.Name;
				grdColor[4, row].Style.BackColor = c;
				grdColor[4, row].Style.ForeColor = (c.R * 299 + c.G * 587 + c.B * 114 > 128000) ? DColor.Black : DColor.White;
			}

			private void ShowSelection()
			{
				if (GetSelectedRows(out int first, out int last))
					lblSelected.Text = string.Format("{0} to {1} ({2} of {3})", first, last, last - first + 1, _coloring.NumColors);
				else
					lblSelected.Text = string.Format("none of {0}", _coloring.NumColors);
				picStrip.Invalidate();
			}

			/// <summary>First and last row with a selected cell; false if nothing is selected.</summary>
			private bool GetSelectedRows(out int first, out int last)
			{
				first = int.MaxValue;
				last = -1;
				foreach (DataGridViewCell cell in grdColor.SelectedCells)
				{
					first = Math.Min(first, cell.RowIndex);
					last = Math.Max(last, cell.RowIndex);
				}
				return last >= 0;
			}

			/// <summary>Selects the rows between the two (in either order) and scrolls to the second one.</summary>
			private void SelectRows(int from, int to)
			{
				bool wasLoading = bLoading;
				try
				{
					bLoading = true;
					grdColor.CurrentCell = grdColor[0, to];		//also scrolls
					grdColor.ClearSelection();
					for (int row = Math.Min(from, to); row <= Math.Max(from, to); row++)
						grdColor[0, row].Selected = true;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
				bLoading = wasLoading;
				ShowSelection();
			}

			private DColor[] CopyMap()
			{
				return (DColor[])_coloring.ColorMap.Clone();
			}

			/// <summary>Makes an edited map current (undoable) and selects these rows.</summary>
			private void ApplyMap(DColor[] map, int first, int last)
			{
				PushUndo();
				_coloring.ColorMap = map;
				ShowMap();
				SelectRows(first, last);
				SetDirty(true);
			}

			private void PushUndo()
			{
				//edits always replace the array, so the old one can be kept as it is
				_undo.Add(_coloring.ColorMap);
				if (_undo.Count > MAX_UNDO)
					_undo.RemoveAt(0);
				cmdUndo.Enabled = true;
			}

			private void ClearUndo()
			{
				_undo.Clear();
				cmdUndo.Enabled = false;
			}

			private static DColor Blend(DColor a, DColor b, double t)
			{
				return DColor.FromArgb(
					(int)Math.Round(a.R + (b.R - a.R) * t),
					(int)Math.Round(a.G + (b.G - a.G) * t),
					(int)Math.Round(a.B + (b.B - a.B) * t));
			}

			private void PickColor(int first, int last)
			{
				using (ColorDialog cDialog = new ColorDialog())
				{
					cDialog.Color = _coloring.ColorMap[first];
					cDialog.FullOpen = true;
					cDialog.AnyColor = true;
					if (cDialog.ShowDialog(this) != DialogResult.OK)
						return;
					DColor[] map = CopyMap();
					//FromArgb drops the name of a known color, so the grid always shows hex
					DColor c = DColor.FromArgb(cDialog.Color.R, cDialog.Color.G, cDialog.Color.B);
					for (int i = first; i <= last; i++)
						map[i] = c;
					ApplyMap(map, first, last);
				}
			}

			private void ChangeCycleType(Coloring.eCycleType newType)
			{
				//change Cycle type on interface and Coloring
				try
				{
					//turn on selected type
					switch (newType)
					{
						case Coloring.eCycleType.Linear:
							optLinear.Checked = true;
						break;

						case Coloring.eCycleType.Geometric:
							optGeometric.Checked = true;
							break;

						case Coloring.eCycleType.Exponential:
							optExponential.Checked = true;
							if (_coloring.CycleFactor <= 1.0d)
								_coloring.CycleFactor = 1.01d;
							txtFactor.Text = _coloring.CycleFactor.ToString();
							break;
					}

					//set Coloring
					bool changed = _coloring.CycleType != newType;
					_coloring.CycleType = newType;
					if (changed)
						SetDirty(true);
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void SetDirty(bool dirty)
			{
				_dirty = dirty;
				string sName = string.IsNullOrEmpty(_coloring.ColorFile) ? "New map" : Path.GetFileName(_coloring.ColorFile);
				this.Text = sName + (dirty ? "*" : "") + (_standalone ? " - MtFract Map Editor" : "");
			}

			/// <summary>
			/// Stand-alone only: offers to save changes. False means stay (cancelled, or the save failed).
			/// In MtFract the edited colors stay in use when the form closes, so it doesn't ask.
			/// </summary>
			private bool ConfirmDiscard()
			{
				if (!_standalone || !_dirty)
					return true;
				switch (MessageBox.Show(this, "Save the changes to this color map?", "MtFract Map Editor",
					MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
				{
					case DialogResult.Yes:
						return string.IsNullOrEmpty(_coloring.ColorFile) ? SaveAs() : SaveColors(_coloring.ColorFile);
					case DialogResult.No:
						return true;
					default:
						return false;
				}
			}

			private string CurrentFolder()
			{
				string sFolder = string.IsNullOrEmpty(_coloring.ColorFile) ? null : Path.GetDirectoryName(_coloring.ColorFile);
				return Directory.Exists(sFolder) ? sFolder : Coloring.MapsFolder;
			}

			private void LoadFile(string sFile)
			{
				_coloring.ColorFile = sFile;
				_coloring.LoadColorMap(sFile);
				if (_coloring.NumColors == 0)
					_coloring.ColorMap = NewMap();		//not a map file, or an empty one
				RefreshFromColoring();
			}

			private bool SaveAs()
			{
				using (SaveFileDialog saveDialog = new SaveFileDialog())
				{
					saveDialog.InitialDirectory = CurrentFolder();
					saveDialog.Title = "Save Color Map";
					saveDialog.Filter = "Color Maps (*.map)|*.map|All Files (*.*)|*.*";
					saveDialog.DefaultExt = "map";
					saveDialog.FileName = Path.GetFileName(_coloring.ColorFile ?? "");
					return (saveDialog.ShowDialog(this) == DialogResult.OK) && SaveColors(saveDialog.FileName);
				}
			}

			private bool SaveColors(string sFile)
			{	//save current colors to a file
				try
				{
					_coloring.SaveColorMap(sFile);
					txtFile.Text = sFile;
					SetDirty(false);
					return true;
				}
				catch (Exception ex)
				{
					cErrlog.Log(ex);
					MessageBox.Show(this, "Could not save " + sFile + "\n\n" + ex.Message, "Save Color Map",
						MessageBoxButtons.OK, MessageBoxIcon.Warning);
					return false;
				}
			}

		#endregion //Methods
	}
}
