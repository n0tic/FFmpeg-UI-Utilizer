using System.Drawing;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Forms
{
    partial class Notifications
    {
        private Panel TopPanel;
        private PictureBox TopLogo;
        private Label TitleLabel;
        private Button CloseButton;
        private ListView HistoryList;
        private ColumnHeader TimeColumn;
        private ColumnHeader LevelColumn;
        private ColumnHeader SourceColumn;
        private ColumnHeader MessageColumn;
        private Panel FooterPanel;
        private Button CopySelectedButton;
        private Label StatusLabel;

        private void InitializeComponent()
        {
            this.TopPanel = new Panel();
            this.TopLogo = new PictureBox();
            this.TitleLabel = new Label();
            this.CloseButton = new Button();
            this.HistoryList = new ListView();
            this.TimeColumn = new ColumnHeader();
            this.LevelColumn = new ColumnHeader();
            this.SourceColumn = new ColumnHeader();
            this.MessageColumn = new ColumnHeader();
            this.FooterPanel = new Panel();
            this.CopySelectedButton = new Button();
            this.StatusLabel = new Label();
            this.TopPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.TopLogo)).BeginInit();
            this.FooterPanel.SuspendLayout();
            this.SuspendLayout();
            //
            // TopPanel
            //
            this.TopPanel.BackColor = Color.White;
            this.TopPanel.Controls.Add(this.TitleLabel);
            this.TopPanel.Controls.Add(this.TopLogo);
            this.TopPanel.Controls.Add(this.CloseButton);
            this.TopPanel.Dock = DockStyle.Top;
            this.TopPanel.Height = 27;
            this.TopPanel.Name = "TopPanel";
            this.TopPanel.MouseDown += this.TopPanel_MouseDown;
            //
            // TopLogo
            //
            this.TopLogo.Dock = DockStyle.Left;
            this.TopLogo.Image = global::FFmpeg_Utilizer.Properties.Resources.ffmpegUtilizerLogo;
            this.TopLogo.Name = "TopLogo";
            this.TopLogo.SizeMode = PictureBoxSizeMode.StretchImage;
            this.TopLogo.Width = 200;
            this.TopLogo.TabStop = false;
            this.TopLogo.MouseDown += this.TopPanel_MouseDown;
            //
            // TitleLabel
            //
            this.TitleLabel.Dock = DockStyle.Fill;
            this.TitleLabel.Font = new Font("Bahnschrift Condensed", 10F, FontStyle.Bold);
            this.TitleLabel.Name = "TitleLabel";
            this.TitleLabel.Padding = new Padding(6, 0, 0, 0);
            this.TitleLabel.Text = "Notifications";
            this.TitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            this.TitleLabel.MouseDown += this.TopPanel_MouseDown;
            //
            // CloseButton
            //
            this.CloseButton.AccessibleName = "Close notifications";
            this.CloseButton.BackColor = Color.White;
            this.CloseButton.Cursor = Cursors.Hand;
            this.CloseButton.DialogResult = DialogResult.Cancel;
            this.CloseButton.Dock = DockStyle.Right;
            this.CloseButton.FlatAppearance.BorderSize = 0;
            this.CloseButton.FlatStyle = FlatStyle.Flat;
            this.CloseButton.Font = new Font("Bahnschrift Condensed", 12F, FontStyle.Bold);
            this.CloseButton.Name = "CloseButton";
            this.CloseButton.Text = "X";
            this.CloseButton.Width = 26;
            this.CloseButton.Click += this.CloseButton_Click;
            //
            // HistoryList
            //
            this.HistoryList.AccessibleName = "Notification history";
            this.HistoryList.BackColor = Color.White;
            this.HistoryList.Columns.AddRange(new ColumnHeader[] {
                this.TimeColumn, this.LevelColumn, this.SourceColumn, this.MessageColumn });
            this.HistoryList.Dock = DockStyle.Fill;
            this.HistoryList.FullRowSelect = true;
            this.HistoryList.HideSelection = false;
            this.HistoryList.Name = "HistoryList";
            this.HistoryList.ShowItemToolTips = true;
            this.HistoryList.TabIndex = 0;
            this.HistoryList.View = View.Details;
            this.HistoryList.SelectedIndexChanged += this.HistoryList_SelectedIndexChanged;
            this.HistoryList.SizeChanged += this.HistoryList_SizeChanged;
            this.TimeColumn.Text = "Time";
            this.TimeColumn.Width = 80;
            this.LevelColumn.Text = "Level";
            this.LevelColumn.Width = 75;
            this.SourceColumn.Text = "Source";
            this.SourceColumn.Width = 110;
            this.MessageColumn.Text = "Message";
            this.MessageColumn.Width = 490;
            //
            // FooterPanel
            //
            this.FooterPanel.Controls.Add(this.CopySelectedButton);
            this.FooterPanel.Controls.Add(this.StatusLabel);
            this.FooterPanel.Dock = DockStyle.Bottom;
            this.FooterPanel.Height = 40;
            this.FooterPanel.Name = "FooterPanel";
            //
            // CopySelectedButton
            //
            this.CopySelectedButton.BackColor = Color.White;
            this.CopySelectedButton.Enabled = false;
            this.CopySelectedButton.FlatAppearance.BorderColor = Color.FromArgb(99, 172, 229);
            this.CopySelectedButton.FlatStyle = FlatStyle.Flat;
            this.CopySelectedButton.Font = new Font("Bahnschrift SemiBold", 9F, FontStyle.Bold);
            this.CopySelectedButton.Location = new Point(9, 7);
            this.CopySelectedButton.Name = "CopySelectedButton";
            this.CopySelectedButton.Size = new Size(108, 26);
            this.CopySelectedButton.TabIndex = 1;
            this.CopySelectedButton.Text = "Copy selected";
            this.CopySelectedButton.Click += this.CopySelectedButton_Click;
            //
            // StatusLabel
            //
            this.StatusLabel.AutoSize = true;
            this.StatusLabel.Location = new Point(127, 13);
            this.StatusLabel.Name = "StatusLabel";
            this.StatusLabel.Text = "No notifications yet.";
            //
            // Notifications
            //
            this.AutoScaleDimensions = new SizeF(7F, 16F);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.BackColor = Color.FromArgb(237, 242, 246);
            this.CancelButton = this.CloseButton;
            this.ClientSize = new Size(780, 360);
            this.Controls.Add(this.HistoryList);
            this.Controls.Add(this.FooterPanel);
            this.Controls.Add(this.TopPanel);
            this.Font = new Font("Segoe UI", 9F);
            this.ForeColor = Color.FromArgb(53, 64, 82);
            this.FormBorderStyle = FormBorderStyle.None;
            this.MinimumSize = new Size(500, 220);
            this.Name = "Notifications";
            this.Padding = new Padding(6);
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.Text = "Notifications";
            this.TopPanel.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.TopLogo)).EndInit();
            this.FooterPanel.ResumeLayout(false);
            this.FooterPanel.PerformLayout();
            this.ResumeLayout(false);
        }
    }
}
