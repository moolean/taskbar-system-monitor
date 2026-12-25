using System;
using System.IO;
using System.Threading.Tasks;

namespace TaskbarSystemMonitor
{
    internal static class QuotaProtocolTests
    {
        private const string Ready = "{\"id\":1,\"result\":{}}\n";
        private const string Result = "{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":12}}}}\n";

        private sealed class DelayedReader : TextReader
        {
            internal readonly TaskCompletionSource<string> Reply = new TaskCompletionSource<string>();
            private bool initialized;
            public override Task<string> ReadLineAsync()
            {
                if (initialized) return Reply.Task;
                initialized = true;
                return Task.FromResult(Ready);
            }
        }

        internal static void Run()
        {
            string messages = "{\"method\":\"notice\"}\n" + Ready + Ready + Result + "bad trailing data\n";
            using (var input = new StringWriter())
            {
                var quota = CodexQuota.Parse(QuotaProtocol.Exchange(new StringReader(messages), input, 5000));
                string[] sent = input.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Require(quota.Short == "Now 88% left" && sent.Length == 3 && sent[2].Contains("account/rateLimits/read"));
            }
            foreach (string data in new[] { "", Ready, "not json\n", Ready + "{\"id\":2,\"error\":{\"message\":\"private\"}}\n" })
            {
                bool failed = false;
                try { QuotaProtocol.Exchange(new StringReader(data), TextWriter.Null, 5000); }
                catch (InvalidOperationException error) { failed = !error.Message.Contains("private"); }
                Require(failed);
            }
            // Reproduce the former process-fatal race: EOF or a valid reply
            // arrives after timeout and after the request writer is disposed.
            foreach (string late in new[] { null, Result })
            {
                var reader = new DelayedReader();
                bool expired = false;
                using (var writer = new StringWriter())
                {
                    try { QuotaProtocol.Exchange(reader, writer, 30); }
                    catch (TimeoutException) { expired = true; }
                }
                Require(expired);
                reader.Reply.SetResult(late);
                Require(QuotaProtocol.Exchange(new StringReader(Ready + Result), TextWriter.Null, 5000) != null);
            }
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Quota protocol regression.");
        }
    }
}
