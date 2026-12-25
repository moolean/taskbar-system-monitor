using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    internal enum WorkGlyph { None, Note, List, Back, Add, Link, Pin, Close, Open, Remove, Undo, Up, Down, Search, Done }

    internal static class WorkLook
    {
        internal static SettingsColors Colors(Settings settings)
        {
            var ink = new ResourcePanel.Ink(Palette.Current(settings));
            if (ink.HighContrast) return SettingsColors.From(settings);
            Color accent = ink.Dark ? Color.FromArgb(184, 168, 255) : Color.FromArgb(97, 71, 202);
            var background = Palette.Blend(ink.Top, ink.Bottom, .45);
            return new SettingsColors {
                Background = background, Card = ink.Card, Sidebar = ink.Button,
                Border = Palette.Blend(ink.Card, ink.Muted, .19), Text = ink.Text, Muted = ink.Muted,
                Action = accent, ActionText = ink.Dark ? ink.Bottom : Color.White,
                Selected = Palette.Blend(ink.Card, accent, ink.Dark ? .22 : .12)
            };
        }

        internal static void Fill(Graphics g, Rectangle bounds, int radius, Color color, Color edge)
        {
            if (bounds.Width < 4 || bounds.Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = SettingsUi.Round(bounds, radius))
            using (var paint = new SolidBrush(color))
            {
                g.FillPath(paint, path);
                if (edge != Color.Empty) using (var pen = new Pen(edge)) g.DrawPath(pen, path);
            }
        }

        internal static void Glyph(Graphics g, WorkGlyph icon, Color color, float x, float y, float size)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 20, size / 20);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (icon)
                {
                    case WorkGlyph.Note:
                        using (var path = SettingsUi.Round(new Rectangle(3, 2, 14, 16), 3)) g.DrawPath(pen, path);
                        g.DrawLine(pen, 6.5f, 7, 13.5f, 7); g.DrawLine(pen, 6.5f, 11, 11.5f, 11); break;
                    case WorkGlyph.List:
                        for (int row = 5; row <= 15; row += 5)
                        {
                            g.DrawLine(pen, 7, row, 17, row);
                            g.DrawLine(pen, 3, row, 3.5f, row);
                        }
                        break;
                    case WorkGlyph.Add:
                        g.DrawLine(pen, 3.5f, 10, 16.5f, 10); g.DrawLine(pen, 10, 3.5f, 10, 16.5f); break;
                    case WorkGlyph.Close:
                        g.DrawLine(pen, 4, 4, 16, 16); g.DrawLine(pen, 4, 16, 16, 4); break;
                    case WorkGlyph.Up:
                    case WorkGlyph.Down:
                    case WorkGlyph.Back:
                        g.TranslateTransform(10, 10); g.RotateTransform(icon == WorkGlyph.Up ? 0 : icon == WorkGlyph.Down ? 180 : -90);
                        g.DrawLine(pen, 0, -7, 0, 7);
                        g.DrawLines(pen, new[] { new Point(-5, -2), new Point(0, -7), new Point(5, -2) }); break;
                    case WorkGlyph.Pin:
                        g.TranslateTransform(10, 10); g.RotateTransform(38);
                        g.DrawLine(pen, -4, -7, 4, -7);
                        g.DrawLines(pen, new[] { new Point(-3,-7), new Point(-3,-1), new Point(-6,2), new Point(6,2), new Point(3,-1), new Point(3,-7) });
                        g.DrawLine(pen, 0, 2, 0, 9); break;
                    case WorkGlyph.Open:
                        g.DrawLines(pen, new[] { new Point(8,4), new Point(16,4), new Point(16,12) });
                        g.DrawLine(pen, 4, 16, 16, 4); break;
                    case WorkGlyph.Link:
                        g.TranslateTransform(10, 10); g.RotateTransform(-45);
                        g.DrawArc(pen, -10, -4, 8, 8, 90, 180); g.DrawArc(pen, 2, -4, 8, 8, 270, 180);
                        foreach (int side in new[] { -4, 4 })
                        {
                            g.DrawLine(pen, -6, side, -2, side); g.DrawLine(pen, 2, side, 6, side);
                        }
                        g.DrawLine(pen, -5, 0, 5, 0); break;
                    case WorkGlyph.Remove:
                        g.DrawLine(pen, 2.5f, 5, 17.5f, 5); g.DrawLine(pen, 8, 2.5f, 12, 2.5f);
                        g.DrawLines(pen, new[] { new Point(4,5), new Point(5,17), new Point(15,17), new Point(16,5) });
                        g.DrawLine(pen, 8, 8, 8, 14); g.DrawLine(pen, 12, 8, 12, 14); break;
                    case WorkGlyph.Undo:
                        g.DrawLines(pen, new[] { new Point(7,3), new Point(3,7), new Point(7,11) });
                        g.DrawLine(pen, 3, 7, 12, 7); g.DrawArc(pen, 7, 7, 10, 10, -90, 180); g.DrawLine(pen, 12, 17, 8, 17); break;
                    case WorkGlyph.Search:
                        g.DrawEllipse(pen, 2.5f, 2.5f, 11, 11); g.DrawLine(pen, 12, 12, 17, 17); break;
                    case WorkGlyph.Done:
                        g.DrawLines(pen, new[] { new Point(3,10), new Point(8,15), new Point(17,5) }); break;
                }
            }
            g.Restore(state);
        }
    }

    // Real buttons for keyboard navigation; no transparent child windows.
    internal sealed class WorkButton : UiButton
    {
        internal WorkGlyph Icon;
        internal bool Round, Emphasis;
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Icon == WorkGlyph.None || Colors == null) { base.OnPaint(e); return; }
            var c = Colors;
            float scale = Height / 28f;
            var graphics = e.Graphics;
            graphics.Clear(BackColor);
            bool high = SystemInformation.HighContrast;
            Color danger = c.Background.GetBrightness() > .5f ? Color.FromArgb(183, 55, 61) : Color.FromArgb(255, 151, 152);
            bool hot = Enabled && (Selected || Hovered);
            Color ink = Danger && !high ? danger : Emphasis || hot ? c.Action : c.Muted;
            Color fill = Round ? c.Sidebar : BackColor;
            if (hot) fill = high ? SystemColors.Highlight : Palette.Blend(BackColor, ink, Selected ? .21 : .12);
            if (Selected && Round && !high) { fill = c.Action; ink = c.ActionText; }
            if (high) ink = hot ? SystemColors.HighlightText : c.Text;
            if (!Enabled) ink = high ? SystemColors.GrayText : Palette.Blend(BackColor, c.Muted, .47);
            var area = new Rectangle(0, 0, Width - 1, Height - 1);
            WorkLook.Fill(graphics, area, Round ? Height / 2 : (int)(8 * scale), fill, high ? ink : Color.Empty);
            float size = (Round ? 16 : 15) * scale;
            bool label = Text.Length != 0 && !Round;
            WorkLook.Glyph(graphics, Icon, ink, label ? 4 * scale : (Width - size) / 2, (Height - size) / 2, size);
            if (label)
            {
                int start = (int)Math.Round(scale * 22);
                TextRenderer.DrawText(graphics, Text, Font, new Rectangle(start, 0, Math.Max(0, Width - start), Height),
                    ink, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ink, fill);
        }
    }
}
