using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // Shown when the downloaded setup is opened: install or update, nothing else.
    public class InstallForm : Form
    {
        readonly CheckBox chkStartup;
        readonly Button btnInstall;
        readonly Label lblResult;
        readonly TextBox txtDir;
        public bool Installed;

        public InstallForm()
        {
            Look.Setup(this, AppInfo.Name + " Setup", 520, 300);
            string have = Installer.InstalledVersion;
            bool update = Installer.IsInstalled;
            bool same = update && have == AppInfo.Version && Installer.IsSameBuild;
            int y = 18;
            Look.Text(this, same ? "Goldsmith Helper is installed" : update ? "Update Goldsmith Helper" : "Install Goldsmith Helper", 20, y, 480, Look.Title);
            y += 36;
            string intro = "Goldsmith Helper runs quietly in your system tray. Every half hour it downloads fresh World of Warcraft Forever auction prices from the shared Goldsmith market feed and gives the Goldsmith addon prices, price history and sales estimates. No account or key needed.";
            if (BundledAddon.Available) intro += " It also includes the Goldsmith addon " + BundledAddon.Version + ", which you can install in the next step.";
            var l = Look.Text(this, intro, 20, y, 480);
            y += l.Height + 12;
            if (update)
            {
                string where = same ? "Version " + AppInfo.Version + " is already installed in " + Paths.InstallDir + ". Open starts it; Reinstall repairs it and keeps your settings."
                    : "Installed version: " + (have ?? "unknown") + ", in " + Paths.InstallDir + ". This updates it to " + AppInfo.Version + " and keeps your settings. To move it, uninstall it first.";
                l = Look.Text(this, where, 20, y, 480, null, Look.Muted);
                y += l.Height + 12;
            }
            else
            {
                Look.Text(this, "Install to", 20, y, 480, Look.Bold);
                y += 22;
                txtDir = new TextBox { Left = 20, Top = y, Width = 372, Font = Look.Body, Text = Paths.DefaultInstallDir };
                Controls.Add(txtDir);
                var btnBrowse = Look.Button(this, "Browse...", 400, y - 2, 100);
                btnBrowse.Click += (s, e) => BrowseDir();
                y += 30;
                l = Look.Text(this, "Installs for your Windows account only, so pick a folder you own (not Program Files). Settings and price history stay in your Windows profile either way.", 20, y, 480, null, Look.Muted);
                y += l.Height + 12;
            }
            chkStartup = new CheckBox { Text = "Start Goldsmith Helper when I sign in to Windows (recommended)", Left = 20, Top = y, Width = 480, Checked = !update || Installer.StartsWithWindows, Font = Look.Body };
            Controls.Add(chkStartup);
            y += 32;
            lblResult = Look.Text(this, "", 20, y, 480);
            lblResult.Height = 52;
            y += 58;
            if (same)
            {
                var btnOpen = Look.Button(this, "Open", 192, y, 100);
                btnOpen.Click += (s, e) => { Installed = true; Close(); };
                AcceptButton = btnOpen;
            }
            btnInstall = Look.Button(this, same ? "Reinstall" : update ? "Update" : "Install", 300, y, 100);
            var btnCancel = Look.Button(this, "Cancel", 408, y, 92);
            btnInstall.Click += (s, e) => DoInstall();
            btnCancel.Click += (s, e) => Close();
            if (!same) AcceptButton = btnInstall;
            CancelButton = btnCancel;
            ClientSize = new Size(520, y + 44);
        }

        void BrowseDir()
        {
            using (var d = new FolderBrowserDialog { Description = "Choose where to install Goldsmith Helper. It makes its own Goldsmith Helper folder there.", ShowNewFolderButton = true })
            {
                string cur = txtDir.Text.Trim();
                while (cur != "" && !Directory.Exists(cur)) cur = Path.GetDirectoryName(cur) ?? "";
                if (cur != "") d.SelectedPath = cur;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { txtDir.Text = Installer.ChooseFolder(d.SelectedPath); }
                catch (Exception ex) { Look.Say(lblResult, ex.Message, Look.Bad); }
            }
        }

        void DoInstall()
        {
            btnInstall.Enabled = false;
            UseWaitCursor = true;
            try
            {
                if (txtDir != null)
                {
                    string dir = Installer.ChooseFolder(txtDir.Text);
                    txtDir.Text = dir;
                    Installer.CheckWritable(dir);
                    Paths.InstallDir = dir;
                }
                Installer.Install(chkStartup.Checked);
                Installed = true;
                Close();
            }
            catch (Exception ex)
            {
                Look.Say(lblResult, "Install didn't finish: " + ex.Message, Look.Bad);
                btnInstall.Enabled = true;
            }
            finally { UseWaitCursor = false; }
        }
    }
}
