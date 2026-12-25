using System;
using System.Drawing;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    // Legacy Framework WinForms can scale tab contents twice when a form mixes
    // per-monitor DPI and nested containers. Scale these fixed dialogs once.
    internal class DpiDialog : Form
    {
        private bool scaled;
        protected Point? OpeningPoint { get; private set; }
        protected DpiDialog()
        {
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Font = new Font("Microsoft YaHei UI", 9f);
        }

        internal void PositionAt(Point click)
        {
            // Pick the right monitor before the handle is created. The final
            // placement uses the scaled outer size, including the title bar.
            OpeningPoint = click;
            var area = Screen.FromPoint(click).WorkingArea;
            Bounds = PanelMotion.NearClick(click, Size, area, IsHandleCreated ? Native.Dpi(Handle) : 96);
        }

        internal void ShowAt(Point click)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            PositionAt(click);
            if (!Visible) Show();
            Activate();
        }

        protected override void OnLoad(EventArgs e)
        {
            if (!scaled)
            {
                scaled = true;
                Size logical = ClientSize; float factor = Native.Dpi(Handle) / 96f;
                if (Math.Abs(factor - 1) > 0.01f)
                {
                    Scale(new SizeF(factor, factor));
                    ClientSize = new Size((int)Math.Round(logical.Width * factor), (int)Math.Round(logical.Height * factor));
                }
            }
            base.OnLoad(e);
            PositionAt(OpeningPoint ?? Cursor.Position);
        }
    }
}
