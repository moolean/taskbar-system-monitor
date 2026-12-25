using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace TaskbarSystemMonitor
{
    internal enum ResourceView { Overview, Cpu, Memory, Download, Upload }

    internal static partial class ResourcePanel
    {
        internal static ResourceView ViewFor(string id)
        {
            switch (id)
            {
                case "Cpu": return ResourceView.Cpu;
                case "Memory": case "MemoryUsed": return ResourceView.Memory;
                case "Download": return ResourceView.Download;
                case "Upload": return ResourceView.Upload;
                default: return ResourceView.Overview;
            }
        }

        internal static string Title(ResourceView view)
        {
            switch (view)
            {
                case ResourceView.Cpu: return "CPU 使用率";
                case ResourceView.Memory: return "内存占用";
                case ResourceView.Download: return "下载速度";
                case ResourceView.Upload: return "上传速度";
                default: return "系统概览";
            }
        }

        private static void DrawDetail(Graphics g, Ink c, Snapshot data, History history, ResourceView view)
        {
            bool cpu = view == ResourceView.Cpu, ram = view == ResourceView.Memory;
            bool down = view == ResourceView.Download, traffic = down || view == ResourceView.Upload;
            Color accent = cpu ? c.Cpu : ram ? c.Memory : down ? c.Network : (c.Dark ? Hex(0x77b6ff) : Hex(0x4266de));
            if (c.HighContrast) accent = c.Text;
            var samples = history == null ? null : history.Series(view);
            double? current = data == null ? null : data.ReadingFor(view);
            double? peak = samples == null ? null : samples.Max();
            double? average = samples == null ? null : samples.Average();
            if (traffic)
            {
                int sign = down ? 1 : -1;
                using (var pen = Stroke(accent, 2.1f))
                {
                    g.DrawLine(pen, 28, 24 - 7 * sign, 28, 24 + 7 * sign);
                    g.DrawLines(pen, new[] { new Point(22, 24 + sign), new Point(28, 24 + 7 * sign), new Point(34, 24 + sign) });
                }
            }
            else DrawChip(g, accent, 28, 24, cpu);
            Text(g, Title(view), 45, 9, 170, 30, 16, c.Text, true);
            if (samples != null && peak.HasValue)
                Text(g, "最近 " + samples.Count(n => n.HasValue) + " 次采样", 164, 10, 107, 28, 11, c.Muted, false, true);

            var hero = new Rectangle(12, 48, 340, 124);
            Tile(g, c, hero);
            var value = traffic ? Snapshot.Speed(current) : Percent(current);
            int split = value.IndexOf(' ');
            string number = split < 0 ? value.TrimEnd('%') : value.Substring(0, split);
            string unit = !current.HasValue ? "" : traffic ? value.Substring(split + 1) : "%";
            float width = Text(g, number, 27, 51, 181, 56, 41, c.Text, true);
            Text(g, unit, 31 + width, 68, 61, 30, traffic ? 16 : 21, c.Muted, true);
            if (current.HasValue && !traffic)
            {
                // Show the scale at a glance even when the trace is almost flat.
                var ring = new Rectangle(298, 65, 33, 33);
                using (var track = Stroke(c.HighContrast ? c.Text : Color.FromArgb(39, accent), 4))
                    g.DrawEllipse(track, ring);
                if (current.Value > 0)
                    using (var stroke = Stroke(accent, 4))
                        g.DrawArc(stroke, ring, -90, (float)Math.Min(360, current.Value * 3.6));
            }
            else
            {
                string status = "等待采样";
                if (traffic && data != null)
                    status = data.NetworkName == "Offline" ? "未连接" : data.NetworkName;
                Text(g, status, 225, 67, 109, 26, 13, c.Muted, false, true);
            }
            if (samples != null && peak.HasValue)
            {
                using (var guide = new Pen(Color.FromArgb(24, c.Muted)) { DashPattern = new float[] { 3, 4 } })
                    g.DrawLine(guide, 14, 139, 350, 139);
                DrawChart(g, hero, samples, accent, c, 52, traffic ? Math.Max(1, peak.Value) : 100);
            }

            Tile(g, c, new Rectangle(12, 182, 340, 64));
            using (var divider = new Pen(c.HighContrast ? c.Text : Color.FromArgb(32, c.Text)))
                for (int x = 125; x <= 238; x += 113) g.DrawLine(divider, x, 199, x, 229);
            if (ram)
            {
                bool ready = data != null && data.TotalBytes > 0 && data.TotalBytes >= data.UsedBytes;
                Stat(g, c, 0, "已用", ready ? Capacity(data.UsedBytes) : "—");
                Stat(g, c, 1, "可用", ready ? Capacity(data.TotalBytes - data.UsedBytes) : "—");
                Stat(g, c, 2, "物理内存", ready ? Capacity(data.TotalBytes) : "—");
            }
            else if (cpu)
            {
                Stat(g, c, 0, "平均", Percent(average));
                Stat(g, c, 1, "峰值", Percent(peak));
                Stat(g, c, 2, "最低", Percent(samples == null ? null : samples.Min()));
            }
            else
            {
                Stat(g, c, 0, "平均", Snapshot.Speed(average));
                Stat(g, c, 1, "峰值", Snapshot.Speed(peak));
                Stat(g, c, 2, down ? "当前上传" : "当前下载", Snapshot.Speed(data == null ? null : down ? data.TxKbps : data.RxKbps));
            }
        }

        private static string Percent(double? value)
        {
            return value.HasValue ? value.Value.ToString("0", CultureInfo.InvariantCulture) + "%" : "—";
        }

        private static string Capacity(ulong bytes)
        {
            return (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";
        }

        private static void Stat(Graphics g, Ink c, int index, string label, string value)
        {
            int x = 28 + index * 113;
            Text(g, label, x, 190, 93, 20, 11.5f, c.Muted);
            Text(g, value, x, 210, 93, 25, value.Length > 9 ? 13 : 16, c.Text, true);
        }
    }
}
