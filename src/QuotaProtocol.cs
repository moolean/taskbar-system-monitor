using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace TaskbarSystemMonitor
{
    // Each exchange runs on an InfoHub worker. No process output callback can
    // outlive a disposable signal or write to a previous request's stdin.
    internal static class QuotaProtocol
    {
        internal static Dictionary<string, object> Exchange(TextReader output, TextWriter input, int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            input.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"taskbar_monitor\",\"title\":\"Taskbar Monitor\",\"version\":\"" + typeof(QuotaProtocol).Assembly.GetName().Version.ToString(3) + "\"}}}");
            input.Flush();
            ReadReply(output, "1", clock, timeoutMs);
            input.WriteLine("{\"method\":\"initialized\"}");
            input.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\"}");
            input.Flush();
            return ReadReply(output, "2", clock, timeoutMs);
        }

        private static Dictionary<string, object> ReadReply(TextReader output, string expected, Stopwatch clock, int timeoutMs)
        {
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                var line = output.ReadLineAsync();
                int remaining = (int)Math.Max(0, timeoutMs - clock.ElapsedMilliseconds);
                if (!line.Wait(remaining)) break;
                if (line.Result == null) throw new InvalidOperationException("Codex 服务已断开，未返回额度。");
                Dictionary<string, object> message;
                try { message = JsonData.Parse(line.Result); }
                catch (ArgumentException) { throw new InvalidOperationException("Codex 返回了无法解析的数据。"); }
                if (JsonData.Text(message, "id") != expected || JsonData.Get(message, "method") != null) continue;
                if (JsonData.Object(message, "error") != null)
                    throw new InvalidOperationException("无法读取 Codex 额度，请确认 CLI 已登录同一 ChatGPT 账户。");
                var result = JsonData.Object(message, "result");
                if (result == null) throw new InvalidOperationException("Codex 服务未返回有效结果。");
                return result;
            }
            throw new TimeoutException("Codex 额度读取超时，稍后重试。");
        }
    }
}
