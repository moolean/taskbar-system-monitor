using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    internal sealed class WorkColors
    {
        internal Color Fill, Hover, Border, Text, Accent;
        internal static WorkColors From(Palette colors)
        {
            if (SystemInformation.HighContrast) return new WorkColors { Fill = SystemColors.Window, Hover = SystemColors.Highlight, Border = SystemColors.WindowText, Text = SystemColors.WindowText, Accent = SystemColors.WindowText };
            bool light = colors.Background.GetBrightness() > .5f;
            Color tint = light ? Color.FromArgb(112, 84, 227) : Color.FromArgb(159, 135, 242);
            return new WorkColors {
                Fill = Palette.Blend(colors.Background, tint, light ? .11 : .16),
                Hover = Palette.Blend(colors.Background, tint, light ? .24 : .34),
                Border = Palette.Blend(colors.Background, tint, .32),
                Text = light ? Color.FromArgb(68, 51, 128) : Color.FromArgb(236, 230, 255),
                Accent = light ? Color.FromArgb(96, 68, 183) : Color.FromArgb(192, 176, 255)
            };
        }
    }

    internal static partial class BarRenderer
    {
        internal static void Draw(Graphics graphics, Rectangle bounds, Settings settings, Snapshot snapshot, Palette colors, int dpi, string hovered = null, int hoveredWork = int.MinValue, int draggedWork = -1, int workDropSlot = -1, BarLayout layout = null, int openNote = -1)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if (layout == null) layout = new BarLayout(graphics, bounds, settings, snapshot, dpi);
            DrawSurface(graphics, bounds, colors, settings.SoftBackground);

            using (var font = FontFor(settings, dpi))
            using (var labelFont = LabelFont(settings, dpi))
            {
                var work = WorkColors.From(colors);
                MetricCell previous = null;
                foreach (var cell in layout.Cells)
                {
                    if (cell.Id == "City" || (previous != null && Group(previous.Id) != Group(cell.Id)))
                        DrawDivider(graphics, cell.Bounds.Left, bounds, colors);
                    previous = cell;
                    if (cell.Id == hovered && !IsReadOnly(cell.Id) && cell.Id != "Tracks")
                        DrawHover(graphics, cell.Bounds, colors, dpi);
                    var content = ContentBounds(graphics, cell, font, dpi);
                    var label = new Rectangle(content.Left, content.Top, cell.LabelWidth, content.Height);
                    DrawLabel(graphics, label, cell, snapshot, labelFont, colors, work, dpi);
                    if (cell.Id == "Tracks")
                    {
                        DrawKeywords(graphics, layout, font, work, hoveredWork, draggedWork, workDropSlot, openNote);
                        continue;
                    }
                    int left = label.Right + (cell.LabelWidth > 0 ? Scale(LabelGap, dpi) : 0);
                    var value = Rectangle.FromLTRB(left, content.Top, content.Right, content.Bottom);
                    Color ink = cell.Value == "Unavailable" || cell.Value == "—" ? colors.Muted : colors.Text;
                    DrawText(graphics, cell.Value, font, value, ink, StringAlignment.Near);
                }
                if (hovered == "Menu") DrawHover(graphics, layout.Menu, colors, dpi);
                if (layout.Hidden > 0) DrawText(graphics, "+" + layout.Hidden, font, layout.Menu, colors.Text, StringAlignment.Center);
                else DrawMore(graphics, layout.Menu, colors.Muted, dpi);
            }
        }

        private static void DrawSurface(Graphics g, Rectangle bounds, Palette colors, bool soft)
        {
            if (soft && !SystemInformation.HighContrast)
            {
                using (var wash = new LinearGradientBrush(bounds, colors.Surface, colors.Background, LinearGradientMode.Vertical))
                    g.FillRectangle(wash, bounds);
            }
            else using (var brush = new SolidBrush(colors.Background)) g.FillRectangle(brush, bounds);
            using (var pen = new Pen(colors.Border)) g.DrawLine(pen, bounds.Left, bounds.Top, bounds.Right, bounds.Top);
        }

        private static void DrawDivider(Graphics g, int x, Rectangle bounds, Palette colors)
        {
            int inset = bounds.Height / 4;
            using (var pen = new Pen(colors.Border)) g.DrawLine(pen, x, bounds.Top + inset, x, bounds.Bottom - inset);
        }

        private static void DrawHover(Graphics g, Rectangle bounds, Palette colors, int dpi)
        {
            var box = Rectangle.Inflate(bounds, -Scale(2, dpi), -Scale(2, dpi));
            if (box.Width < 2 || box.Height < 2) return;
            using (var fill = new SolidBrush(Palette.Blend(colors.Background, colors.Text, .075)))
            using (var path = SettingsUi.Round(box, Scale(5, dpi))) g.FillPath(fill, path);
        }

        private static void DrawLabel(Graphics g, Rectangle bounds, MetricCell cell, Snapshot snapshot, Font font, Palette colors, WorkColors work, int dpi)
        {
            bool light = colors.Background.GetBrightness() > .5f;
            float unit = dpi / 96f, cx = bounds.Left + bounds.Width / 2f, cy = bounds.Top + bounds.Height / 2f;
            if (cell.Id == "Cpu" || cell.Id == "Memory")
            {
                bool cpu = cell.Id == "Cpu";
                double? load = snapshot == null ? null : cpu ? snapshot.Cpu : snapshot.Memory;
                Color accent = cpu ? colors.Cpu : colors.Memory;
                var ring = new RectangleF(bounds.Left + unit, cy - 5 * unit, 10 * unit, 10 * unit);
                using (var track = new Pen(Palette.Blend(colors.Background, accent, .24), 2 * unit))
                using (var arc = new Pen(accent, 2 * unit))
                {
                    g.DrawEllipse(track, ring);
                    if (load.HasValue && load.Value > 0) g.DrawArc(arc, ring, -90, (float)Math.Min(360, load.Value * 3.6));
                }
                bounds.X += Scale(16, dpi); bounds.Width -= Scale(16, dpi);
            }
            if (cell.Id == "Download" || cell.Id == "Upload")
            {
                bool down = cell.Id == "Download";
                float dy = down ? unit : -unit;
                Color ink = down ? (light ? Color.FromArgb(12, 119, 111) : Color.FromArgb(92, 213, 186)) : colors.Cpu;
                using (var pen = new Pen(SystemInformation.HighContrast ? colors.Text : ink, 1.45f * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(pen, cx, cy - 4.5f * dy, cx, cy + 4 * dy);
                    g.DrawLines(pen, new[] { new PointF(cx - 3.4f * unit, cy + dy), new PointF(cx, cy + 4.5f * dy), new PointF(cx + 3.4f * unit, cy + dy) });
                }
                return;
            }
            if (cell.Id == "City")
            {
                using (var pen = new Pen(colors.Cpu, 1.4f * unit))
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(cx, cy + 6*unit, cx - 2*unit, cy + 3*unit, cx - 4.5f*unit, cy + unit, cx - 4.5f*unit, cy - unit);
                    path.AddArc(cx - 4.5f*unit, cy - 5.5f*unit, 9*unit, 9*unit, 180, 180);
                    path.AddBezier(cx + 4.5f*unit, cy - unit, cx + 4.5f*unit, cy + unit, cx + 2*unit, cy + 3*unit, cx, cy + 6*unit);
                    g.DrawPath(pen, path);
                    g.DrawEllipse(pen, cx - unit, cy - 2*unit, 2*unit, 2*unit);
                }
                return;
            }
            DrawText(g, cell.Label, font, bounds, cell.Id == "Tracks" ? work.Accent : colors.Muted, StringAlignment.Near);
        }

        private static void DrawMore(Graphics g, Rectangle bounds, Color ink, int dpi)
        {
            float unit = dpi / 96f;
            using (var brush = new SolidBrush(ink))
                for (int i = -1; i <= 1; i++)
                    g.FillEllipse(brush, bounds.Left + bounds.Width / 2f + (i * 5 - 1.15f) * unit,
                        bounds.Top + bounds.Height / 2f - 1.15f * unit, 2.3f * unit, 2.3f * unit);
        }

        private static void DrawKeywords(Graphics g, BarLayout layout, Font font, WorkColors colors, int hover, int dragged, int drop, int openNote)
        {
            int dpi = layout.Dpi;
            int marker = -1;
            foreach (var target in layout.Targets)
            {
                bool active = target.Index == hover || (dragged >= 0 && dragged == target.Index);
                var box = target.Bounds;
                box.Width--; box.Height--;
                if (box.Width < 1 || box.Height < 1) continue;
                bool plus = target.Index == -1 && target.Text == "+";
                bool selected = target.Index >= 0 && target.Index == openNote;
                bool highlight = plus || selected;
                Color fill = active ? colors.Hover : colors.Fill;
                if (highlight) fill = SystemInformation.HighContrast ? SystemColors.Highlight : colors.Accent;
                using (var path = SettingsUi.Round(box, box.Height / 2))
                using (var brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                    if (active || SystemInformation.HighContrast)
                        using (var pen = new Pen(active ? colors.Accent : colors.Border)) g.DrawPath(pen, path);
                }
                Color ink = SystemInformation.HighContrast && active ? SystemColors.HighlightText : target.Index < 0 ? colors.Accent : colors.Text;
                if (highlight)
                    ink = SystemInformation.HighContrast ? SystemColors.HighlightText : colors.Accent.GetBrightness() < .6f ? Color.White : Color.FromArgb(40, 31, 67);
                if (plus)
                {
                    float cx = box.Left + box.Width / 2f, cy = box.Top + box.Height / 2f, arm = 4 * dpi / 96f;
                    using (var pen = new Pen(ink, 1.4f * dpi / 96f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
                        g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
                    }
                }
                else DrawText(g, target.Text, font, Rectangle.Inflate(target.Bounds, -Scale(4, dpi), 0), ink, StringAlignment.Center);
                if (target.Index >= 0 && target.Index == drop) marker = target.Bounds.Left - Scale(2, dpi);
                if (target.Index >= 0 && target.Index + 1 == drop) marker = target.Bounds.Right + Scale(1, dpi);
            }
            if (dragged >= 0 && marker >= 0)
                using (var pen = new Pen(colors.Accent, Scale(2, dpi)))
                    g.DrawLine(pen, marker, layout.Bounds.Top + Scale(3, dpi), marker, layout.Bounds.Bottom - Scale(3, dpi));
        }

        private static string Group(string id)
        {
            switch (id) { case "Cpu": case "Memory": case "MemoryUsed": return "system"; case "Upload": case "Download": return "traffic"; case "MouseBattery": case "Battery": return "power"; default: return id; }
        }
        private static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds, Color color, StringAlignment alignment)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 || text.Length == 0) return;
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = alignment, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                graphics.DrawString(text, font, brush, bounds, format);
        }
    }

    internal sealed class BarPreview : Control
    {
        internal Settings Settings = new Settings();
        internal Snapshot Snapshot = new Snapshot { Cpu = 12, Memory = 42, UsedBytes = 14431090114, TotalBytes = 34359738368, RxKbps = 2355, TxKbps = 86, Battery = "78%", Time = new DateTime(2026, 1, 1, 14, 36, 28) };
        internal BarPreview() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            int dpi = Native.Dpi(Handle);
            int height = Math.Min(Height, BarRenderer.Scale(Settings.Height, dpi));
            e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            BarRenderer.Draw(e.Graphics, new Rectangle(0, (Height - height) / 2, Width, height), Settings, Snapshot, Palette.Current(Settings), dpi);
        }
    }
}
