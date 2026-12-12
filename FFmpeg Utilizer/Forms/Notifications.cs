using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Forms
{
    public partial class Notifications : Form
    {
        public Notifications()
        {
            InitializeComponent();
            ResizeRedraw = true;
        }

        internal void LoadEntries(IEnumerable<ListViewItem> entries)
        {
            HistoryList.Items.AddRange(entries.Select(CloneRow).ToArray());
            UpdateEmptyState();
        }

        internal void AddEntry(ListViewItem entry, int limit)
        {
            if (HistoryList.Items.Count == limit)
                HistoryList.Items.RemoveAt(limit - 1);
            HistoryList.Items.Insert(0, CloneRow(entry));
            UpdateEmptyState();
        }

        private static ListViewItem CloneRow(ListViewItem entry) => (ListViewItem)entry.Clone();

        private void UpdateEmptyState()
        {
            StatusLabel.Text = HistoryList.Items.Count == 0 ? "No notifications yet." : "";
        }

        private void HistoryList_SizeChanged(object sender, EventArgs e)
        {
            int fixedWidth = TimeColumn.Width + LevelColumn.Width + SourceColumn.Width;
            MessageColumn.Width = Math.Max(200, HistoryList.ClientSize.Width - fixedWidth - SystemInformation.VerticalScrollBarWidth - 4);
        }

        private void HistoryList_SelectedIndexChanged(object sender, EventArgs e) =>
            CopySelectedButton.Enabled = HistoryList.SelectedItems.Count != 0;

        private void CopySelectedButton_Click(object sender, EventArgs e)
        {
            string text = string.Join(Environment.NewLine, HistoryList.SelectedItems.Cast<ListViewItem>()
                .Select(item => string.Join("\t", item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(cell => cell.Text))));
            if (text.Length == 0) return;

            try
            {
                Clipboard.SetText(text);
                StatusLabel.Text = "Copied.";
            }
            catch (ExternalException)
            {
                StatusLabel.Text = "Clipboard unavailable. Try again.";
            }
        }

        private void TopPanel_MouseDown(object sender, MouseEventArgs e) => Core.MoveWindow(this, e);

        private void CloseButton_Click(object sender, EventArgs e) => Close();

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var border = new Pen(Color.FromArgb(25, 124, 237)))
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int nonClientHitTest = 0x84;
            const int client = 1;
            if (message.Msg != nonClientHitTest || message.Result.ToInt32() != client) return;

            const int grip = 6;
            Point cursor = PointToClient(Cursor.Position);
            int horizontal = cursor.X < grip ? -1 : cursor.X >= ClientSize.Width - grip ? 1 : 0;
            int vertical = cursor.Y < grip ? -1 : cursor.Y >= ClientSize.Height - grip ? 1 : 0;
            if (horizontal == 0 && vertical == 0) return;

            // WM_NCHITTEST resize results in top, middle, and bottom order.
            int[,] edges = { { 13, 12, 14 }, { 10, client, 11 }, { 16, 15, 17 } };
            message.Result = (IntPtr)edges[vertical + 1, horizontal + 1];
        }
    }
}
