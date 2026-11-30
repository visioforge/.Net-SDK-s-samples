using System;
using System.Windows.Forms;

namespace Video_Mixer_Player
{
    /// <summary>
    /// Dialog to pick a file and its initial mixer rectangle (X, Y, width, height).
    /// </summary>
    public class AddFileForm : Form
    {
        private TextBox edFile;
        private TextBox edX;
        private TextBox edY;
        private TextBox edWidth;
        private TextBox edHeight;
        private Button btBrowse;
        private Button btOK;
        private Button btCancel;

        /// <summary>
        /// Gets the selected file path.
        /// </summary>
        public string FileName { get; private set; }

        /// <summary>
        /// Gets the initial mixer rectangle as left, top, right, bottom.
        /// </summary>
        public VisioForge.Core.Types.Rect Rectangle { get; private set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="AddFileForm"/> class.
        /// </summary>
        /// <param name="defaultX">Default X.</param>
        /// <param name="defaultY">Default Y.</param>
        /// <param name="defaultWidth">Default width.</param>
        /// <param name="defaultHeight">Default height.</param>
        public AddFileForm(int defaultX, int defaultY, int defaultWidth, int defaultHeight)
        {
            InitializeComponent();
            edX.Text = defaultX.ToString();
            edY.Text = defaultY.ToString();
            edWidth.Text = defaultWidth.ToString();
            edHeight.Text = defaultHeight.ToString();
        }

        private void InitializeComponent()
        {
            var labelFile = new Label();
            edFile = new TextBox();
            btBrowse = new Button();
            var labelX = new Label();
            edX = new TextBox();
            var labelY = new Label();
            edY = new TextBox();
            var labelWidth = new Label();
            edWidth = new TextBox();
            var labelHeight = new Label();
            edHeight = new TextBox();
            btOK = new Button();
            btCancel = new Button();
            SuspendLayout();

            labelFile.AutoSize = true;
            labelFile.Location = new System.Drawing.Point(14, 18);
            labelFile.Text = "File";

            edFile.Location = new System.Drawing.Point(14, 46);
            edFile.Size = new System.Drawing.Size(430, 31);

            btBrowse.Location = new System.Drawing.Point(454, 44);
            btBrowse.Size = new System.Drawing.Size(107, 38);
            btBrowse.Text = "Browse";
            btBrowse.UseVisualStyleBackColor = true;
            btBrowse.Click += btBrowse_Click;

            labelX.AutoSize = true;
            labelX.Location = new System.Drawing.Point(14, 100);
            labelX.Text = "X";
            edX.Location = new System.Drawing.Point(54, 97);
            edX.Size = new System.Drawing.Size(80, 31);

            labelY.AutoSize = true;
            labelY.Location = new System.Drawing.Point(160, 100);
            labelY.Text = "Y";
            edY.Location = new System.Drawing.Point(194, 97);
            edY.Size = new System.Drawing.Size(80, 31);

            labelWidth.AutoSize = true;
            labelWidth.Location = new System.Drawing.Point(14, 150);
            labelWidth.Text = "Width";
            edWidth.Location = new System.Drawing.Point(80, 147);
            edWidth.Size = new System.Drawing.Size(80, 31);

            labelHeight.AutoSize = true;
            labelHeight.Location = new System.Drawing.Point(180, 150);
            labelHeight.Text = "Height";
            edHeight.Location = new System.Drawing.Point(250, 147);
            edHeight.Size = new System.Drawing.Size(80, 31);

            btOK.Location = new System.Drawing.Point(334, 210);
            btOK.Size = new System.Drawing.Size(107, 38);
            btOK.Text = "OK";
            btOK.Click += btOK_Click;

            btCancel.DialogResult = DialogResult.Cancel;
            btCancel.Location = new System.Drawing.Point(454, 210);
            btCancel.Size = new System.Drawing.Size(107, 38);
            btCancel.Text = "Cancel";

            AcceptButton = btOK;
            CancelButton = btCancel;
            AutoScaleDimensions = new System.Drawing.SizeF(10F, 25F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(584, 268);
            Controls.Add(labelFile);
            Controls.Add(edFile);
            Controls.Add(btBrowse);
            Controls.Add(labelX);
            Controls.Add(edX);
            Controls.Add(labelY);
            Controls.Add(edY);
            Controls.Add(labelWidth);
            Controls.Add(edWidth);
            Controls.Add(labelHeight);
            Controls.Add(edHeight);
            Controls.Add(btOK);
            Controls.Add(btCancel);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "AddFileForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Add input file";
            ResumeLayout(false);
            PerformLayout();
        }

        private void btBrowse_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    edFile.Text = dialog.FileName;
                }
            }
        }

        private void btOK_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(edFile.Text))
            {
                MessageBox.Show(this, "Choose a file.");
                return;
            }

            if (!int.TryParse(edX.Text, out int x) ||
                !int.TryParse(edY.Text, out int y) ||
                !int.TryParse(edWidth.Text, out int width) ||
                !int.TryParse(edHeight.Text, out int height) ||
                width <= 0 ||
                height <= 0)
            {
                MessageBox.Show(this, "Enter X, Y, width and height as numbers. Width and height must be greater than 0.");
                return;
            }

            FileName = edFile.Text;
            Rectangle = new VisioForge.Core.Types.Rect(x, y, x + width, y + height);
            DialogResult = DialogResult.OK;
        }
    }
}
