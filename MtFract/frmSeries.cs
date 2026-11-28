using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace MtFract
{
	public partial class frmSeries : Form
	{
		private SeriesData m_data;

		/// <summary>OK was clicked: the series data has the new settings (frmMain applies the anti-aliasing).</summary>
		public event EventHandler Applied;
		/// <summary>Save... was clicked: the series data has the form's settings; frmMain writes the file.</summary>
		public event EventHandler SaveRequested;
		/// <summary>Load... was clicked: frmMain reads a file into the series data and calls RefreshData.</summary>
		public event EventHandler LoadRequested;
		private const string DEC_FORMAT = "0.0000000000000000000000000000E+00";

		#region frmSeries

			public frmSeries()
			{
				InitializeComponent();
			}

			public frmSeries(SeriesData data): base()
			{
				InitializeComponent();
                m_data = data;
				RefreshData(data);
			}

			private void cmdGetCenter_Click(object sender, EventArgs e)
			{
				//return control to frmMain, modify SeriesData to indicate that we are waiting for centerpoint
				m_data.bWaitingForCenter = true;
				this.Hide();
			}

			private void cmdBrowse_Click(object sender, EventArgs e)
			{
				FolderBrowserDialog folderPicker = new FolderBrowserDialog();

				try
				{
					//setup folderPicker	
					folderPicker.ShowNewFolderButton = true;
					folderPicker.Description = "Select the path to save the Mandelbrot image files";

					//set directory
					if (System.IO.Directory.Exists(m_data.SavePath))
					{
						folderPicker.SelectedPath = m_data.SavePath;
					}
					else
					{
						folderPicker.SelectedPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
					}

					//open FolderBrowserdialog
					DialogResult result = folderPicker.ShowDialog();
					if (result == DialogResult.OK)
					{
						txtFilePath.Text = folderPicker.SelectedPath;
					}
					
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void txtPanPixels_Validating(object sender, CancelEventArgs e)
			{
				int iTest;
				try
				{
					if (!int.TryParse(txtPanPixels.Text, out iTest))
					{
						//not an integer
						MessageBox.Show("Invalid Pan value", "Must be an non-negative integer (0-1000)", MessageBoxButtons.OK);
						txtPanPixels.Text = "0";
						e.Cancel = true;
					}
					else if (iTest < 0)
					{
						MessageBox.Show("Invalid Pan value", "Must be an non-negative integer (0-1000)", MessageBoxButtons.OK);
						txtPanPixels.Text = "0";
						e.Cancel = true;
					}
				}
				catch(Exception ex){cErrlog.Log(ex);}
			}

			private void txtZoomValue_Validating(object sender, CancelEventArgs e)
			{
				double dTest = 1.0;

				try
				{
					if (!double.TryParse(txtZoomValue.Text, out dTest))
					{
						//not a float
						MessageBox.Show("Invalid Zoom Value", "Must be non-zero positive real number (0.001 - 1000)", MessageBoxButtons.OK);
						txtZoomValue.Text = "1.0";
						e.Cancel = true;
					}
					else if (dTest == 0.0)
					{
						MessageBox.Show("Invalid Zoom value", "Must be non-zero positive real number (0.001 - 1000)", MessageBoxButtons.OK);
						txtZoomValue.Text = "1.0";
						e.Cancel = true;
					}
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			private void txtNextNumber_Validating(object sender, CancelEventArgs e)
			{
				int iTest = 1;
				try
				{
					if (!int.TryParse(txtNextNumber.Text, out iTest))
					{
						MessageBox.Show("Invalid Next Number", "Must be non-zero integer (0 - 10000)", MessageBoxButtons.OK);
						txtNextNumber.Text = "1";
						e.Cancel = true;
					}
				}
				catch(Exception ex){cErrlog.Log(ex);}
			}

			private void cmdCancel_Click(object sender, EventArgs e)
			{
				this.Close();
			}

			private void cmdOK_Click(object sender, EventArgs e)
			{
				ReadForm();
				m_data.ZoomType = SelectedZoomType;		//anything but Manual starts the series
				this.Hide();
				Applied?.Invoke(this, EventArgs.Empty);
			}

			private void cmdSaveZoom_Click(object sender, EventArgs e)
			{
				//frmMain writes the file (it owns the anti-aliasing setting and the file dialogs)
				ReadForm();
				SaveRequested?.Invoke(this, EventArgs.Empty);
			}

			private void cmdLoadZoom_Click(object sender, EventArgs e)
			{
				//frmMain reads the file into the series data and calls RefreshData
				LoadRequested?.Invoke(this, EventArgs.Empty);
			}

			/// <summary>Copies the form's fields into the series data.</summary>
			private void ReadForm()
			{
				try
				{
					//ZoomType is set by OK only (setting it starts the series)

					//Pan Zoom
					int iTest;
					if (int.TryParse(txtPanPixels.Text, out iTest))
					{
						if (iTest > 0)
							m_data.PanPix = iTest;
					}
					double dTest;
					if (double.TryParse(txtZoomValue.Text, out dTest))
					{
						if (dTest != 0d)
						{
							m_data.ZoomVal = dTest;
						}
					}

					//Center
					//any number of digits (deep zoom centers need more than decimal's 28)
					BigFloat bigTest;
					if (BigFloat.TryParseCulture(txtReal.Text, out bigTest))
					{
						m_data.ZoomCenter.xB = bigTest;
					}
					if (BigFloat.TryParseCulture(txtImaginary.Text, out bigTest))
					{
						m_data.ZoomCenter.yB = bigTest;
					}

					//Save Files
					m_data.SavePath = txtFilePath.Text;
					m_data.SavePrefix = txtFilePrefix.Text;
					if (int.TryParse(txtNextNumber.Text, out iTest))
					{
						m_data.NextSaveNum = iTest;
					}
                    if (optPng.Checked)
                        m_data.Extension = ".png";
                    else
                        m_data.Extension = ".bmp";

					//Anti-aliasing: the checked radio button's Tag is 0 (off) or N for N x N
					foreach (Control c in grpAA.Controls)
						if (c is RadioButton rb && rb.Checked && int.TryParse(rb.Tag as string, out int aa))
							m_data.AntiAlias = aa;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}


		#endregion //frmSeries

		#region //Methods

			/// <summary>The zoom type chosen on the form (not applied until OK).</summary>
			public eZoomType SelectedZoomType
			{
				get
				{
					if (optSeriesZoomIn.Checked) return eZoomType.SeriesIn;
					if (optSeriesZoomOut.Checked) return eZoomType.SeriesOut;
					if (optSeriesZoomPan.Checked) return eZoomType.SeriesPan;
					return eZoomType.Manual;
				}
			}

			/// <summary>Shows the data, with this zoom type selected (e.g. one loaded from a file, not started yet).</summary>
			public void RefreshData(SeriesData formData, eZoomType showType)
			{
				RefreshData(formData);
				if (showType == eZoomType.SeriesIn) optSeriesZoomIn.Checked = true;
				else if (showType == eZoomType.SeriesOut) optSeriesZoomOut.Checked = true;
				else if (showType == eZoomType.SeriesPan) optSeriesZoomPan.Checked = true;
				txtZoomValue.Text = formData.ZoomVal.ToString();
			}

			public void RefreshData(SeriesData formData)
			{
				//constructor with initial Data
				m_data = formData;
				try
				{
					//load form from the data

					//Zoomtype
					switch (m_data.ZoomType)
					{
						case eZoomType.Manual:
							optManual.Checked = true;
							txtZoomValue.Text = m_data.ZoomVal.ToString();		//kept for the next series
							break;

						case eZoomType.SeriesIn:
							optSeriesZoomIn.Checked = true;
							txtZoomValue.Text = m_data.ZoomVal.ToString();
							break;

						case eZoomType.SeriesOut:
							optSeriesZoomOut.Checked = true;
							txtZoomValue.Text = m_data.ZoomVal.ToString();
							break;

						case eZoomType.SeriesPan:
							optSeriesZoomPan.Checked = true;
							txtZoomValue.Text = "1.0";
							break;

						default:
							optManual.Checked = true;
							txtZoomValue.Text = "1.0";
							break;
					}

					//Pan Pixels
					txtPanPixels.Text = m_data.PanPix.ToString();

					//Center
					txtReal.Text = CenterText(m_data.ZoomCenter.xB);
					txtImaginary.Text = CenterText(m_data.ZoomCenter.yB);

					//Save File
					txtFilePath.Text = m_data.SavePath;
					txtFilePrefix.Text = m_data.SavePrefix;
                    txtNextNumber.Text = m_data.NextSaveNum.ToString("0000");
                    if (m_data.Extension.ToLower() == ".png")
                        optPng.Checked = true;
                    else
                        optBmp.Checked = true;

					//Anti-aliasing (0 = off; a size without a button picks the nearest one)
					RadioButton best = optAaOff;
					if (m_data.AntiAlias > 0)
					{
						int bestDiff = int.MaxValue;
						foreach (RadioButton rb in new[] { optAa2, optAa3, optAa4, optAa6, optAa8 })
						{
							int d = Math.Abs(int.Parse((string)rb.Tag) - m_data.AntiAlias);
							if (d < bestDiff) { bestDiff = d; best = rb; }
						}
					}
					best.Checked = true;

					this.Show();
					this.TopMost = true;
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

			/// <summary>Center coordinate with all its digits (at least 29, like the old decimal format).</summary>
			private static string CenterText(BigFloat value)
			{
				return value.ToString(Math.Max(29, value.SignificantDigits));
			}

			public void ReturnCenterPoint()
			{
				//frmMain modified it's copy of m_data
				try
				{
					//get CenterPoint
					txtReal.Text = CenterText(m_data.ZoomCenter.xB);
					txtImaginary.Text = CenterText(m_data.ZoomCenter.yB);

					//show form again
					this.Show();
				}
				catch (Exception ex) { cErrlog.Log(ex); }
			}

		#endregion //Methods

 

	}
}
