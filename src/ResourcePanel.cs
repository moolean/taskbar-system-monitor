using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    // Geometry is in logical pixels. The real popover and the offline previews
    // share the same renderer, including the two interactive title controls.
    internal static partial class ResourcePanel
    {
        internal static readonly Size Size = new Size(364, 258);
        internal static readonly Rectangle SettingsButton = new Rectangle(286, 10, 28, 28);
        internal static readonly Rectangle CloseButton = new Rectangle(321, 10, 28, 28);
        internal const int Radius = 24;

        internal sealed class Ink
        {
            internal readonly Color Top, Bottom, Card, Edge, Text, Muted, Cpu, Memory, Button, Network;
            internal readonly bool HighContrast, Dark;
            internal Ink(Palette palette)
            {
                HighContrast = SystemInformation.HighContrast;
                Dark = palette.Background.GetBrightness() < .5f;
                if (HighContrast)
                {
                    Top = Bottom = Card = Button = SystemColors.Window;
                    Edge = Text = Muted = Cpu = Memory = Network = SystemColors.WindowText;
                    return;
                }
                Top = Palette.Blend(Dark ? Hex(0x33353e) : Hex(0xf5f8ff), palette.Background, .18);
                Bottom = Palette.Blend(Dark ? Hex(0x21222b) : Hex(0xe2e7f3), palette.Background, .20);
                Text = Dark ? Hex(0xf6f7fc) : Hex(0x1c1d23);
                Muted = Dark ? Hex(0xbabcc8) : Hex(0x626672);
                Card = Dark ? Hex(0x3a3b45) : Hex(0xffffff);
                Edge = Color.FromArgb(Dark ? 46 : 200, Color.White);
                Button = Dark ? Hex(0x494a55) : Hex(0xe2e6ef);
                Cpu = Dark ? Hex(0x5bb1ff) : Hex(0x087aff);
                Memory = Dark ? Hex(0xb09afa) : Hex(0x7954e8);
                Network = Dark ? Hex(0x52d4ad) : Hex(0x008669);
            }
        }

        private static Color Hex(int value) { return Color.FromArgb(unchecked((int)0xff000000) | value); }

        internal static void DrawSurface(Graphics g, Ink c)
        {
            var frame = new Rectangle(0, 0, Size.Width - 1, Size.Height - 1);
            using (var shell = SettingsUi.Round(frame, Radius))
            using (var surface = new LinearGradientBrush(frame, c.Top, c.Bottom, 60f))
            using (var edge = new Pen(c.Edge, 1f))
            {
                g.FillPath(surface, shell);
                g.DrawPath(edge, shell);
            }
        }

        internal static void Draw(Graphics g, Ink c, Snapshot data, History history, bool buttons, ResourceView view = ResourceView.Overview)
        {
            var saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawSurface(g, c);
                if (buttons)
                {
                    DrawAction(g, c, SettingsButton, false, false, false);
                    DrawAction(g, c, CloseButton, true, false, false);
                }
                if (view != ResourceView.Overview)
                {
                    DrawDetail(g, c, data, history, view);
                    return;
                }
                Text(g, Title(view), 19, 9, 148, 30, 16, c.Text, true);
                if (data != null) DrawBattery(g, c, data.Battery);
                Metric(g, c, new Rectangle(12, 48, 165, 134), true, data, history == null ? null : history.Cpu);
                Metric(g, c, new Rectangle(187, 48, 165, 134), false, data, history == null ? null : history.Memory);
                Network(g, c, new Rectangle(12, 192, 340, 54), data);
            }
            finally { g.Restore(saved); }
        }

        private static void Tile(Graphics g, Ink c, Rectangle box)
        {
            using (var path = SettingsUi.Round(box, 17))
            using (var fill = new SolidBrush(c.Card))
            using (var line = new Pen(c.HighContrast ? c.Edge : Color.FromArgb(c.Dark ? 17 : 9, c.Text), .85f))
            {
                g.FillPath(fill, path);
                g.DrawPath(line, path);
            }
        }

        private static void Metric(Graphics g, Ink c, Rectangle box, bool cpu, Snapshot data, List<double?> samples)
        {
            Tile(g, c, box);
            Color accent = cpu ? c.Cpu : c.Memory;
            int x = box.Left + 15, y = box.Top;
            DrawChip(g, accent, x + 8, y + 22, cpu);
            Text(g, cpu ? "CPU" : "内存", x + 23, y + 10, 105, 23, 13, c.Text, true);
            string value = data == null ? "—" : cpu ? data.CpuText : data.MemoryText;
            float width = Text(g, value.TrimEnd('%'), x - 1, y + 29, 113, 42, 34, c.Text, true);
            if (value.EndsWith("%", StringComparison.Ordinal))
                Text(g, "%", x + width + 1, y + 42, 33, 24, 18, c.Muted, true);
            string detail = cpu ? Average(samples) : data == null || data.TotalBytes == 0 ? "等待采样" : data.MemoryDetail;
            Text(g, detail, x, y + 70, box.Width - 26, 17, 11.5f, c.Muted);
            if (samples != null && samples.Count > 0) DrawChart(g, box, samples, accent, c);
        }

        private static string Average(List<double?> samples)
        {
            int count = 0; double sum = 0;
            if (samples != null)
                foreach (var item in samples) if (item.HasValue) { count++; sum += item.Value; }
            return count == 0 ? "等待采样" : "平均 " + (sum / count).ToString("0", CultureInfo.InvariantCulture) + "%";
        }
        // Every sample has a fixed slot. Horizontal tangents round the joins
        // without inventing peaks. A missing reading starts a new segment.
        private static void DrawChart(Graphics g, Rectangle tile, List<double?> samples, Color accent, Ink c, int height = 36, double ceiling = 100)
        {
            var saved = g.Save();
            using (var path = SettingsUi.Round(tile, 17))
            using (var trace = new GraphicsPath())
            using (var pen = Stroke(accent, 1.85f))
            using (var wash = new LinearGradientBrush(new Rectangle(tile.Left, tile.Bottom - height - 10, tile.Width, height + 12),
                Color.FromArgb(c.HighContrast ? 0 : 78, accent), Color.FromArgb(c.HighContrast ? 0 : 6, accent), LinearGradientMode.Vertical))
            {
                g.SetClip(path, CombineMode.Intersect);
                int bottom = tile.Bottom - 7;
                PointF last = PointF.Empty, first = PointF.Empty;
                for (int i = 0; i <= samples.Count; i++)
                {
                    if (i == samples.Count || !samples[i].HasValue)
                    {
                        if (last.IsEmpty) continue;
                        if (trace.PointCount > 0)
                        {
                            using (var area = (GraphicsPath)trace.Clone())
                            {
                                // Ease only the fill out to the corner; the stroke
                                // and its endpoint still stop at the latest sample.
                                if (i == samples.Count) area.AddLine(last.X, last.Y, tile.Right, last.Y);
                                area.AddLine(i == samples.Count ? tile.Right : last.X, tile.Bottom + 1, first.X, tile.Bottom + 1);
                                area.CloseFigure();
                                g.FillPath(wash, area);
                                if (i == samples.Count)
                                    using (var fade = new LinearGradientBrush(last, new PointF(tile.Right + 1, last.Y), Color.FromArgb(0, c.Card), c.Card))
                                        g.FillRectangle(fade, last.X, last.Y - 1, tile.Right - last.X, tile.Bottom - last.Y + 1);
                            }
                            g.DrawPath(pen, trace);
                        }
                        if (i == samples.Count)
                        {
                            using (var halo = new SolidBrush(Color.FromArgb(48, accent))) g.FillEllipse(halo, last.X - 5, last.Y - 5, 10, 10);
                            using (var dot = new SolidBrush(accent)) g.FillEllipse(dot, last.X - 2.65f, last.Y - 2.65f, 5.3f, 5.3f);
                        }
                        trace.Reset(); last = PointF.Empty;
                        continue;
                    }
                    float x = tile.Right - 13 - (samples.Count - i - 1) * (tile.Width - 13) / (History.Capacity - 1f);
                    float y = bottom - (float)Math.Min(1, Math.Max(0, samples[i].Value / ceiling)) * height;
                    var next = new PointF(x, y);
                    if (last.IsEmpty) first = next;
                    else
                    {
                        float mid = (last.X + next.X) / 2;
                        trace.AddBezier(last, new PointF(mid, last.Y), new PointF(mid, next.Y), next);
                    }
                    last = next;
                }
            }
            g.Restore(saved);
        }

        private static void Network(Graphics g, Ink c, Rectangle box, Snapshot data)
        {
            Tile(g, c, box);
            bool offline = data == null || data.NetworkName == "Offline";
            string name = data == null ? "网络" : offline ? "未连接" : data.NetworkName;
            int x = box.Left, y = box.Top;
            Color tone = offline ? c.Muted : c.Cpu;
            using (var fill = new SolidBrush(c.HighContrast ? c.Card : tone))
                g.FillEllipse(fill, x + 13, y + 11, 32, 32);
            using (var pen = Stroke(c.HighContrast ? c.Text : Color.White, 1.4f))
            {
                g.DrawEllipse(pen, x + 20.5f, y + 18.5f, 17, 17);
                g.DrawEllipse(pen, x + 25.3f, y + 18.5f, 7.4f, 17);
                g.DrawLine(pen, x + 21, y + 27, x + 37, y + 27);
            }
            Text(g, name, x + 54, y + 8, 78, 21, 13, c.Text, true);
            Text(g, "网络", x + 54, y + 27, 78, 18, 11, c.Muted);
            using (var line = new Pen(c.HighContrast ? c.Text : Color.FromArgb(32, c.Text)))
                g.DrawLine(line, x + 136, y + 13, x + 136, y + 41);
            Rate(g, c, x + 151, y, true, data == null ? null : data.RxKbps);
            Rate(g, c, x + 248, y, false, data == null ? null : data.TxKbps);
        }

        private static void Rate(Graphics g, Ink c, int x, int y, bool download, double? speed)
        {
            int sign = download ? 1 : -1;
            using (var pen = Stroke(download ? c.Network : c.Cpu, 1.55f))
            {
                g.DrawLine(pen, x + 5, y + 18 - 4 * sign, x + 5, y + 18 + 4 * sign);
                g.DrawLines(pen, new[] { new Point(x + 2, y + 18 + sign), new Point(x + 5, y + 18 + 4 * sign), new Point(x + 8, y + 18 + sign) });
            }
            Text(g, download ? "下载" : "上传", x + 14, y + 9, 64, 18, 11, c.Muted);
            Text(g, Snapshot.Speed(speed), x, y + 25, 88, 20, 13, c.Text, true);
        }

        private static void DrawBattery(Graphics g, Ink c, string battery)
        {
            if (string.IsNullOrEmpty(battery) || !battery.EndsWith("%", StringComparison.Ordinal)) return;
            bool ac = battery.StartsWith("AC", StringComparison.Ordinal);
            string percent = battery.Substring(battery.LastIndexOf(' ') + 1);
            int level;
            if (!int.TryParse(percent.TrimEnd('%'), out level)) return;
            Text(g, percent, 194, 12, 47, 24, 12, c.Muted, true, true);
            using (var outline = SettingsUi.Round(new Rectangle(247, 18, 22, 12), 4))
            using (var pen = Stroke(c.Muted, 1.15f))
            {
                g.DrawPath(pen, outline);
                g.DrawLine(pen, 271, 22.5f, 271, 25.5f);
            }
            int fill = Math.Min(18, (int)Math.Round(18 * level / 100.0));
            if (fill > 0)
            {
                using (var path = SettingsUi.Round(new Rectangle(249, 20, fill, 8), 2))
                using (var brush = new SolidBrush(c.HighContrast ? c.Text : ac ? c.Network : level <= 15 ? Hex(0xff453a) : c.Muted))
                    g.FillPath(brush, path);
            }
            if (ac)
            {
                using (var bolt = new SolidBrush(c.HighContrast ? c.Card : Color.White))
                    g.FillPolygon(bolt, new[] { new Point(259,19), new Point(254,25), new Point(258,25), new Point(257,29), new Point(262,23), new Point(258,23) });
            }
        }
        private static Pen Stroke(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        private static void DrawChip(Graphics g, Color accent, int x, int y, bool cpu)
        {
            using (var pen = Stroke(accent, 1.5f))
            {
                if (cpu)
                {
                    using (var box = SettingsUi.Round(new Rectangle(x - 6, y - 6, 12, 12), 3)) g.DrawPath(pen, box);
                    g.DrawRectangle(pen, x - 2.4f, y - 2.4f, 4.8f, 4.8f);
                    for (int i = -3; i <= 3; i += 3)
                        foreach (int d in new[] { -1, 1 })
                        {
                            g.DrawLine(pen, x + i, y + d * 6, x + i, y + d * 8);
                            g.DrawLine(pen, x + d * 6, y + i, x + d * 8, y + i);
                        }
                }
                else
                {
                    using (var box = SettingsUi.Round(new Rectangle(x - 8, y - 5, 16, 10), 2)) g.DrawPath(pen, box);
                    for (int i = -4; i <= 4; i += 4) g.DrawLine(pen, x + i, y - 2, x + i, y + 1);
                    for (int i = -6; i <= 6; i += 3) g.DrawLine(pen, x + i, y + 5, x + i, y + 7);
                }
            }
        }

        internal static void DrawAction(Graphics g, Ink c, Rectangle bounds, bool close, bool hot, bool focus)
        {
            var state = g.Save();
            g.TranslateTransform(bounds.X, bounds.Y);
            g.ScaleTransform(bounds.Width / 28f, bounds.Height / 28f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color ground = hot ? Palette.Blend(c.Button, c.Text, .11) : c.Button;
            using (var fill = new SolidBrush(ground)) g.FillEllipse(fill, 0, 0, 28, 28);
            if (focus || c.HighContrast)
                using (var outline = new Pen(c.Cpu, 1.4f)) g.DrawEllipse(outline, 1, 1, 26, 26);
            using (var pen = Stroke(hot || c.HighContrast ? c.Text : c.Muted, 1.65f))
            {
                if (close)
                {
                    g.DrawLine(pen, 9.5f, 9.5f, 18.5f, 18.5f);
                    g.DrawLine(pen, 18.5f, 9.5f, 9.5f, 18.5f);
                }
                else
                {
                    g.DrawLine(pen, 7.5f, 11, 20.5f, 11);
                    g.DrawLine(pen, 7.5f, 17, 20.5f, 17);
                    using (var fill = new SolidBrush(ground))
                    {
                        g.FillEllipse(fill, 9, 9, 4, 4); g.DrawEllipse(pen, 9, 9, 4, 4);
                        g.FillEllipse(fill, 15, 15, 4, 4); g.DrawEllipse(pen, 15, 15, 4, 4);
                    }
                }
            }
            g.Restore(state);
        }

        private static float Text(Graphics g, string text, float x, float y, float width, float height, float size, Color color, bool strong = false, bool right = false)
        {
            bool chinese = false;
            foreach (char ch in text) if (ch >= 0x3400) { chinese = true; break; }
            string family = chinese ? "Microsoft YaHei UI" : strong ? "Segoe UI Semibold" : "Segoe UI";
            using (var font = new Font(family, size, chinese && strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormat.GenericTypographic) {
                Alignment = right ? StringAlignment.Far : StringAlignment.Near, LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(text, font, brush, new RectangleF(x, y, width, height), format);
                return g.MeasureString(text, font, int.MaxValue, format).Width;
            }
        }
    }
}
