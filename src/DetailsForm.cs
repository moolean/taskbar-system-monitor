using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TaskbarSystemMonitor
{
    // One reusable popover. It has no taskbar entry and does no rendering or
    // animation while hidden. Native buttons keep tab, Enter and accessibility.
    internal sealed class DetailsForm : DpiDialog
    {
        private readonly PopoverAction settingsButton, closeButton;
        private readonly Timer reveal = new Timer { Interval = 15 };
        private readonly Stopwatch animation = new Stopwatch();
        private readonly ToolTip tips = new ToolTip { InitialDelay = 450 };
        private Settings settings;
        private ResourcePanel.Ink ink;
        private Snapshot data;
        private History history;
        private ResourceView view;
        internal event EventHandler SettingsRequested;

        internal DetailsForm()
        {
            Text = "系统概览";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MaximizeBox = MinimizeBox = false;
            DoubleBuffered = true;
            ClientSize = ResourcePanel.Size;
            settingsButton = new PopoverAction(false) { TabIndex = 0 };
            closeButton = new PopoverAction(true) { TabIndex = 1 };
            Controls.AddRange(new Control[] { settingsButton, closeButton });
            tips.SetToolTip(settingsButton, "设置");
            tips.SetToolTip(closeButton, "关闭  Esc");
            settingsButton.Click += delegate
            {
                Hide();
                if (SettingsRequested != null) SettingsRequested(this, EventArgs.Empty);
            };
            closeButton.Click += delegate { Hide(); };
            reveal.Tick += delegate
            {
                double t = Math.Min(1, animation.Elapsed.TotalMilliseconds / 125.0);
                Opacity = .4 + .6 * PanelMotion.Ease(t);
                if (t >= 1) StopAnimation();
            };
            Apply(new Settings());
            SystemEvents.UserPreferenceChanged += ThemeChanged;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ClassStyle |= 0x00020000; // CS_DROPSHADOW, managed by Windows.
                p.ExStyle |= 0x80; // WS_EX_TOOLWINDOW, not a second app in Alt+Tab.
                return p;
            }
        }

        internal void Apply(Settings value)
        {
            settings = value;
            ink = new ResourcePanel.Ink(Palette.Current(value));
            BackColor = ink.Top;
            settingsButton.Ink = closeButton.Ink = ink;
            Invalidate(true);
        }

        private void ThemeChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) Apply(settings); })); }
            catch (InvalidOperationException) { /* Window closed during theme change. */ }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            int radius = Math.Max(1, ResourcePanel.Radius * ClientSize.Width / ResourcePanel.Size.Width);
            using (var path = SettingsUi.Round(ClientRectangle, radius)) Region = new Region(path);
        }

        protected override void SetVisibleCore(bool value)
        {
            bool animate = value && !Visible && PanelMotion.Enabled;
            if (animate) Opacity = .4;
            if (!value) StopAnimation();
            base.SetVisibleCore(value);
            if (animate && Visible) { animation.Restart(); reveal.Start(); }
        }

        private void StopAnimation()
        {
            reveal.Stop();
            animation.Reset();
            if (Opacity != 1) Opacity = 1;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (Visible && !Disposing) Hide();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Hide(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= ThemeChanged;
                reveal.Dispose();
                tips.Dispose();
            }
            base.Dispose(disposing);
        }

        internal void SetData(Snapshot snapshot, History values)
        {
            data = snapshot; history = values;
            if (Visible) Invalidate();
        }

        internal void Open(ResourceView requested, Point click)
        {
            view = requested;
            Text = ResourcePanel.Title(view);
            Invalidate();
            ShowAt(click);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.ScaleTransform(ClientSize.Width / (float)ResourcePanel.Size.Width, ClientSize.Height / (float)ResourcePanel.Size.Height);
            ResourcePanel.Draw(g, ink, data, history, false, view);
        }

        private sealed class PopoverAction : Button
        {
            private readonly bool close;
            private bool hover;
            internal ResourcePanel.Ink Ink;

            internal PopoverAction(bool isClose)
            {
                close = isClose;
                AccessibleName = close ? "关闭资源面板" : "打开设置";
                Bounds = close ? ResourcePanel.CloseButton : ResourcePanel.SettingsButton;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                // Transparent child HWNDs can leave black corners on a fading
                // layered form. Own every pixel, including the antialias fringe.
                SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
                DoubleBuffered = true;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                if (Width <= 0 || Height <= 0) return;
                using (var mask = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    mask.AddEllipse(-1, -1, Width + 2, Height + 2);
                    Region = new Region(mask);
                }
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Ink == null || Parent == null) { e.Graphics.Clear(BackColor); return; }
                var state = e.Graphics.Save();
                e.Graphics.TranslateTransform(-Left, -Top);
                e.Graphics.ScaleTransform(Parent.ClientSize.Width / (float)ResourcePanel.Size.Width,
                    Parent.ClientSize.Height / (float)ResourcePanel.Size.Height);
                ResourcePanel.DrawSurface(e.Graphics, Ink);
                e.Graphics.Restore(state);
                ResourcePanel.DrawAction(e.Graphics, Ink, ClientRectangle, close, hover, Focused && ShowFocusCues);
            }
        }
    }
}
