using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace TaskbarSystemMonitor
{
    internal static class JsonData
    {
        internal static Dictionary<string, object> Parse(string value) { return new JavaScriptSerializer { MaxJsonLength = 2097152 }.Deserialize<Dictionary<string, object>>(value); }
        internal static Dictionary<string, object> Object(Dictionary<string, object> parent, string key) { object value; return parent != null && parent.TryGetValue(key, out value) ? value as Dictionary<string, object> : null; }
        internal static object Get(Dictionary<string, object> parent, string key) { object value; return parent != null && parent.TryGetValue(key, out value) ? value : null; }
        internal static string Text(Dictionary<string, object> parent, string key) { return Convert.ToString(Get(parent, key)); }
    }

    internal static class CodexQuota
    {
        internal static string FindExecutable(string selected)
        {
            if (!string.IsNullOrWhiteSpace(selected)) return Path.GetFullPath(selected);
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                try { string path = Path.Combine(folder.Trim('"'), "codex.exe"); if (File.Exists(path)) return path; } catch { }
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
            if (Directory.Exists(root))
            {
                var match = Directory.GetDirectories(root).Select(x => Path.Combine(x, "codex.exe")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (match != null) return match;
            }
            throw new InvalidOperationException("未找到 codex.exe，请在设置中指定本机 Codex 程序路径。");
        }
        internal static Reading Read(string selected)
        {
            string executable = FindExecutable(selected);
            if (!File.Exists(executable) || !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Codex 路径应指向本机 .exe 文件。");
            // A short-lived private stdio server reuses the CLI's normal sign-in.
            // No auth files are opened here, no threads are created, no resets used.
            return Parse(Request(executable));
        }
        private static Dictionary<string, object> Request(string executable)
        {
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(executable, "app-server --stdio")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                process.Start();
                // End the helper before disposing a reader that may still be
                // waiting for pipe EOF after a timeout.
                using (var output = process.StandardOutput)
                try
                {
                    // Drain stderr without storing account data. Only this worker
                    // owns the request, response, streams and child lifetime.
                    process.BeginErrorReadLine();
                    using (var input = process.StandardInput)
                        return QuotaProtocol.Exchange(output, input, 18000);
                }
                finally
                {
                    // Only terminate this private helper, never the desktop app.
                    if (!process.WaitForExit(1500))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { /* exited concurrently */ }
                        process.WaitForExit(1500);
                    }
                }
            }
        }
        internal static Reading Parse(Dictionary<string, object> data)
        {
            var buckets = JsonData.Object(data, "rateLimitsByLimitId");
            var main = JsonData.Object(buckets, "codex") ?? JsonData.Object(data, "rateLimits");
            var summary = Windows(main, false);
            var details = new List<string> { "以下为剩余额度；已用比例由服务端提供。" };
            if (buckets != null)
                foreach (var bucket in buckets)
                {
                    var value = bucket.Value as Dictionary<string, object>; if (value == null) continue;
                    string name = JsonData.Text(value, "limitName");
                    details.Add("\r\n" + (name.Length > 0 ? name : bucket.Key) + "\r\n" + string.Join("\r\n", Windows(value, true).ToArray()));
                }
            else details.AddRange(Windows(main, true));
            return new Reading(summary.Count == 0 ? "Unavailable" : string.Join(" · ", summary.ToArray()), string.Join("\r\n", details.ToArray()), summary.Count > 0);
        }
        private static List<string> Windows(Dictionary<string, object> bucket, bool detail)
        {
            var values = new List<string>();
            foreach (string key in new[] { "primary", "secondary" })
            {
                var window = JsonData.Object(bucket, key);
                if (window == null || JsonData.Get(window, "usedPercent") == null) continue;
                double remaining = Math.Max(0, Math.Min(100, 100 - Convert.ToDouble(JsonData.Get(window, "usedPercent"))));
                int minutes = Convert.ToInt32(JsonData.Get(window, "windowDurationMins") ?? 0);
                string name = minutes == 10080 ? "Week" : minutes == 300 ? "5h" : minutes > 0 ? minutes + "m" : "Now";
                string line = name + " " + remaining.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% left";
                if (detail && JsonData.Get(window, "resetsAt") != null)
                    line += " · 重置 " + new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(Convert.ToDouble(JsonData.Get(window, "resetsAt"))).LocalDateTime.ToString("MM-dd HH:mm");
                values.Add(line);
            }
            return values;
        }
    }
}
