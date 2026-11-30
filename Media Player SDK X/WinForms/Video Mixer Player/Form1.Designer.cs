namespace Video_Mixer_Player
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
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
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            videoView1 = new VisioForge.Core.UI.WinForms.VideoView();
            label1 = new System.Windows.Forms.Label();
            btAddFile = new System.Windows.Forms.Button();
            btRemoveFile = new System.Windows.Forms.Button();
            groupBoxInput = new System.Windows.Forms.GroupBox();
            btApplyRect = new System.Windows.Forms.Button();
            edInputHeight = new System.Windows.Forms.TextBox();
            labelInputHeight = new System.Windows.Forms.Label();
            edInputWidth = new System.Windows.Forms.TextBox();
            labelInputWidth = new System.Windows.Forms.Label();
            edInputY = new System.Windows.Forms.TextBox();
            labelInputY = new System.Windows.Forms.Label();
            edInputX = new System.Windows.Forms.TextBox();
            labelInputX = new System.Windows.Forms.Label();
            label3 = new System.Windows.Forms.Label();
            edHeight = new System.Windows.Forms.TextBox();
            label4 = new System.Windows.Forms.Label();
            edWidth = new System.Windows.Forms.TextBox();
            label5 = new System.Windows.Forms.Label();
            groupBox2 = new System.Windows.Forms.GroupBox();
            btStop = new System.Windows.Forms.Button();
            btPause = new System.Windows.Forms.Button();
            btResume = new System.Windows.Forms.Button();
            btStart = new System.Windows.Forms.Button();
            lbTimeline = new System.Windows.Forms.Label();
            tbTimeline = new System.Windows.Forms.TrackBar();
            tmPosition = new System.Windows.Forms.Timer(components);
            lbSourceFiles = new System.Windows.Forms.ListBox();
            groupBoxInput.SuspendLayout();
            groupBox2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)tbTimeline).BeginInit();
            SuspendLayout();
            // 
            // videoView1
            // 
            videoView1.BackColor = System.Drawing.Color.Black;
            videoView1.Location = new System.Drawing.Point(550, 20);
            videoView1.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            videoView1.Name = "videoView1";
            videoView1.Size = new System.Drawing.Size(646, 543);
            videoView1.TabIndex = 0;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new System.Drawing.Point(17, 20);
            label1.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label1.Name = "label1";
            label1.Size = new System.Drawing.Size(102, 25);
            label1.TabIndex = 1;
            label1.Text = "Source files";
            // 
            // btAddFile
            // 
            btAddFile.Location = new System.Drawing.Point(17, 187);
            btAddFile.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            btAddFile.Name = "btAddFile";
            btAddFile.Size = new System.Drawing.Size(107, 38);
            btAddFile.TabIndex = 3;
            btAddFile.Text = "Add";
            btAddFile.UseVisualStyleBackColor = true;
            btAddFile.Click += btAddFile_Click;
            // 
            // btRemoveFile
            // 
            btRemoveFile.Location = new System.Drawing.Point(133, 187);
            btRemoveFile.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            btRemoveFile.Name = "btRemoveFile";
            btRemoveFile.Size = new System.Drawing.Size(107, 38);
            btRemoveFile.TabIndex = 4;
            btRemoveFile.Text = "Remove";
            btRemoveFile.UseVisualStyleBackColor = true;
            btRemoveFile.Click += btRemoveFile_Click;
            // 
            // groupBoxInput
            // 
            groupBoxInput.Controls.Add(btApplyRect);
            groupBoxInput.Controls.Add(edInputHeight);
            groupBoxInput.Controls.Add(labelInputHeight);
            groupBoxInput.Controls.Add(edInputWidth);
            groupBoxInput.Controls.Add(labelInputWidth);
            groupBoxInput.Controls.Add(edInputY);
            groupBoxInput.Controls.Add(labelInputY);
            groupBoxInput.Controls.Add(edInputX);
            groupBoxInput.Controls.Add(labelInputX);
            groupBoxInput.Location = new System.Drawing.Point(17, 245);
            groupBoxInput.Name = "groupBoxInput";
            groupBoxInput.Size = new System.Drawing.Size(508, 200);
            groupBoxInput.TabIndex = 5;
            groupBoxInput.TabStop = false;
            groupBoxInput.Text = "Selected input";
            // 
            // labelInputX
            // 
            labelInputX.AutoSize = true;
            labelInputX.Location = new System.Drawing.Point(18, 45);
            labelInputX.Name = "labelInputX";
            labelInputX.Size = new System.Drawing.Size(21, 25);
            labelInputX.TabIndex = 0;
            labelInputX.Text = "X";
            // 
            // edInputX
            // 
            edInputX.Location = new System.Drawing.Point(90, 42);
            edInputX.Name = "edInputX";
            edInputX.Size = new System.Drawing.Size(80, 31);
            edInputX.TabIndex = 1;
            edInputX.Text = "0";
            // 
            // labelInputY
            // 
            labelInputY.AutoSize = true;
            labelInputY.Location = new System.Drawing.Point(210, 45);
            labelInputY.Name = "labelInputY";
            labelInputY.Size = new System.Drawing.Size(21, 25);
            labelInputY.TabIndex = 2;
            labelInputY.Text = "Y";
            // 
            // edInputY
            // 
            edInputY.Location = new System.Drawing.Point(280, 42);
            edInputY.Name = "edInputY";
            edInputY.Size = new System.Drawing.Size(80, 31);
            edInputY.TabIndex = 3;
            edInputY.Text = "0";
            // 
            // labelInputWidth
            // 
            labelInputWidth.AutoSize = true;
            labelInputWidth.Location = new System.Drawing.Point(18, 95);
            labelInputWidth.Name = "labelInputWidth";
            labelInputWidth.Size = new System.Drawing.Size(60, 25);
            labelInputWidth.TabIndex = 4;
            labelInputWidth.Text = "Width";
            // 
            // edInputWidth
            // 
            edInputWidth.Location = new System.Drawing.Point(90, 92);
            edInputWidth.Name = "edInputWidth";
            edInputWidth.Size = new System.Drawing.Size(80, 31);
            edInputWidth.TabIndex = 5;
            edInputWidth.Text = "640";
            // 
            // labelInputHeight
            // 
            labelInputHeight.AutoSize = true;
            labelInputHeight.Location = new System.Drawing.Point(210, 95);
            labelInputHeight.Name = "labelInputHeight";
            labelInputHeight.Size = new System.Drawing.Size(65, 25);
            labelInputHeight.TabIndex = 6;
            labelInputHeight.Text = "Height";
            // 
            // edInputHeight
            // 
            edInputHeight.Location = new System.Drawing.Point(280, 92);
            edInputHeight.Name = "edInputHeight";
            edInputHeight.Size = new System.Drawing.Size(80, 31);
            edInputHeight.TabIndex = 7;
            edInputHeight.Text = "480";
            // 
            // btApplyRect
            // 
            btApplyRect.Location = new System.Drawing.Point(18, 145);
            btApplyRect.Name = "btApplyRect";
            btApplyRect.Size = new System.Drawing.Size(160, 38);
            btApplyRect.TabIndex = 8;
            btApplyRect.Text = "Apply";
            btApplyRect.UseVisualStyleBackColor = true;
            btApplyRect.Click += btApplyRect_Click;
            // 
            // label3
            // 
            label3.AutoSize = true;
            label3.Location = new System.Drawing.Point(17, 465);
            label3.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label3.Name = "label3";
            label3.Size = new System.Drawing.Size(152, 25);
            label3.TabIndex = 49;
            label3.Text = "Output video size";
            // 
            // edHeight
            // 
            edHeight.Location = new System.Drawing.Point(297, 508);
            edHeight.Margin = new System.Windows.Forms.Padding(4, 7, 4, 7);
            edHeight.Name = "edHeight";
            edHeight.Size = new System.Drawing.Size(71, 31);
            edHeight.TabIndex = 53;
            edHeight.Text = "1080";
            // 
            // label4
            // 
            label4.AutoSize = true;
            label4.Location = new System.Drawing.Point(226, 515);
            label4.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label4.Name = "label4";
            label4.Size = new System.Drawing.Size(65, 25);
            label4.TabIndex = 52;
            label4.Text = "Height";
            // 
            // edWidth
            // 
            edWidth.Location = new System.Drawing.Point(107, 508);
            edWidth.Margin = new System.Windows.Forms.Padding(4, 7, 4, 7);
            edWidth.Name = "edWidth";
            edWidth.Size = new System.Drawing.Size(71, 31);
            edWidth.TabIndex = 51;
            edWidth.Text = "1920";
            // 
            // label5
            // 
            label5.AutoSize = true;
            label5.Location = new System.Drawing.Point(17, 515);
            label5.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label5.Name = "label5";
            label5.Size = new System.Drawing.Size(60, 25);
            label5.TabIndex = 50;
            label5.Text = "Width";
            // 
            // groupBox2
            // 
            groupBox2.Controls.Add(btStop);
            groupBox2.Controls.Add(btPause);
            groupBox2.Controls.Add(btResume);
            groupBox2.Controls.Add(btStart);
            groupBox2.Controls.Add(lbTimeline);
            groupBox2.Controls.Add(tbTimeline);
            groupBox2.Location = new System.Drawing.Point(550, 575);
            groupBox2.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            groupBox2.Name = "groupBox2";
            groupBox2.Padding = new System.Windows.Forms.Padding(6, 7, 6, 7);
            groupBox2.Size = new System.Drawing.Size(646, 173);
            groupBox2.TabIndex = 54;
            groupBox2.TabStop = false;
            groupBox2.Text = "Controls";
            // 
            // btStop
            // 
            btStop.Enabled = false;
            btStop.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Bold);
            btStop.Location = new System.Drawing.Point(300, 113);
            btStop.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            btStop.Name = "btStop";
            btStop.Size = new System.Drawing.Size(76, 43);
            btStop.TabIndex = 7;
            btStop.Text = "Stop";
            btStop.UseVisualStyleBackColor = true;
            btStop.Click += btStop_Click;
            // 
            // btPause
            // 
            btPause.Enabled = false;
            btPause.Location = new System.Drawing.Point(204, 113);
            btPause.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            btPause.Name = "btPause";
            btPause.Size = new System.Drawing.Size(86, 43);
            btPause.TabIndex = 6;
            btPause.Text = "Pause";
            btPause.UseVisualStyleBackColor = true;
            btPause.Click += btPause_Click;
            // 
            // btResume
            // 
            btResume.Enabled = false;
            btResume.Location = new System.Drawing.Point(91, 113);
            btResume.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            btResume.Name = "btResume";
            btResume.Size = new System.Drawing.Size(103, 43);
            btResume.TabIndex = 5;
            btResume.Text = "Resume";
            btResume.UseVisualStyleBackColor = true;
            btResume.Click += btResume_Click;
            // 
            // btStart
            // 
            btStart.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25F, System.Drawing.FontStyle.Bold);
            btStart.Location = new System.Drawing.Point(10, 113);
            btStart.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            btStart.Name = "btStart";
            btStart.Size = new System.Drawing.Size(71, 43);
            btStart.TabIndex = 4;
            btStart.Text = "Start";
            btStart.UseVisualStyleBackColor = true;
            btStart.Click += btStart_Click;
            // 
            // lbTimeline
            // 
            lbTimeline.AutoSize = true;
            lbTimeline.Location = new System.Drawing.Point(477, 57);
            lbTimeline.Margin = new System.Windows.Forms.Padding(6, 0, 6, 0);
            lbTimeline.Name = "lbTimeline";
            lbTimeline.Size = new System.Drawing.Size(155, 25);
            lbTimeline.TabIndex = 1;
            lbTimeline.Text = "00:00:00/00:00:00";
            // 
            // tbTimeline
            // 
            tbTimeline.Location = new System.Drawing.Point(10, 37);
            tbTimeline.Margin = new System.Windows.Forms.Padding(6, 7, 6, 7);
            tbTimeline.Maximum = 100;
            tbTimeline.Name = "tbTimeline";
            tbTimeline.Size = new System.Drawing.Size(456, 69);
            tbTimeline.TabIndex = 0;
            tbTimeline.Scroll += tbTimeline_Scroll;
            tbTimeline.MouseDown += tbTimeline_MouseDown;
            tbTimeline.MouseUp += tbTimeline_MouseUp;
            // 
            // tmPosition
            // 
            tmPosition.Interval = 500;
            tmPosition.Tick += tmPosition_Tick;
            // 
            // lbSourceFiles
            // 
            lbSourceFiles.FormattingEnabled = true;
            lbSourceFiles.ItemHeight = 25;
            lbSourceFiles.Location = new System.Drawing.Point(17, 50);
            lbSourceFiles.Name = "lbSourceFiles";
            lbSourceFiles.Size = new System.Drawing.Size(508, 129);
            lbSourceFiles.TabIndex = 55;
            lbSourceFiles.SelectedIndexChanged += lbSourceFiles_SelectedIndexChanged;
            // 
            // Form1
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(10F, 25F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(1213, 787);
            Controls.Add(lbSourceFiles);
            Controls.Add(groupBox2);
            Controls.Add(edHeight);
            Controls.Add(label4);
            Controls.Add(edWidth);
            Controls.Add(label5);
            Controls.Add(label3);
            Controls.Add(groupBoxInput);
            Controls.Add(btRemoveFile);
            Controls.Add(btAddFile);
            Controls.Add(label1);
            Controls.Add(videoView1);
            Icon = (System.Drawing.Icon)resources.GetObject("$this.Icon");
            Name = "Form1";
            Text = "Media Player SDK .Net (Cross-platform) - Video Mixer Demo";
            FormClosing += Form1_FormClosing;
            Load += Form1_Load;
            groupBoxInput.ResumeLayout(false);
            groupBoxInput.PerformLayout();
            groupBox2.ResumeLayout(false);
            groupBox2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)tbTimeline).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private VisioForge.Core.UI.WinForms.VideoView videoView1;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Button btAddFile;
        private System.Windows.Forms.Button btRemoveFile;
        private System.Windows.Forms.GroupBox groupBoxInput;
        private System.Windows.Forms.Button btApplyRect;
        private System.Windows.Forms.TextBox edInputHeight;
        private System.Windows.Forms.Label labelInputHeight;
        private System.Windows.Forms.TextBox edInputWidth;
        private System.Windows.Forms.Label labelInputWidth;
        private System.Windows.Forms.TextBox edInputY;
        private System.Windows.Forms.Label labelInputY;
        private System.Windows.Forms.TextBox edInputX;
        private System.Windows.Forms.Label labelInputX;
        private System.Windows.Forms.Label label3;
        private System.Windows.Forms.TextBox edHeight;
        private System.Windows.Forms.Label label4;
        private System.Windows.Forms.TextBox edWidth;
        private System.Windows.Forms.Label label5;
        private System.Windows.Forms.GroupBox groupBox2;
        private System.Windows.Forms.Button btStop;
        private System.Windows.Forms.Button btPause;
        private System.Windows.Forms.Button btResume;
        private System.Windows.Forms.Button btStart;
        private System.Windows.Forms.Label lbTimeline;
        private System.Windows.Forms.TrackBar tbTimeline;
        private System.Windows.Forms.Timer tmPosition;
        private System.Windows.Forms.ListBox lbSourceFiles;
    }
}
