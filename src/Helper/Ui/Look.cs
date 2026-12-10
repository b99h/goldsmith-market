using System;
using System.Drawing;
using System.Windows.Forms;

namespace GoldsmithHelper
{
    // Small helpers so every window looks the same. Windows are laid out in code at 96 DPI and
    // scaled by WinForms.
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

        // A label that wraps to width w and is as tall as its text.
        public static Label Text(Control parent, string text, int x, int y, int w, Font font = null, Color? color = null)
        {
            var l = new Label { Left = x, Top = y, Width = w, AutoSize = false, Font = font ?? Body };
            if (color.HasValue) l.ForeColor = color.Value;
            parent.Controls.Add(l);
            Wrap(l, text);
            return l;
        }

        // Sets a label's text and fits its height to it.
        public static void Wrap(Label l, string text)
        {
            l.Text = text;
            using (var g = l.CreateGraphics())
                l.Height = (int)Math.Ceiling(g.MeasureString(text, l.Font, l.Width).Height) + 2;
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

        public static void Say(Label l, string text, Color c)
        {
            l.ForeColor = c;
            Wrap(l, text);
        }
    }
}
