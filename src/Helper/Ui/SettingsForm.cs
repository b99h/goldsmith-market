using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // First run setup and later changes: game folder, auction house, market data source
    // (shared feed or own Blizzard key, plus optional Undermine key) and options.
    public class SettingsForm : Form
    {
        const int MaxMinutes = 240;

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
            txtFolder.TextChanged += (s, e) => CheckFolder();

            // 2. Auction house
            Look.Text(body, "2. Your auction house", x, y, w, Look.Bold);
            y += 22;
            cmbRegion = new ComboBox { Left = x, Top = y, Width = 64, DropDownStyle = ComboBoxStyle.DropDownList, Font = Look.Body };
            cmbRegion.Items.AddRange(Regions.All);
            cmbRegion.SelectedItem = cfg.Region;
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
            btnTest.Click += (s, e) => TestAndSave(false);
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
            numMinutes = new NumericUpDown { Left = x + 95, Top = y, Width = 60, Minimum = Config.MinMinutes, Maximum = MaxMinutes, Increment = 15, Value = Math.Min(MaxMinutes, cfg.Minutes), Font = Look.Body };
            body.Controls.Add(numMinutes);
            Look.Text(body, "minutes. Blizzard usually refreshes auction data about once an hour.", x + 162, y + 3, w - 162, null, Look.Muted);

            y += 40;
            lblStatus = Look.Text(foot, "", x, 16, 350);
            btnSave = Look.Button(foot, first ? "Save and start" : "Save", 380, 12, 110);
            var btnCancel = Look.Button(foot, "Cancel", 498, 12, 82);
            btnSave.Click += (s, e) => TestAndSave(true);
            btnCancel.Click += (s, e) => Close();
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            // Fits the screen; the settings scroll if the screen is short.
            float scale;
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

        // Fills the house list, keeping the current choice. With none yet, guesses from the
        // faction Goldsmith saved.
        void FillHouses(List<House> houses)
        {
            int want = cmbHouse.SelectedItem is House ? ((House)cmbHouse.SelectedItem).Id : cfg.House;
            if (want <= 0)
            {
                string faction = "";
                try { faction = Game.ReadGoldsmithSave(Game.NormalizeAddOns(txtFolder == null ? "" : txtFolder.Text) ?? "").Faction; } catch { }
                want = faction == "Horde" ? Houses.HordeNormal : Houses.AllianceNormal;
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
                lblFolder.Text = txtFolder.Text.Trim() == "" ? "Couldn't find the game. Choose its folder with Browse." : "No AddOns folder found there.";
                chkAddon.Enabled = false;
                chkAddon.Checked = false;
                chkAddon.Text = "Install the Goldsmith addon here";
                return;
            }
            string have = Game.InstalledGoldsmithVersion(a);
            lblFolder.ForeColor = have == null ? Look.Muted : Look.Good;
            string note = have == null ? "Found the AddOns folder. Goldsmith isn't installed there yet." : "Found Goldsmith " + have + ".";
            if (!string.Equals(a, txtFolder.Text.Trim().TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) note += " Using " + a;
            lblFolder.Text = note;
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

        // Test only (the Test key button), or test and then save. Checks run off the window's thread.
        void TestAndSave(bool thenSave)
        {
            string addOns = AddOns;
            string region = (string)cmbRegion.SelectedItem;
            if (thenSave && addOns == null) { Look.Say(lblStatus, "Choose the game folder first.", Look.Bad); txtFolder.Focus(); return; }
            if (thenSave && !(cmbHouse.SelectedItem is House)) { Look.Say(lblStatus, "Choose your auction house.", Look.Bad); return; }
            if (thenSave && rbFeed.Checked)
            {
                int houseId = ((House)cmbHouse.SelectedItem).Id;
                string feedBase = cfg.FeedBase;
                btnSave.Enabled = false;
                UseWaitCursor = true;
                Look.Say(lblStatus, "Checking the shared feed...", Look.Muted);
                RunCheck(() => SetupCheck.CheckFeed(new WebHttp(), feedBase, region, houseId), r => FeedChecked(r, addOns, region));
                return;
            }
            string id = txtClientId.Text.Trim();
            string secret = txtSecret.Text.Trim();
            if (secret == "" && cfg.HasSecret) secret = cfg.ClientSecret;
            if (id == "" || secret == "") { Look.Say(lblTest, "Paste the Client ID and Client Secret first.", Look.Bad); txtClientId.Focus(); return; }
            btnSave.Enabled = btnTest.Enabled = false;
            UseWaitCursor = true;
            Look.Say(lblTest, "Checking with Blizzard...", Look.Muted);
            RunCheck(() => SetupCheck.CheckKey(new WebHttp(), region, id, secret), r => KeyChecked(r, thenSave, addOns, id, secret, region));
        }

        void RunCheck(Func<SetupCheck> check, Action<SetupCheck> done)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                SetupCheck r;
                try { r = check(); }
                catch (Exception ex) { r = new SetupCheck { Message = ex.Message }; }
                try { BeginInvoke((Action)(() => done(r))); } catch { }
            });
        }

        void FeedChecked(SetupCheck r, string addOns, string region)
        {
            UseWaitCursor = false;
            btnSave.Enabled = true;
            Look.Say(lblStatus, r.Message, r.Ok ? Look.Good : Look.Bad);
            if (!r.Ok && !ConfirmSaveAnyway(r.Message, "keep checking")) return;
            TrySave(addOns, null, null, region);
        }

        void KeyChecked(SetupCheck r, bool thenSave, string addOns, string id, string secret, string region)
        {
            UseWaitCursor = false;
            btnSave.Enabled = btnTest.Enabled = true;
            Look.Say(lblTest, r.Message, r.Ok ? Look.Good : Look.Bad);
            if (r.Ok) { ruleset = r.Ruleset; FillHouses(r.HouseList); }
            if (!thenSave) return;
            if (r.Rejected) { Look.Say(lblStatus, "Not saved: Blizzard didn't accept the key.", Look.Bad); return; }
            if (!r.Ok && !ConfirmSaveAnyway(r.Message, "keep trying")) return;
            TrySave(addOns, id, secret, region);
        }

        bool ConfirmSaveAnyway(string problem, string what)
        {
            return MessageBox.Show(this, problem + "\n\nSave the settings anyway? The helper will " + what + " on its schedule.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        void TrySave(string addOns, string id, string secret, string region)
        {
            try { Save(addOns, id, secret, region); }
            catch (Exception ex) { Look.Say(lblStatus, "Couldn't save: " + ex.Message, Look.Bad); }
        }

        // id and secret are null when the shared feed is used.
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
            else if (chkForgetUm.Checked) cfg.ForgetUndermine();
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
    }
}
