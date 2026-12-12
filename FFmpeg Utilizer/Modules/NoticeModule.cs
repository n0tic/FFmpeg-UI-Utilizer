using System;
using System.Collections.Generic;
using System.Drawing;
using FFmpeg_Utilizer.Forms;
using System.Media;
using System.Windows.Forms;

namespace FFmpeg_Utilizer.Modules
{
    public class NoticeModule
    {
        private const int HistoryLimit = 200;
        private readonly Main main;
        private readonly ToolTip toolTip;
        private readonly Control bell;
        private readonly Color bellBackground;
        private readonly Timer timer = new Timer { Interval = 10000 };
        private readonly LinkedList<ListViewItem> history = new LinkedList<ListViewItem>();
        private Notifications historyWindow;
        private bool unread;

        public enum TypeNotice
        {
            Warning = 0,
            Info = 2,
            Error = 4,
            Success = 6,
        }

        private readonly Color[] colors =
        {
            Color.FromArgb(230, 165, 109), Color.FromArgb(255, 184, 120),
            Color.FromArgb(15, 188, 249), Color.FromArgb(75, 207, 250),
            Color.FromArgb(235, 59, 90), Color.FromArgb(252, 92, 101),
            Color.FromArgb(32, 191, 107), Color.FromArgb(38, 222, 129)
        };

        public NoticeModule(Main main, Control bell, ToolTip toolTip)
        {
            this.main = main;
            this.toolTip = toolTip;
            this.bell = bell;
            bellBackground = bell.BackColor;
            bell.Paint += (sender, args) =>
            {
                if (unread)
                    args.Graphics.FillEllipse(Brushes.MidnightBlue, bell.Width - 9, 3, 6, 6);
            };
            UpdateBell(false);
            timer.Tick += (sender, args) => CloseNotice();
            main.Disposed += (sender, args) => timer.Dispose();
        }

        public void SetNotice(string noticeText, TypeNotice nType, bool silent = false)
        {
            OnUiThread(() =>
            {
                AddEntry("Application", noticeText, nType);
                main.PixelTopNotice.BackColor = colors[(int)nType];
                main.NoticePanel.BackColor = colors[(int)nType + 1];
                main.NoticeTextLabel.BackColor = colors[(int)nType + 1];
                main.NoticeCloseButton.BackColor = colors[(int)nType + 1];
                main.NoticeTextLabel.Text = noticeText;
                main.NoticePanel.Enabled = true;
                main.NoticePanel.Visible = true;
                timer.Stop();
                timer.Start();

                if (!silent && (nType == TypeNotice.Warning || nType == TypeNotice.Error))
                    SystemSounds.Hand.Play();
            });
        }

        public void Log(string source, string message, TypeNotice type = TypeNotice.Info) =>
            OnUiThread(() => AddEntry(source, message, type));

        public void CloseNotice()
        {
            timer.Stop();
            main.NoticePanel.Visible = false;
            main.NoticePanel.Enabled = false;
        }

        private void OnUiThread(Action action)
        {
            if (main.IsDisposed || main.Disposing) return;
            if (!main.InvokeRequired)
            {
                action();
                return;
            }

            try
            {
                main.BeginInvoke(new Action(() =>
                {
                    if (!main.IsDisposed && !main.Disposing) action();
                }));
            }
            catch (InvalidOperationException) when (!main.IsHandleCreated || main.IsDisposed) { }
        }

        private void AddEntry(string source, string message, TypeNotice type)
        {
            var entry = new ListViewItem(new[] { DateTime.Now.ToString("HH:mm:ss"), type.ToString(), source, message })
            {
                BackColor = colors[(int)type + 1],
                ForeColor = Color.FromArgb(53, 64, 82),
                ToolTipText = message
            };
            history.AddFirst(entry);
            if (history.Count > HistoryLimit) history.RemoveLast();
            historyWindow?.AddEntry(entry, HistoryLimit);
            if (historyWindow == null || !historyWindow.ContainsFocus) UpdateBell(true);
        }

        private void UpdateBell(bool hasUnread)
        {
            unread = hasUnread;
            bell.BackColor = unread ? colors[(int)TypeNotice.Info + 1] : bellBackground;
            bell.AccessibleDescription = unread ? "Unread notifications" : "Open notification history";
            toolTip.SetToolTip(bell, unread ? "Notifications (unread)" : "Notifications");
            bell.Invalidate();
        }

        public void ShowHistory()
        {
            if (historyWindow != null)
            {
                if (historyWindow.WindowState == FormWindowState.Minimized)
                    historyWindow.WindowState = FormWindowState.Normal;
                historyWindow.Activate();
                return;
            }

            historyWindow = new Notifications();
            historyWindow.LoadEntries(history);
            historyWindow.Activated += (sender, args) => UpdateBell(false);
            historyWindow.FormClosed += (sender, args) => historyWindow = null;
            historyWindow.Show(main);
        }
    }
}
