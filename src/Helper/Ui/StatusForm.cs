using System;
using System.Drawing;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // What the helper did lately, with the log, for when something looks off.
    public class StatusForm : Form
    {
        readonly TrayApp app;
        readonly Label lblSummary;
        readonly TextBox txtLog;
        readonly Button btnUpdate;

        public StatusForm(TrayApp app)
        {
            this.app = app;
            Look.Setup(this, AppInfo.Name, 640, 460);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = new Size(480, 340);
            Look.Text(this, "Goldsmith Helper " + AppInfo.Version, 16, 12, 600, Look.Title);
            lblSummary = new Label { Left = 16, Top = 44, Width = 608, Height = 96, Font = Look.Body, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(lblSummary);
            txtLog = new TextBox
            {
                Left = 16, Top = 146, Width = 608, Height = 254, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9f), BackColor = SystemColors.Window, WordWrap = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            Controls.Add(txtLog);
            btnUpdate = Look.Button(this, "Update now", 16, 414, 110);
            var btnSettings = Look.Button(this, "Settings...", 134, 414, 100);
            var btnFolder = Look.Button(this, "Open log folder", 242, 414, 120);
            var btnClose = Look.Button(this, "Close", 544, 414, 80);
            foreach (var b in new[] { btnUpdate, btnSettings, btnFolder }) b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnUpdate.Click += (s, e) => app.UpdateNow(true);
            btnSettings.Click += (s, e) => app.ShowSettings();
            btnFolder.Click += (s, e) => Installer.OpenFolder(Paths.DataRoot);
            btnClose.Click += (s, e) => Close();
            CancelButton = btnClose;

            // Log lines can be written from any thread.
            Action<string> onLog = msg => { try { if (IsHandleCreated) BeginInvoke((Action)RefreshView); } catch { } };
            Log.Written += onLog;
            FormClosed += (s, e) => Log.Written -= onLog;
            Shown += (s, e) => RefreshView();
        }

        public void RefreshView()
        {
            lblSummary.Text = app.SummaryText();
            btnUpdate.Enabled = !app.Busy;
            txtLog.Text = string.Join(Environment.NewLine, Log.Tail(200));
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.ScrollToCaret();
        }
    }
}
