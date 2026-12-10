using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // Lives in the tray, runs market updates on a timer, checks for a newer helper, and opens
    // the windows when asked.
    public class TrayApp : ApplicationContext
    {
        // How often to look for a newer helper.
        static readonly TimeSpan UpdateCheckEvery = TimeSpan.FromHours(6);
        // Tray balloons show at most this many alerts; the rest are in the status window.
        const int MaxAlertsShown = 4;

        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly Control ui;    // marshals work back to the UI thread
        readonly ToolStripMenuItem miPause;
        readonly RegisteredWaitHandle showWait, quitWait;
        SettingsForm settings;
        StatusForm status;
        volatile bool busy, checking;
        DateTime lastRun = DateTime.MinValue, nextRun, nextUpdateCheck;
        string lastText = "", lastError = "";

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

        // Looks for a newer helper. When one is found it is downloaded and checked, then the helper
        // hands over to it and closes. thenRun: what to do when no newer helper is found.
        public void CheckForUpdate(bool byHand, Action thenRun = null)
        {
            if (checking) return;
            checking = true;
            nextUpdateCheck = DateTime.Now.Add(UpdateCheckEvery);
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

        // By hand, Update now does both: a newer helper first (which runs the market update itself
        // after restarting), otherwise the market update.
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
                    string body = string.Join("\n", sum.Alerts.GetRange(0, Math.Min(MaxAlertsShown, sum.Alerts.Count)).ToArray());
                    if (sum.Alerts.Count > MaxAlertsShown) body += "\nand " + (sum.Alerts.Count - MaxAlertsShown) + " more in the status window.";
                    Balloon("Goldsmith: price moves", body, ToolTipIcon.Info);
                }
                else if (byHand) Balloon("Goldsmith Helper updated", sum.Text + (sum.Changed ? " Type /reload in game to see it." : ""), ToolTipIcon.Info);
            }
            RefreshStatus();
        }

        // Windows limits tray tooltips to 63 characters.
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
            DateTime? snap = state.Time("lastModified");
            if (snap.HasValue)
                lines.Add(string.Format(CultureInfo.CurrentCulture, "Newest auction snapshot: {0:g}, {1:N0} listings, {2:N0} items written for Goldsmith", snap.Value.ToLocalTime(), state.Num("lastListings"), state.Num("lastItems")));
            else lines.Add("No auction data saved yet.");
            if (busy) lines.Add("Updating now...");
            else if (lastRun > DateTime.MinValue) lines.Add("Last check " + lastRun.ToString("t", CultureInfo.CurrentCulture) + ": " + lastText);
            if (!cfg.Enabled) lines.Add("Updates are paused. Use the tray menu to resume.");
            else if (!busy && nextRun < DateTime.MaxValue) lines.Add("Next check: " + nextRun.ToString("t", CultureInfo.CurrentCulture) + ". The game reads new data at login or /reload.");
            return string.Join(Environment.NewLine, lines.ToArray());
        }

        void RefreshStatus()
        {
            if (status != null && !status.IsDisposed) status.RefreshView();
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
}
