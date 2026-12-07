// Goldsmith Helper: the windows. Installer, settings, status and the tray icon.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // Small helpers so every window looks the same.
    static class Look
    {
        public static readonly Font Body = new Font("Segoe UI", 9f);
        public static readonly Font Bold = new Font("Segoe UI", 9f, FontStyle.Bold);
        public static readonly Font Title = new Font("Segoe UI", 13f, FontStyle.Bold);
        public static readonly Color Muted = Color.FromArgb(96, 96, 96);
        public static readonly Color Good = Color.FromArgb(0, 122, 51);
        public static readonly Color Bad = Color.FromArgb(178, 34, 34);

        static Icon icon;
        public static Icon AppIcon
        {
            get
            {
                if (icon == null)
                {
                    try { icon = Icon.ExtractAssociatedIcon(Installer.RunningExe); } catch { }
                    if (icon == null) icon = SystemIcons.Application;
                }
                return icon;
            }
        }

        public static void Setup(Form f, string title, int w, int h)
        {
            f.Text = title;
            f.Font = Body;
            f.AutoScaleDimensions = new SizeF(96f, 96f);
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.ClientSize = new Size(w, h);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.MinimizeBox = true;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Icon = AppIcon;
            f.ShowInTaskbar = true;
        }

        public static Label Text(Control parent, string text, int x, int y, int w, Font font = null, Color? color = null)
        {
            var l = new Label { Text = text, Left = x, Top = y, Width = w, AutoSize = false, Font = font ?? Body };
            if (color.HasValue) l.ForeColor = color.Value;
            using (var g = parent.CreateGraphics())
            {
                var sz = g.MeasureString(text, l.Font, w);
                l.Height = (int)Math.Ceiling(sz.Height) + 2;
            }
            parent.Controls.Add(l);
            return l;
        }

        public static LinkLabel Link(Control parent, string text, string url, int x, int y)
        {
            var l = new LinkLabel { Text = text, Left = x, Top = y, AutoSize = true, Font = Body };
            l.LinkClicked += (s, e) => Installer.OpenUrl(url);
            parent.Controls.Add(l);
            return l;
        }

        public static Button Button(Control parent, string text, int x, int y, int w = 100)
        {
            var b = new Button { Text = text, Left = x, Top = y, Width = w, Height = 28, Font = Body };
            parent.Controls.Add(b);
            return b;
        }

        public static void Wrap(Label l, string text)
        {
            l.Text = text;
            using (var g = l.CreateGraphics())
                l.Height = (int)Math.Ceiling(g.MeasureString(text, l.Font, l.Width).Height) + 2;
        }
    }

    // Shown when the downloaded file is opened: install or update, nothing else.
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
                catch (Exception ex) { ShowError(ex.Message); }
            }
        }

        void ShowError(string msg)
        {
            lblResult.ForeColor = Look.Bad;
            Look.Wrap(lblResult, msg);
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
                ShowError("Install didn't finish: " + ex.Message);
                btnInstall.Enabled = true;
            }
            finally { UseWaitCursor = false; }
        }
    }

    // First run and later changes: game folder, Blizzard key, auction house, Undermine, options.
    public class SettingsForm : Form
    {
        readonly Config cfg = new Config();
        readonly TextBox txtFolder, txtClientId, txtSecret, txtUndermine;
        readonly Label lblFolder, lblTest, lblStatus;
        readonly CheckBox chkAddon, chkAlerts, chkStartup, chkForgetUm;
        readonly ComboBox cmbRegion, cmbHouse;
        readonly NumericUpDown numMinutes;
        readonly Button btnSave, btnTest;
        readonly RadioButton rbFeed, rbOwn;
        readonly Panel own;
        int ruleset;
        public bool Saved;

        public SettingsForm()
        {
            bool first = !cfg.IsSetUp;
            Look.Setup(this, AppInfo.Name + (first ? " Setup" : " Settings"), 600, 700);
            ruleset = cfg.Ruleset;
            int x = 20, w = 540, y = 16;
            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var foot = new Panel { Dock = DockStyle.Bottom, Height = 52 };
            Controls.Add(body);
            Controls.Add(foot);

            Look.Text(body, first ? "Set up Goldsmith Helper" : "Goldsmith Helper settings", x, y, w, Look.Title);
            y += 34;
            if (first)
            {
                var intro = Look.Text(body, "Two things are needed: where World of Warcraft is, and which auction house you use. Prices come from the shared Goldsmith market feed, so no key is needed.", x, y, w, null, Look.Muted);
                y += intro.Height + 8;
            }

            // 1. Game folder
            Look.Text(body, "1. World of Warcraft Forever AddOns folder", x, y, w, Look.Bold);
            y += 22;
            txtFolder = new TextBox { Left = x, Top = y, Width = w - 110, Font = Look.Body };
            body.Controls.Add(txtFolder);
            var btnBrowse = Look.Button(body, "Browse...", x + w - 100, y - 2, 100);
            btnBrowse.Click += (s, e) => Browse();
            y += 30;
            lblFolder = Look.Text(body, "", x, y, w);
            lblFolder.Height = 34;
            lblFolder.AutoEllipsis = true;
            y += 36;
            chkAddon = new CheckBox { Left = x, Top = y, Width = w, Font = Look.Body, Visible = BundledAddon.Available };
            body.Controls.Add(chkAddon);
            y += 32;
            txtFolder.TextChanged += OnFolderChanged;

            // 2. Auction house
            Look.Text(body, "2. Your auction house", x, y, w, Look.Bold);
            y += 22;
            cmbRegion = new ComboBox { Left = x, Top = y, Width = 64, DropDownStyle = ComboBoxStyle.DropDownList, Font = Look.Body };
            cmbRegion.Items.AddRange(new object[] { "us", "eu", "kr", "tw" });
            cmbRegion.SelectedItem = cmbRegion.Items.Contains(cfg.Region) ? cfg.Region : "us";
            body.Controls.Add(cmbRegion);
            cmbHouse = new ComboBox { Left = x + 72, Top = y, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Font = Look.Body };
            body.Controls.Add(cmbHouse);
            FillHouses(Houses.Default());
            Look.Text(body, "Region, then faction and game mode.", x + 324, y + 3, w - 324, null, Look.Muted);
            y += 40;

            // 3. Where prices come from
            Look.Text(body, "3. Market data", x, y, w, Look.Bold);
            y += 22;
            rbFeed = new RadioButton { Text = "Shared Goldsmith market feed (recommended, no key needed)", Left = x, Top = y, Width = w, Font = Look.Body, Checked = cfg.UsesFeed };
            body.Controls.Add(rbFeed);
            y += 24;
            rbOwn = new RadioButton { Text = "My own Blizzard API key (advanced)", Left = x, Top = y, Width = w, Font = Look.Body, Checked = !cfg.UsesFeed };
            body.Controls.Add(rbOwn);
            y += 28;

            own = new Panel { Left = x + 18, Top = y, Width = w - 18 };
            body.Controls.Add(own);
            int ow = w - 18, oy = 0;
            var how = Look.Text(own, "Reads your auction house straight from Blizzard and adds optional Undermine history. Sign in at the Blizzard developer site, choose Create Client, give it any name, leave the redirect box empty, then copy the Client ID and Client Secret here. Your keys stay on this PC, encrypted for your Windows account.", 0, oy, ow, null, Look.Muted);
            oy += how.Height + 2;
            Look.Link(own, "Open develop.battle.net/access/clients", "https://develop.battle.net/access/clients", 0, oy);
            oy += 26;
            Look.Text(own, "Client ID", 0, oy + 3, 90);
            txtClientId = new TextBox { Left = 100, Top = oy, Width = ow - 100, Font = Look.Body, Text = cfg.ClientId };
            own.Controls.Add(txtClientId);
            oy += 30;
            Look.Text(own, "Client Secret", 0, oy + 3, 95);
            txtSecret = new TextBox { Left = 100, Top = oy, Width = ow - 100, Font = Look.Body, UseSystemPasswordChar = true };
            own.Controls.Add(txtSecret);
            oy += 26;
            if (cfg.HasSecret) Look.Text(own, "A secret is saved. Leave this empty to keep it.", 100, oy, ow - 100, null, Look.Muted);
            oy += 22;
            btnTest = Look.Button(own, "Test key", 100, oy, 100);
            btnTest.Click += (s, e) => TestKey(false);
            lblTest = Look.Text(own, "", 210, oy + 5, ow - 210);
            oy += 40;
            Look.Text(own, "Undermine Exchange key (optional)", 0, oy, ow, Look.Bold);
            oy += 22;
            var um = Look.Text(own, "Fills in price history from before the helper started. Sign in with Patreon (the free tier is enough) and copy your API key.", 0, oy, ow, null, Look.Muted);
            oy += um.Height + 2;
            Look.Link(own, "Open undermine.exchange", "https://undermine.exchange", 0, oy);
            oy += 26;
            txtUndermine = new TextBox { Left = 0, Top = oy, Width = ow, Font = Look.Body, UseSystemPasswordChar = true };
            own.Controls.Add(txtUndermine);
            oy += 28;
            chkForgetUm = new CheckBox { Text = "A key is saved. Leave the box empty to keep it, or tick this to remove it.", Left = 0, Top = oy, Width = ow, Font = Look.Body, Visible = cfg.HasUndermine };
            own.Controls.Add(chkForgetUm);
            oy += cfg.HasUndermine ? 30 : 4;
            own.Height = oy;
            y += oy + 12;
            rbFeed.CheckedChanged += (s, e) => SourceChanged();
            SourceChanged();

            // 4. Options
            Look.Text(body, "4. Options", x, y, w, Look.Bold);
            y += 22;
            chkAlerts = new CheckBox { Text = "Show desktop alerts for deals and price spikes on items Goldsmith tracks", Left = x, Top = y, Width = w, Checked = cfg.Alerts, Font = Look.Body };
            body.Controls.Add(chkAlerts);
            y += 26;
            chkStartup = new CheckBox { Text = "Start Goldsmith Helper when I sign in to Windows", Left = x, Top = y, Width = w, Checked = !Installer.IsInstalledCopy || Installer.StartsWithWindows || first, Font = Look.Body };
            chkStartup.Enabled = Installer.IsInstalledCopy;
            body.Controls.Add(chkStartup);
            y += 28;
            Look.Text(body, "Update every", x, y + 3, 90);
            numMinutes = new NumericUpDown { Left = x + 95, Top = y, Width = 60, Minimum = 15, Maximum = 240, Increment = 15, Value = Math.Min(240, cfg.Minutes), Font = Look.Body };
            body.Controls.Add(numMinutes);
            Look.Text(body, "minutes. Blizzard usually refreshes auction data about once an hour.", x + 162, y + 3, w - 162, null, Look.Muted);

            y += 40;
            lblStatus = Look.Text(foot, "", x, 16, 350);
            btnSave = Look.Button(foot, first ? "Save and start" : "Save", 380, 12, 110);
            var btnCancel = Look.Button(foot, "Cancel", 498, 12, 82);
            btnSave.Click += (s, e) => TestKey(true);
            btnCancel.Click += (s, e) => Close();
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            // Fits the screen; the settings scroll if the screen is short.
            float scale = 1f;
            using (var g = CreateGraphics()) scale = g.DpiY / 96f;
            int room = (int)(Screen.PrimaryScreen.WorkingArea.Height / scale) - 70;
            ClientSize = new Size(600, Math.Min(y + foot.Height, room));

            string folder = cfg.AddOns;
            if (folder == "")
            {
                var found = Game.FindAddOnsFolders();
                if (found.Count > 0) folder = found[0];
            }
            txtFolder.Text = folder;
            CheckFolder();
        }

        void SourceChanged()
        {
            own.Enabled = rbOwn.Checked;
            lblTest.Text = "";
        }

        void FillHouses(List<House> houses)
        {
            int want = cmbHouse.SelectedItem is House ? ((House)cmbHouse.SelectedItem).Id : cfg.House;
            if (want <= 0)
            {
                string faction = "";
                try { faction = Game.ReadGoldsmithSave(Game.NormalizeAddOns(txtFolder == null ? "" : txtFolder.Text) ?? "").Faction; } catch { }
                want = faction == "Horde" ? 114 : 111;
            }
            cmbHouse.Items.Clear();
            foreach (var h in houses) cmbHouse.Items.Add(h);
            foreach (House h in cmbHouse.Items) if (h.Id == want) cmbHouse.SelectedItem = h;
            if (cmbHouse.SelectedIndex < 0 && cmbHouse.Items.Count > 0) cmbHouse.SelectedIndex = 0;
        }

        void Browse()
        {
            using (var d = new FolderBrowserDialog { Description = "Choose your World of Warcraft folder, its _forever_ folder, or the AddOns folder inside it.", ShowNewFolderButton = false })
            {
                if (Directory.Exists(txtFolder.Text)) d.SelectedPath = txtFolder.Text;
                if (d.ShowDialog(this) == DialogResult.OK) txtFolder.Text = d.SelectedPath;
            }
        }

        string AddOns { get { return Game.NormalizeAddOns(txtFolder.Text); } }

        void CheckFolder()
        {
            string a = AddOns;
            if (a == null)
            {
                lblFolder.ForeColor = Look.Bad;
                lblFolder.Text = (txtFolder.Text.Trim() == "" ? "Couldn't find the game. Choose its folder with Browse." : "No AddOns folder found there.");
                chkAddon.Enabled = false;
                chkAddon.Checked = false;
                chkAddon.Text = "Install the Goldsmith addon here";
                return;
            }
            string have = Game.InstalledGoldsmithVersion(a);
            lblFolder.ForeColor = have == null ? Look.Muted : Look.Good;
            string note = have == null ? "Found the AddOns folder. Goldsmith isn't installed there yet." : "Found Goldsmith " + have + ".";
            if (!string.Equals(a, txtFolder.Text.Trim().TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) note += " Using " + a;
            lblFolder.Text = (note);
            chkAddon.Enabled = true;
            if (BundledAddon.Available)
            {
                bool newer = BundledAddon.IsNewerThanInstalled(a);
                string bv = BundledAddon.Version;
                chkAddon.Text = have == null ? "Install the Goldsmith addon " + bv + " here"
                    : newer ? "Update Goldsmith to " + bv + " (your saved data is kept)"
                    : "Reinstall Goldsmith " + bv;
                chkAddon.Checked = newer;
            }
        }

        void OnFolderChanged(object s, EventArgs e) { CheckFolder(); }

        // Test only, or test and then save. The check runs off the window's thread.
        void TestKey(bool thenSave)
        {
            string addOns = AddOns;
            if (thenSave && addOns == null) { Say(lblStatus, "Choose the game folder first.", Look.Bad); txtFolder.Focus(); return; }
            if (thenSave && !(cmbHouse.SelectedItem is House)) { Say(lblStatus, "Choose your auction house.", Look.Bad); return; }
            if (thenSave && rbFeed.Checked)
            {
                string reg = (string)cmbRegion.SelectedItem;
                int houseId = ((House)cmbHouse.SelectedItem).Id;
                string feedBase = cfg.FeedBase;
                btnSave.Enabled = false;
                UseWaitCursor = true;
                Say(lblStatus, "Checking the shared feed...", Look.Muted);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    KeyCheck r;
                    try { r = KeyCheck.Feed(new WebHttp(), feedBase, reg, houseId); }
                    catch (Exception ex) { r = new KeyCheck { Message = ex.Message }; }
                    try { BeginInvoke((Action)(() => FeedChecked(r, addOns, reg))); } catch { }
                });
                return;
            }
            string id = txtClientId.Text.Trim();
            string secret = txtSecret.Text.Trim();
            if (secret == "" && cfg.HasSecret) secret = cfg.ClientSecret;
            if (id == "" || secret == "") { Say(lblTest, "Paste the Client ID and Client Secret first.", Look.Bad); txtClientId.Focus(); return; }
            if (thenSave && !(cmbHouse.SelectedItem is House)) { Say(lblStatus, "Choose your auction house.", Look.Bad); return; }
            string region = (string)cmbRegion.SelectedItem;
            btnSave.Enabled = btnTest.Enabled = false;
            UseWaitCursor = true;
            Say(lblTest, "Checking with Blizzard...", Look.Muted);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                KeyCheck r;
                try { r = KeyCheck.Run(new WebHttp(), region, id, secret); }
                catch (Exception ex) { r = new KeyCheck { Message = ex.Message }; }
                try { BeginInvoke((Action)(() => KeyChecked(r, thenSave, addOns, id, secret, region))); } catch { }
            });
        }

        void FeedChecked(KeyCheck r, string addOns, string region)
        {
            UseWaitCursor = false;
            btnSave.Enabled = true;
            Say(lblStatus, r.Message, r.Ok ? Look.Good : Look.Bad);
            if (!r.Ok && MessageBox.Show(this, r.Message + "\n\nSave the settings anyway? The helper will keep checking on its schedule.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try { Save(addOns, null, null, region); }
            catch (Exception ex) { Say(lblStatus, "Couldn't save: " + ex.Message, Look.Bad); }
        }

        void KeyChecked(KeyCheck r, bool thenSave, string addOns, string id, string secret, string region)
        {
            UseWaitCursor = false;
            btnSave.Enabled = btnTest.Enabled = true;
            Say(lblTest, r.Message, r.Ok ? Look.Good : Look.Bad);
            if (r.Ok) { ruleset = r.Ruleset; FillHouses(r.Houses); }
            if (!thenSave) return;
            if (r.Rejected) { Say(lblStatus, "Not saved: Blizzard didn't accept the key.", Look.Bad); return; }
            if (!r.Ok && MessageBox.Show(this, r.Message + "\n\nSave the settings anyway? The helper will keep trying on its schedule.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try { Save(addOns, id, secret, region); }
            catch (Exception ex) { Say(lblStatus, "Couldn't save: " + ex.Message, Look.Bad); }
        }

        void Save(string addOns, string id, string secret, string region)
        {
            cfg.AddOns = addOns;
            cfg.Region = region;
            cfg.Source = rbFeed.Checked ? "feed" : "own";
            if (id != null) { cfg.ClientId = id; cfg.ClientSecret = secret; }
            int oldHouse = cfg.House;
            cfg.House = ((House)cmbHouse.SelectedItem).Id;
            cfg.Ruleset = ruleset;
            string um = txtUndermine.Text.Trim();
            if (um != "") { cfg.UndermineKey = um; cfg.UndermineRealm = ""; }
            else if (chkForgetUm.Checked) { cfg.S.Set("undermineKey", ""); cfg.UndermineRealm = ""; }
            if (oldHouse != cfg.House) cfg.UndermineRealm = "";
            cfg.Alerts = chkAlerts.Checked;
            cfg.Minutes = (int)numMinutes.Value;
            cfg.Enabled = true;
            cfg.S.Set("version", AppInfo.Version);
            cfg.Save();
            if (Installer.IsInstalledCopy) Installer.SetStartWithWindows(chkStartup.Checked);
            if (chkAddon.Visible && chkAddon.Enabled && chkAddon.Checked)
            {
                try { BundledAddon.InstallTo(addOns); }
                catch (Exception ex) { MessageBox.Show(this, "Settings are saved, but the Goldsmith addon couldn't be installed: " + ex.Message + "\n\nIf the game is open, close it and try again from Settings.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
            Game.WriteMarketAddon(addOns);
            Log.Write("Settings saved. Auction house: " + Houses.Name(cfg.House) + " (" + region + "), " + (cfg.UsesFeed ? "shared market feed." : "own Blizzard key" + (cfg.HasUndermine ? ", Undermine history on." : ".")));
            Saved = true;
            Close();
        }

        static void Say(Label l, string text, Color c)
        {
            l.ForeColor = c;
            Look.Wrap(l, text);
        }
    }

    // What the helper did lately, with the log, for when something looks off.
    public class StatusForm : Form
    {
        readonly TrayApp app;
        readonly Label lblSummary;
        readonly TextBox txtLog;
        readonly Button btnUpdate;
        readonly Action<string> onLog;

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
            onLog = msg => { try { if (IsHandleCreated) BeginInvoke((Action)Refresh2); } catch { } };
            Log.Written += onLog;
            FormClosed += (s, e) => Log.Written -= onLog;
            Shown += (s, e) => Refresh2();
        }

        public void Refresh2()
        {
            lblSummary.Text = app.SummaryText();
            btnUpdate.Enabled = !app.Busy;
            txtLog.Text = string.Join(Environment.NewLine, Log.Tail(200));
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.ScrollToCaret();
        }
    }

    // Lives in the tray, runs an update on a timer, and opens the windows when asked.
    public class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly Control ui;
        readonly ToolStripMenuItem miPause;
        SettingsForm settings;
        StatusForm status;
        volatile bool busy;
        DateTime lastRun = DateTime.MinValue, nextRun, nextUpdateCheck;
        volatile bool checking;
        string lastText = "", lastError = "";
        readonly RegisteredWaitHandle showWait, quitWait;

        public bool Busy { get { return busy; } }

        public TrayApp(bool background, EventWaitHandle showEvent, EventWaitHandle quitEvent, bool updated)
        {
            ui = new Control();
            ui.CreateControl();
            var menu = new ContextMenuStrip();
            menu.Items.Add("Status", null, (s, e) => ShowStatus()).Font = Look.Bold;
            menu.Items.Add("Update now", null, (s, e) => UpdateNow(true));
            menu.Items.Add("Settings...", null, (s, e) => ShowSettings());
            miPause = new ToolStripMenuItem("Pause updates", null, (s, e) => TogglePause());
            menu.Items.Add(miPause);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Open log folder", null, (s, e) => Installer.OpenFolder(Paths.DataRoot));
            menu.Items.Add("Exit", null, (s, e) => ExitThread());
            tray = new NotifyIcon { Icon = Look.AppIcon, Text = AppInfo.Name, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowStatus(); };
            tray.BalloonTipClicked += (s, e) => ShowStatus();

            timer = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
            timer.Tick += (s, e) => Tick();
            timer.Start();

            showWait = ThreadPool.RegisterWaitForSingleObject(showEvent, (o, t) => Post(ShowStatus), null, -1, false);
            quitWait = ThreadPool.RegisterWaitForSingleObject(quitEvent, (o, t) => Post(ExitThread), null, -1, false);

            var cfg = new Config();
            UpdatePauseItem(cfg);
            if (!cfg.IsSetUp) { Post(ShowSettings); nextRun = DateTime.MaxValue; }
            else
            {
                nextRun = DateTime.Now.AddSeconds(background ? 60 : 5);
                if (!background) Post(ShowStatus);
            }
            nextUpdateCheck = DateTime.Now.AddMinutes(2);
            Log.Write(AppInfo.Name + " " + AppInfo.Version + " started.");
            if (updated) Post(() => Balloon("Goldsmith Helper updated to " + AppInfo.Version, "It puts the newest Goldsmith addon in place on its next market update.", ToolTipIcon.Info));
        }

        // Looks for a newer helper every 6 hours (and from the tray menu). When one is found it is
        // downloaded and checked, then the helper hands over to it and closes.
        // thenRun: what to do when no newer helper is found (Update now runs the market update).
        public void CheckForUpdate(bool byHand, Action thenRun = null)
        {
            if (checking) return;
            checking = true;
            nextUpdateCheck = DateTime.Now.AddHours(6);
            if (byHand) tray.Text = AppInfo.Name + ": checking for updates...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string setup = null, err = null, version = null;
                try
                {
                    var u = SelfUpdate.Check(new WebHttp());
                    if (u != null) { version = u.Version; setup = u.Download(new WebHttp()); }
                }
                catch (Exception ex) { err = ex.Message; }
                Post(() =>
                {
                    checking = false;
                    if (err != null)
                    {
                        Log.Write("Update check failed: " + err);
                        if (thenRun != null) thenRun();
                        else if (byHand) Balloon("Couldn't check for updates", err, ToolTipIcon.Warning);
                        return;
                    }
                    if (setup == null)
                    {
                        if (byHand) Log.Write("Goldsmith Helper " + AppInfo.Version + " is the newest version.");
                        if (thenRun != null) thenRun();
                        else if (byHand) Balloon("Goldsmith Helper is up to date", "You have the newest version, " + AppInfo.Version + ".", ToolTipIcon.Info);
                        return;
                    }
                    if (busy) { nextUpdateCheck = DateTime.Now.AddMinutes(1); return; }
                    Log.Write("Updating to " + version + ".");
                    try { SelfUpdate.Launch(setup); ExitThread(); }
                    catch (Exception ex)
                    {
                        Log.Write("Couldn't start the update: " + ex.Message);
                        if (byHand) Balloon("Couldn't start the update", ex.Message, ToolTipIcon.Warning);
                    }
                });
            });
        }

        void Post(Action a)
        {
            try { ui.BeginInvoke(a); } catch { }
        }

        void Tick()
        {
            if (!busy && !checking && DateTime.Now >= nextUpdateCheck) { CheckForUpdate(false); return; }
            if (busy || DateTime.Now < nextRun) return;
            var cfg = new Config();
            if (!cfg.IsSetUp || !cfg.Enabled) { nextRun = DateTime.Now.AddMinutes(5); return; }
            UpdateNow(false);
        }

        // Update now does both: a newer helper first (it runs the market update itself after
        // restarting), otherwise the market update.
        public void UpdateNow(bool byHand)
        {
            if (byHand) { if (!busy && !checking) CheckForUpdate(true, () => RunMarketUpdate(true)); return; }
            RunMarketUpdate(false);
        }

        void RunMarketUpdate(bool byHand)
        {
            if (busy) return;
            var cfg = new Config();
            if (!cfg.IsSetUp) { ShowSettings(); return; }
            busy = true;
            tray.Text = AppInfo.Name + ": updating...";
            RefreshStatus();
            if (byHand) Log.Write("Update started by hand.");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                UpdateSummary sum = null;
                string err = null;
                try { sum = new Updater(new WebHttp()).Run(cfg); }
                catch (HelperException ex) { err = ex.Message; }
                catch (Exception ex) { err = "Update failed: " + ex.Message; }
                if (err != null) Log.Write(err);
                Post(() => Finished(cfg, sum, err, byHand));
            });
        }

        void Finished(Config cfg, UpdateSummary sum, string err, bool byHand)
        {
            busy = false;
            lastRun = DateTime.Now;
            nextRun = DateTime.Now.AddMinutes(cfg.Minutes);
            if (err != null)
            {
                lastText = err;
                tray.Text = Clip(AppInfo.Name + ": last update failed");
                if (byHand || err != lastError) Balloon("Goldsmith Helper couldn't update", err, ToolTipIcon.Warning);
                lastError = err;
            }
            else
            {
                lastError = "";
                lastText = sum.Text;
                tray.Text = Clip(AppInfo.Name + ": updated " + lastRun.ToString("t", CultureInfo.CurrentCulture));
                if (sum.AddonUpdated != null)
                    Balloon("Goldsmith updated to " + sum.AddonUpdated, "Type /reload in game to load the new version." + (sum.Alerts.Count > 0 ? " Price moves are in the status window." : ""), ToolTipIcon.Info);
                else if (sum.Alerts.Count > 0)
                {
                    string body = string.Join("\n", sum.Alerts.GetRange(0, Math.Min(4, sum.Alerts.Count)).ToArray());
                    if (sum.Alerts.Count > 4) body += "\nand " + (sum.Alerts.Count - 4) + " more in the status window.";
                    Balloon("Goldsmith: price moves", body, ToolTipIcon.Info);
                }
                else if (byHand) Balloon("Goldsmith Helper updated", sum.Text + (sum.Changed ? " Type /reload in game to see it." : ""), ToolTipIcon.Info);
            }
            RefreshStatus();
        }

        static string Clip(string s) { return s.Length > 63 ? s.Substring(0, 63) : s; }

        void Balloon(string title, string text, ToolTipIcon icon)
        {
            try { tray.ShowBalloonTip(10000, title, string.IsNullOrEmpty(text) ? " " : text, icon); } catch { }
        }

        public string SummaryText()
        {
            var cfg = new Config();
            if (!cfg.IsSetUp) return "Not set up yet. Open Settings to choose your game folder and auction house.";
            var state = new Store(Paths.State);
            var lines = new List<string>();
            lines.Add("Auction house: " + Houses.Name(cfg.House) + " (" + cfg.Region.ToUpperInvariant() + "), " + (cfg.UsesFeed ? "from the shared market feed" : "with your own Blizzard key" + (cfg.HasUndermine ? " and Undermine history" : "")));
            string lm = state.Str("lastModified");
            DateTime snap;
            if (DateTime.TryParse(lm, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out snap))
                lines.Add(string.Format(CultureInfo.CurrentCulture, "Newest auction snapshot: {0:g}, {1:N0} listings, {2:N0} items written for Goldsmith", snap.ToLocalTime(), state.Num("lastListings"), state.Num("lastItems")));
            else lines.Add("No auction data saved yet.");
            if (busy) lines.Add("Updating now...");
            else if (lastRun > DateTime.MinValue) lines.Add("Last check " + lastRun.ToString("t", CultureInfo.CurrentCulture) + ": " + lastText);
            if (!cfg.Enabled) lines.Add("Updates are paused. Use the tray menu to resume.");
            else if (!busy && nextRun < DateTime.MaxValue) lines.Add("Next check: " + nextRun.ToString("t", CultureInfo.CurrentCulture) + ". The game reads new data at login or /reload.");
            return string.Join(Environment.NewLine, lines.ToArray());
        }

        void RefreshStatus()
        {
            if (status != null && !status.IsDisposed) status.Refresh2();
        }

        public void ShowStatus()
        {
            if (status == null || status.IsDisposed)
            {
                status = new StatusForm(this);
                status.Show();
            }
            else
            {
                if (status.WindowState == FormWindowState.Minimized) status.WindowState = FormWindowState.Normal;
                status.Activate();
            }
        }

        public void ShowSettings()
        {
            if (settings != null && !settings.IsDisposed) { settings.Activate(); return; }
            settings = new SettingsForm();
            settings.FormClosed += (s, e) =>
            {
                bool saved = settings.Saved;
                settings = null;
                var cfg = new Config();
                UpdatePauseItem(cfg);
                if (saved)
                {
                    ShowStatus();
                    UpdateNow(true);
                }
                else if (!cfg.IsSetUp)
                {
                    Balloon("Goldsmith Helper isn't set up yet", "Right click this icon and choose Settings when you're ready.", ToolTipIcon.Info);
                }
            };
            settings.Show();
            settings.Activate();
        }

        void TogglePause()
        {
            var cfg = new Config();
            cfg.Enabled = !cfg.Enabled;
            cfg.Save();
            Log.Write(cfg.Enabled ? "Updates resumed." : "Updates paused.");
            if (cfg.Enabled) nextRun = DateTime.Now.AddSeconds(5);
            UpdatePauseItem(cfg);
            RefreshStatus();
        }

        void UpdatePauseItem(Config cfg)
        {
            miPause.Text = cfg.Enabled ? "Pause updates" : "Resume updates";
        }

        protected override void ExitThreadCore()
        {
            try { showWait.Unregister(null); quitWait.Unregister(null); } catch { }
            timer.Stop();
            tray.Visible = false;
            tray.Dispose();
            if (settings != null && !settings.IsDisposed) settings.Close();
            if (status != null && !status.IsDisposed) status.Close();
            Log.Write(AppInfo.Name + " closed.");
            base.ExitThreadCore();
        }
    }

    // Shown from Installed apps: confirm, then remove.
    public class UninstallForm : Form
    {
        readonly CheckBox chkData, chkMarket;
        public bool Done;

        public UninstallForm()
        {
            Look.Setup(this, "Uninstall " + AppInfo.Name, 500, 210);
            Look.Text(this, "Remove Goldsmith Helper?", 20, 16, 460, Look.Title);
            var l = Look.Text(this, "The Goldsmith addon itself stays installed and keeps working without the helper.", 20, 52, 460);
            int y = 52 + l.Height + 12;
            chkMarket = new CheckBox { Text = "Remove the helper's market data from the game (Goldsmith_Market)", Left = 20, Top = y, Width = 460, Checked = true, Font = Look.Body };
            Controls.Add(chkMarket);
            y += 28;
            chkData = new CheckBox { Text = "Also delete my helper settings, saved keys, price history and backups", Left = 20, Top = y, Width = 460, Checked = false, Font = Look.Body };
            Controls.Add(chkData);
            var btnGo = Look.Button(this, "Uninstall", 296, 166, 100);
            var btnCancel = Look.Button(this, "Cancel", 404, 166, 76);
            btnGo.Click += (s, e) =>
            {
                Signals.StopRunning(8000);
                Installer.Uninstall(chkData.Checked, chkMarket.Checked);
                Done = true;
                MessageBox.Show(this, "Goldsmith Helper was removed.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            };
            btnCancel.Click += (s, e) => Close();
            CancelButton = btnCancel;
        }
    }
}
