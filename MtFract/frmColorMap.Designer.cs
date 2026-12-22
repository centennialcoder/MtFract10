namespace MtFract
{
	partial class frmColorMap
	{
		/// <summary>
		/// Required designer variable.
		/// </summary>
		private System.ComponentModel.IContainer components = null;

		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
		protected override void Dispose(bool disposing)
		{
			if (disposing && (components != null))
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		#region Windows Form Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(frmColorMap));
			this.grdColor = new System.Windows.Forms.DataGridView();
			this.Column1 = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.Red = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.Green = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.Blue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.Color = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.cmdSmooth = new System.Windows.Forms.Button();
			this.cmdBrowse = new System.Windows.Forms.Button();
			this.txtFile = new System.Windows.Forms.TextBox();
			this.cmdSave = new System.Windows.Forms.Button();
			this.cmdLoad = new System.Windows.Forms.Button();
			this.fraColors = new System.Windows.Forms.GroupBox();
			this.txtCycleStart = new System.Windows.Forms.TextBox();
			this.txtFactor = new System.Windows.Forms.TextBox();
			this.optExponential = new System.Windows.Forms.RadioButton();
			this.optGeometric = new System.Windows.Forms.RadioButton();
			this.optLinear = new System.Windows.Forms.RadioButton();
			this.Label2 = new System.Windows.Forms.Label();
			this.Label1 = new System.Windows.Forms.Label();
			this.cmdHide = new System.Windows.Forms.Button();
			this.cmdAdd = new System.Windows.Forms.Button();
			this.cmdDel = new System.Windows.Forms.Button();
			this.picStrip = new System.Windows.Forms.PictureBox();
			this.fraSelected = new System.Windows.Forms.GroupBox();
			this.lblSelected = new System.Windows.Forms.Label();
			this.cmdColor = new System.Windows.Forms.Button();
			this.cmdReverse = new System.Windows.Forms.Button();
			this.nudAdd = new System.Windows.Forms.NumericUpDown();
			this.fraMap = new System.Windows.Forms.GroupBox();
			this.nudStretch = new System.Windows.Forms.NumericUpDown();
			this.cmdStretch = new System.Windows.Forms.Button();
			this.cmdNew = new System.Windows.Forms.Button();
			this.cmdUndo = new System.Windows.Forms.Button();
			this.cmdSaveAs = new System.Windows.Forms.Button();
			((System.ComponentModel.ISupportInitialize)(this.grdColor)).BeginInit();
			this.fraColors.SuspendLayout();
			this.SuspendLayout();
			// 
			// grdColor
			// 
			this.grdColor.AllowUserToAddRows = false;
			this.grdColor.AllowUserToDeleteRows = false;
			this.grdColor.AllowUserToResizeRows = false;
			this.grdColor.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom)
							| System.Windows.Forms.AnchorStyles.Left)
							| System.Windows.Forms.AnchorStyles.Right)));
			this.grdColor.ColumnHeadersBorderStyle = System.Windows.Forms.DataGridViewHeaderBorderStyle.None;
			this.grdColor.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.grdColor.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.Column1,
            this.Red,
            this.Green,
            this.Blue,
            this.Color});
			this.grdColor.Location = new System.Drawing.Point(2, 66);
			this.grdColor.Name = "grdColor";
			this.grdColor.RowHeadersVisible = false;
			this.grdColor.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
			this.grdColor.Size = new System.Drawing.Size(288, 344);
			this.grdColor.TabIndex = 6;
			this.grdColor.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.grdColor_DoubleClick);
			this.grdColor.SelectionChanged += new System.EventHandler(this.grdColor_SelectionChanged);
			this.grdColor.CellValueChanged += new System.Windows.Forms.DataGridViewCellEventHandler(this.grdColor_CellValueChanged);
			// 
			// Column1
			// 
			this.Column1.FillWeight = 40F;
			this.Column1.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
			this.Column1.HeaderText = "#";
			this.Column1.Name = "Column1";
			this.Column1.ReadOnly = true;
			this.Column1.Width = 40;
			// 
			// Red
			// 
			this.Red.FillWeight = 40F;
			this.Red.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
			this.Red.HeaderText = "Red";
			this.Red.MaxInputLength = 3;
			this.Red.Name = "Red";
			this.Red.ToolTipText = "0-255";
			this.Red.Width = 40;
			// 
			// Green
			// 
			this.Green.FillWeight = 40F;
			this.Green.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
			this.Green.HeaderText = "Green";
			this.Green.MaxInputLength = 3;
			this.Green.Name = "Green";
			this.Green.ToolTipText = "0-255";
			this.Green.Width = 40;
			// 
			// Blue
			// 
			dataGridViewCellStyle1.NullValue = null;
			this.Blue.DefaultCellStyle = dataGridViewCellStyle1;
			this.Blue.FillWeight = 40F;
			this.Blue.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
			this.Blue.HeaderText = "Blue";
			this.Blue.MaxInputLength = 3;
			this.Blue.Name = "Blue";
			this.Blue.ToolTipText = "0-255";
			this.Blue.Width = 40;
			// 
			// Color
			// 
			this.Color.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.Color.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
			this.Color.HeaderText = "Color";
			this.Color.MaxInputLength = 8;
			this.Color.Name = "Color";
			this.Color.ReadOnly = true;
			this.Color.ToolTipText = "hex number ARGB";
			// 
			// cmdSmooth
			// 
			this.cmdSmooth.Location = new System.Drawing.Point(8, 67);
			this.cmdSmooth.Name = "cmdSmooth";
			this.cmdSmooth.Size = new System.Drawing.Size(75, 23);
			this.cmdSmooth.TabIndex = 9;
			this.cmdSmooth.Text = "Smooth";
			this.cmdSmooth.UseVisualStyleBackColor = true;
			this.cmdSmooth.Click += new System.EventHandler(this.cmdSmooth_Click);
			// 
			// cmdBrowse
			// 
			this.cmdBrowse.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
			this.cmdBrowse.BackColor = System.Drawing.SystemColors.Control;
			this.cmdBrowse.Cursor = System.Windows.Forms.Cursors.Default;
			this.cmdBrowse.Font = new System.Drawing.Font("Tahoma", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.cmdBrowse.ForeColor = System.Drawing.SystemColors.ControlText;
			this.cmdBrowse.Image = ((System.Drawing.Image)(resources.GetObject("cmdBrowse.Image")));
			this.cmdBrowse.Location = new System.Drawing.Point(445, 416);
			this.cmdBrowse.Name = "cmdBrowse";
			this.cmdBrowse.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.cmdBrowse.Size = new System.Drawing.Size(23, 22);
			this.cmdBrowse.TabIndex = 8;
			this.cmdBrowse.TextAlign = System.Drawing.ContentAlignment.BottomCenter;
			this.cmdBrowse.UseVisualStyleBackColor = false;
			this.cmdBrowse.Click += new System.EventHandler(this.cmdBrowse_Click);
			// 
			// txtFile
			// 
			this.txtFile.AcceptsReturn = true;
			this.txtFile.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)
							| System.Windows.Forms.AnchorStyles.Right)));
			this.txtFile.BackColor = System.Drawing.SystemColors.Window;
			this.txtFile.Cursor = System.Windows.Forms.Cursors.IBeam;
			this.txtFile.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.txtFile.ForeColor = System.Drawing.SystemColors.WindowText;
			this.txtFile.Location = new System.Drawing.Point(2, 418);
			this.txtFile.MaxLength = 0;
			this.txtFile.Name = "txtFile";
			this.txtFile.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.txtFile.Size = new System.Drawing.Size(437, 20);
			this.txtFile.TabIndex = 7;
			// 
			// cmdSave
			// 
			this.cmdSave.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
			this.cmdSave.BackColor = System.Drawing.SystemColors.Control;
			this.cmdSave.Cursor = System.Windows.Forms.Cursors.Default;
			this.cmdSave.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.cmdSave.ForeColor = System.Drawing.SystemColors.ControlText;
			this.cmdSave.Location = new System.Drawing.Point(275, 444);
			this.cmdSave.Name = "cmdSave";
			this.cmdSave.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.cmdSave.Size = new System.Drawing.Size(96, 23);
			this.cmdSave.TabIndex = 11;
			this.cmdSave.Text = "Save";
			this.cmdSave.UseVisualStyleBackColor = false;
			this.cmdSave.Click += new System.EventHandler(this.cmdSave_Click);
			// 
			// cmdLoad
			// 
			this.cmdLoad.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)));
			this.cmdLoad.BackColor = System.Drawing.SystemColors.Control;
			this.cmdLoad.Cursor = System.Windows.Forms.Cursors.Default;
			this.cmdLoad.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.cmdLoad.ForeColor = System.Drawing.SystemColors.ControlText;
			this.cmdLoad.Location = new System.Drawing.Point(2, 444);
			this.cmdLoad.Name = "cmdLoad";
			this.cmdLoad.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.cmdLoad.Size = new System.Drawing.Size(96, 23);
			this.cmdLoad.TabIndex = 10;
			this.cmdLoad.Text = "Load Color Map";
			this.cmdLoad.UseVisualStyleBackColor = false;
			this.cmdLoad.Click += new System.EventHandler(this.cmdLoad_Click);
			// 
			// fraColors
			// 
			this.fraColors.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)
							| System.Windows.Forms.AnchorStyles.Right)));
			this.fraColors.BackColor = System.Drawing.SystemColors.Control;
			this.fraColors.Controls.Add(this.txtCycleStart);
			this.fraColors.Controls.Add(this.txtFactor);
			this.fraColors.Controls.Add(this.optExponential);
			this.fraColors.Controls.Add(this.optGeometric);
			this.fraColors.Controls.Add(this.optLinear);
			this.fraColors.Controls.Add(this.Label2);
			this.fraColors.Controls.Add(this.Label1);
			this.fraColors.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.fraColors.ForeColor = System.Drawing.SystemColors.ControlText;
			this.fraColors.Location = new System.Drawing.Point(2, 468);
			this.fraColors.Name = "fraColors";
			this.fraColors.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.fraColors.Size = new System.Drawing.Size(466, 73);
			this.fraColors.TabIndex = 12;
			this.fraColors.TabStop = false;
			this.fraColors.Text = "Coloring";
			// 
			// txtCycleStart
			// 
			this.txtCycleStart.AcceptsReturn = true;
			this.txtCycleStart.BackColor = System.Drawing.SystemColors.Window;
			this.txtCycleStart.Cursor = System.Windows.Forms.Cursors.IBeam;
			this.txtCycleStart.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.txtCycleStart.ForeColor = System.Drawing.SystemColors.WindowText;
			this.txtCycleStart.Location = new System.Drawing.Point(15, 42);
			this.txtCycleStart.MaxLength = 0;
			this.txtCycleStart.Name = "txtCycleStart";
			this.txtCycleStart.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.txtCycleStart.Size = new System.Drawing.Size(53, 20);
			this.txtCycleStart.TabIndex = 9;
			this.txtCycleStart.Text = "1";
			this.txtCycleStart.Validating += new System.ComponentModel.CancelEventHandler(this.txtCycleStart_Validating);
			// 
			// txtFactor
			// 
			this.txtFactor.AcceptsReturn = true;
			this.txtFactor.BackColor = System.Drawing.SystemColors.Window;
			this.txtFactor.Cursor = System.Windows.Forms.Cursors.IBeam;
			this.txtFactor.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.txtFactor.ForeColor = System.Drawing.SystemColors.WindowText;
			this.txtFactor.Location = new System.Drawing.Point(74, 42);
			this.txtFactor.MaxLength = 0;
			this.txtFactor.Name = "txtFactor";
			this.txtFactor.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.txtFactor.Size = new System.Drawing.Size(67, 20);
			this.txtFactor.TabIndex = 4;
			this.txtFactor.Text = "1";
			this.txtFactor.Validating += new System.ComponentModel.CancelEventHandler(this.txtFactor_Validating);
			// 
			// optExponential
			// 
			this.optExponential.AutoSize = true;
			this.optExponential.BackColor = System.Drawing.SystemColors.Control;
			this.optExponential.Cursor = System.Windows.Forms.Cursors.Default;
			this.optExponential.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.optExponential.ForeColor = System.Drawing.SystemColors.ControlText;
			this.optExponential.Location = new System.Drawing.Point(147, 43);
			this.optExponential.Name = "optExponential";
			this.optExponential.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.optExponential.Size = new System.Drawing.Size(140, 18);
			this.optExponential.TabIndex = 3;
			this.optExponential.TabStop = true;
			this.optExponential.Text = "Exponential: log basef n";
			this.optExponential.UseVisualStyleBackColor = false;
			this.optExponential.CheckedChanged += new System.EventHandler(this.optExponential_CheckedChanged);
			// 
			// optGeometric
			// 
			this.optGeometric.AutoSize = true;
			this.optGeometric.BackColor = System.Drawing.SystemColors.Control;
			this.optGeometric.Cursor = System.Windows.Forms.Cursors.Default;
			this.optGeometric.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.optGeometric.ForeColor = System.Drawing.SystemColors.ControlText;
			this.optGeometric.Location = new System.Drawing.Point(147, 27);
			this.optGeometric.Name = "optGeometric";
			this.optGeometric.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.optGeometric.Size = new System.Drawing.Size(118, 18);
			this.optGeometric.TabIndex = 2;
			this.optGeometric.TabStop = true;
			this.optGeometric.Text = "Geometric: n ^ (1/f)";
			this.optGeometric.UseVisualStyleBackColor = false;
			this.optGeometric.CheckedChanged += new System.EventHandler(this.optGeometric_CheckedChanged);
			// 
			// optLinear
			// 
			this.optLinear.AutoSize = true;
			this.optLinear.BackColor = System.Drawing.SystemColors.Control;
			this.optLinear.Cursor = System.Windows.Forms.Cursors.Default;
			this.optLinear.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.optLinear.ForeColor = System.Drawing.SystemColors.ControlText;
			this.optLinear.Location = new System.Drawing.Point(147, 11);
			this.optLinear.Name = "optLinear";
			this.optLinear.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.optLinear.Size = new System.Drawing.Size(80, 18);
			this.optLinear.TabIndex = 1;
			this.optLinear.TabStop = true;
			this.optLinear.Text = "Linear:   n/f";
			this.optLinear.UseVisualStyleBackColor = false;
			this.optLinear.CheckedChanged += new System.EventHandler(this.optLinear_CheckedChanged);
			// 
			// Label2
			// 
			this.Label2.AutoSize = true;
			this.Label2.BackColor = System.Drawing.SystemColors.Control;
			this.Label2.Cursor = System.Windows.Forms.Cursors.Default;
			this.Label2.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.Label2.ForeColor = System.Drawing.SystemColors.ControlText;
			this.Label2.Location = new System.Drawing.Point(6, 25);
			this.Label2.Name = "Label2";
			this.Label2.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.Label2.Size = new System.Drawing.Size(62, 14);
			this.Label2.TabIndex = 8;
			this.Label2.Text = "Linear Thru";
			// 
			// Label1
			// 
			this.Label1.BackColor = System.Drawing.SystemColors.Control;
			this.Label1.Cursor = System.Windows.Forms.Cursors.Default;
			this.Label1.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.Label1.ForeColor = System.Drawing.SystemColors.ControlText;
			this.Label1.Location = new System.Drawing.Point(74, 25);
			this.Label1.Name = "Label1";
			this.Label1.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.Label1.Size = new System.Drawing.Size(41, 13);
			this.Label1.TabIndex = 5;
			this.Label1.Text = "Factor";
			// 
			// cmdHide
			// 
			this.cmdHide.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
			this.cmdHide.BackColor = System.Drawing.SystemColors.Control;
			this.cmdHide.Cursor = System.Windows.Forms.Cursors.Default;
			this.cmdHide.Font = new System.Drawing.Font("Arial", 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
			this.cmdHide.ForeColor = System.Drawing.SystemColors.ControlText;
			this.cmdHide.Location = new System.Drawing.Point(201, 444);
			this.cmdHide.Name = "cmdHide";
			this.cmdHide.RightToLeft = System.Windows.Forms.RightToLeft.No;
			this.cmdHide.Size = new System.Drawing.Size(68, 23);
			this.cmdHide.TabIndex = 13;
			this.cmdHide.Text = "Hide";
			this.cmdHide.UseVisualStyleBackColor = false;
			this.cmdHide.Click += new System.EventHandler(this.cmdHide_Click);
			// 
			// cmdAdd
			// 
			this.cmdAdd.Location = new System.Drawing.Point(89, 96);
			this.cmdAdd.Name = "cmdAdd";
			this.cmdAdd.Size = new System.Drawing.Size(75, 23);
			this.cmdAdd.TabIndex = 14;
			this.cmdAdd.Text = "Insert";
			this.cmdAdd.UseVisualStyleBackColor = true;
			this.cmdAdd.Click += new System.EventHandler(this.cmdAdd_Click);
			// 
			// cmdDel
			// 
			this.cmdDel.Location = new System.Drawing.Point(89, 38);
			this.cmdDel.Name = "cmdDel";
			this.cmdDel.Size = new System.Drawing.Size(75, 23);
			this.cmdDel.TabIndex = 15;
			this.cmdDel.Text = "Delete";
			this.cmdDel.UseVisualStyleBackColor = true;
			this.cmdDel.Click += new System.EventHandler(this.cmdDel_Click);
			// 
			// picStrip
			// 
			this.picStrip.Location = new System.Drawing.Point(2, 2);
			this.picStrip.Name = "picStrip";
			this.picStrip.Size = new System.Drawing.Size(466, 60);
			this.picStrip.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
			this.picStrip.TabStop = false;
			this.picStrip.Paint += new System.Windows.Forms.PaintEventHandler(this.picStrip_Paint);
			this.picStrip.MouseDown += new System.Windows.Forms.MouseEventHandler(this.picStrip_MouseDown);
			this.picStrip.MouseMove += new System.Windows.Forms.MouseEventHandler(this.picStrip_MouseMove);
			this.picStrip.Resize += new System.EventHandler(this.picStrip_Resize);
			// 
			// fraSelected
			// 
			this.fraSelected.Location = new System.Drawing.Point(296, 66);
			this.fraSelected.Controls.Add(this.lblSelected);
			this.fraSelected.Controls.Add(this.cmdColor);
			this.fraSelected.Controls.Add(this.cmdReverse);
			this.fraSelected.Controls.Add(this.nudAdd);
			this.fraSelected.Controls.Add(this.cmdSmooth);
			this.fraSelected.Controls.Add(this.cmdAdd);
			this.fraSelected.Controls.Add(this.cmdDel);
			this.fraSelected.Name = "fraSelected";
			this.fraSelected.Size = new System.Drawing.Size(172, 160);
			this.fraSelected.Text = "Selected colors";
			this.fraSelected.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.fraSelected.TabStop = false;
			// 
			// lblSelected
			// 
			this.lblSelected.Location = new System.Drawing.Point(8, 18);
			this.lblSelected.Name = "lblSelected";
			this.lblSelected.Size = new System.Drawing.Size(156, 15);
			// 
			// cmdColor
			// 
			this.cmdColor.Location = new System.Drawing.Point(8, 38);
			this.cmdColor.Name = "cmdColor";
			this.cmdColor.Size = new System.Drawing.Size(75, 23);
			this.cmdColor.Text = "Set Color...";
			this.cmdColor.UseVisualStyleBackColor = true;
			this.cmdColor.Click += new System.EventHandler(this.cmdColor_Click);
			// 
			// cmdReverse
			// 
			this.cmdReverse.Location = new System.Drawing.Point(89, 67);
			this.cmdReverse.Name = "cmdReverse";
			this.cmdReverse.Size = new System.Drawing.Size(75, 23);
			this.cmdReverse.Text = "Reverse";
			this.cmdReverse.UseVisualStyleBackColor = true;
			this.cmdReverse.Click += new System.EventHandler(this.cmdReverse_Click);
			// 
			// nudAdd
			// 
			this.nudAdd.Location = new System.Drawing.Point(8, 98);
			this.nudAdd.Name = "nudAdd";
			this.nudAdd.Size = new System.Drawing.Size(75, 20);
			this.nudAdd.Maximum = new decimal(new int[] {4096, 0, 0, 0});
			this.nudAdd.Minimum = new decimal(new int[] {1, 0, 0, 0});
			this.nudAdd.Value = new decimal(new int[] {32, 0, 0, 0});
			// 
			// fraMap
			// 
			this.fraMap.Location = new System.Drawing.Point(296, 232);
			this.fraMap.Controls.Add(this.nudStretch);
			this.fraMap.Controls.Add(this.cmdStretch);
			this.fraMap.Controls.Add(this.cmdNew);
			this.fraMap.Controls.Add(this.cmdUndo);
			this.fraMap.Controls.Add(this.cmdSaveAs);
			this.fraMap.Name = "fraMap";
			this.fraMap.Size = new System.Drawing.Size(172, 112);
			this.fraMap.Text = "Whole map";
			this.fraMap.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.fraMap.TabStop = false;
			// 
			// nudStretch
			// 
			this.nudStretch.Location = new System.Drawing.Point(8, 20);
			this.nudStretch.Name = "nudStretch";
			this.nudStretch.Size = new System.Drawing.Size(75, 20);
			this.nudStretch.Maximum = new decimal(new int[] {65536, 0, 0, 0});
			this.nudStretch.Minimum = new decimal(new int[] {2, 0, 0, 0});
			this.nudStretch.Value = new decimal(new int[] {1024, 0, 0, 0});
			// 
			// cmdStretch
			// 
			this.cmdStretch.Location = new System.Drawing.Point(89, 18);
			this.cmdStretch.Name = "cmdStretch";
			this.cmdStretch.Size = new System.Drawing.Size(75, 23);
			this.cmdStretch.Text = "Resize to";
			this.cmdStretch.UseVisualStyleBackColor = true;
			this.cmdStretch.Click += new System.EventHandler(this.cmdStretch_Click);
			// 
			// cmdNew
			// 
			this.cmdNew.Location = new System.Drawing.Point(8, 48);
			this.cmdNew.Name = "cmdNew";
			this.cmdNew.Size = new System.Drawing.Size(75, 23);
			this.cmdNew.Text = "New";
			this.cmdNew.UseVisualStyleBackColor = true;
			this.cmdNew.Click += new System.EventHandler(this.cmdNew_Click);
			// 
			// cmdUndo
			// 
			this.cmdUndo.Location = new System.Drawing.Point(89, 48);
			this.cmdUndo.Name = "cmdUndo";
			this.cmdUndo.Size = new System.Drawing.Size(75, 23);
			this.cmdUndo.Text = "Undo";
			this.cmdUndo.UseVisualStyleBackColor = true;
			this.cmdUndo.Click += new System.EventHandler(this.cmdUndo_Click);
			// 
			// cmdSaveAs
			// 
			this.cmdSaveAs.Location = new System.Drawing.Point(8, 78);
			this.cmdSaveAs.Name = "cmdSaveAs";
			this.cmdSaveAs.Size = new System.Drawing.Size(156, 23);
			this.cmdSaveAs.Text = "Save As...";
			this.cmdSaveAs.UseVisualStyleBackColor = true;
			this.cmdSaveAs.Click += new System.EventHandler(this.cmdSaveAs_Click);
			// 
			// frmColorMap
			// 
			this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
			this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			this.ClientSize = new System.Drawing.Size(470, 545);
			this.MinimumSize = new System.Drawing.Size(486, 584);
			this.Controls.Add(this.picStrip);
			this.Controls.Add(this.fraSelected);
			this.Controls.Add(this.fraMap);
			this.Controls.Add(this.cmdHide);
			this.Controls.Add(this.fraColors);
			this.Controls.Add(this.grdColor);
			this.Controls.Add(this.cmdBrowse);
			this.Controls.Add(this.txtFile);
			this.Controls.Add(this.cmdSave);
			this.Controls.Add(this.cmdLoad);
			this.Icon = ((System.Drawing.Icon)(resources.GetObject("$this.Icon")));
			this.Name = "frmColorMap";
			this.Text = "frmColorMap";
			((System.ComponentModel.ISupportInitialize)(this.grdColor)).EndInit();
			this.fraColors.ResumeLayout(false);
			this.fraColors.PerformLayout();
			this.ResumeLayout(false);
			this.PerformLayout();

		}

		#endregion

		internal System.Windows.Forms.DataGridView grdColor;
		internal System.Windows.Forms.Button cmdSmooth;
		public System.Windows.Forms.Button cmdBrowse;
		public System.Windows.Forms.TextBox txtFile;
		public System.Windows.Forms.Button cmdSave;
		public System.Windows.Forms.Button cmdLoad;
		public System.Windows.Forms.GroupBox fraColors;
		public System.Windows.Forms.TextBox txtCycleStart;
		public System.Windows.Forms.TextBox txtFactor;
		public System.Windows.Forms.RadioButton optExponential;
		public System.Windows.Forms.RadioButton optGeometric;
		public System.Windows.Forms.RadioButton optLinear;
		public System.Windows.Forms.Label Label2;
		public System.Windows.Forms.Label Label1;
		public System.Windows.Forms.Button cmdHide;
		internal System.Windows.Forms.Button cmdAdd;
		internal System.Windows.Forms.Button cmdDel;
		private System.Windows.Forms.PictureBox picStrip;
		private System.Windows.Forms.GroupBox fraSelected;
		private System.Windows.Forms.Label lblSelected;
		private System.Windows.Forms.Button cmdColor;
		private System.Windows.Forms.Button cmdReverse;
		private System.Windows.Forms.NumericUpDown nudAdd;
		private System.Windows.Forms.GroupBox fraMap;
		private System.Windows.Forms.NumericUpDown nudStretch;
		private System.Windows.Forms.Button cmdStretch;
		private System.Windows.Forms.Button cmdNew;
		private System.Windows.Forms.Button cmdUndo;
		private System.Windows.Forms.Button cmdSaveAs;
		private System.Windows.Forms.DataGridViewTextBoxColumn Column1;
		private System.Windows.Forms.DataGridViewTextBoxColumn Red;
		private System.Windows.Forms.DataGridViewTextBoxColumn Green;
		private System.Windows.Forms.DataGridViewTextBoxColumn Blue;
		private System.Windows.Forms.DataGridViewTextBoxColumn Color;
	}
}