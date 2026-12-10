using System.Windows.Forms;

namespace GoldsmithHelper
{
    // Shown from Installed apps: confirm, then remove.
    public class UninstallForm : Form
    {
        readonly CheckBox chkData, chkMarket;

        public UninstallForm()
        {
            Look.Setup(this, "Uninstall " + AppInfo.Name, 500, 210);
            Look.Text(this, "Remove Goldsmith Helper?", 20, 16, 460, Look.Title);
            var l = Look.Text(this, "The Goldsmith addon itself stays installed and keeps working without the helper.", 20, 52, 460);
            int y = 52 + l.Height + 12;
            chkMarket = new CheckBox { Text = "Remove the helper's market data from the game (" + Game.MarketAddon + ")", Left = 20, Top = y, Width = 460, Checked = true, Font = Look.Body };
            Controls.Add(chkMarket);
            y += 28;
            chkData = new CheckBox { Text = "Also delete my helper settings, saved keys, price history and backups", Left = 20, Top = y, Width = 460, Checked = false, Font = Look.Body };
            Controls.Add(chkData);
            var btnGo = Look.Button(this, "Uninstall", 296, 166, 100);
            var btnCancel = Look.Button(this, "Cancel", 404, 166, 76);
            btnGo.Click += (s, e) =>
            {
                Signals.StopRunning();
                Installer.Uninstall(chkData.Checked, chkMarket.Checked);
                MessageBox.Show(this, "Goldsmith Helper was removed.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            };
            btnCancel.Click += (s, e) => Close();
            CancelButton = btnCancel;
        }
    }
}
