using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Taskbar System Monitor")]
[assembly: System.Reflection.AssemblyCompany("moolean")]
[assembly: System.Reflection.AssemblyProduct("Taskbar System Monitor")]
[assembly: System.Reflection.AssemblyVersion("3.13.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.13.0.0")]

namespace TaskbarSystemMonitor
{
    internal static class Program
    {
        internal const string MutexName = "Local\\TaskbarSystemMonitor.moolean";
        internal const string ExitEvent = "Local\\TaskbarSystemMonitor.moolean.ExitV2";
        internal const string ShowEvent = "Local\\TaskbarSystemMonitor.moolean.ShowV2";
        internal const string ActionEvent = "Local\\TaskbarSystemMonitor.moolean.Action.";
        internal static readonly string[] Actions = { "Codex", "Ip", "Tracks", "Settings" };
        internal static string RequestedAction(string[] args)
        { string action = Array.Find(args, x => x.StartsWith("--module=", StringComparison.Ordinal)); return action != null && Array.IndexOf(Actions, action.Substring(9)) >= 0 ? action.Substring(9) : null; }

        internal static bool RestoreRequested(string[] args)
        {
            return args.Length == 0 || Array.IndexOf(args, "--restore") >= 0;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string startupAction = Array.Find(args, x => x.StartsWith("--startup-control=", StringComparison.Ordinal));
            if (startupAction != null)
            {
                string report = Array.Find(args, x => x.StartsWith("--startup-report=", StringComparison.Ordinal));
                return Startup.Control(startupAction.Substring(18), report == null ? null : report.Substring(17));
            }
            if (Array.IndexOf(args, "--exit") >= 0) { TrySignal(ExitEvent); return 0; }
            string requestedPid = Array.Find(args, x => x.StartsWith("--wait-for-bar=", StringComparison.Ordinal));
            if (requestedPid != null)
            {
                int pid;
                if (!int.TryParse(requestedPid.Substring(15), out pid) || pid <= 0) return 31;
                return !Settings.Load(Settings.DefaultPath).Dock || BarReadiness.Wait(pid, 12000) ? 0 : 32;
            }
            string mouseReport = Array.Find(args, x => x.StartsWith("--mouse-test=", StringComparison.Ordinal));
            if (mouseReport != null)
            {
                var reading = LogitechBattery.Read(Settings.Load(Settings.DefaultPath).MouseName).Reading;
                File.WriteAllText(mouseReport.Substring(13), reading.Short + "\r\n" + reading.FullDetails);
                return reading.Available ? 0 : 27;
            }
            bool enableCity = Array.IndexOf(args, "--enable-exit-city") >= 0;
            if (enableCity || Array.IndexOf(args, "--enable-mouse-battery") >= 0)
            {
                bool acquired;
                using (var mutex = new Mutex(true, MutexName, out acquired))
                {
                    if (!acquired) return 21; // Never race an open notes/settings editor.
                    try { if (enableCity) Settings.EnableExitCity(Settings.DefaultPath); else Settings.EnableMouseBattery(Settings.DefaultPath); return 0; }
                    catch (Exception error) { Log.Error(error); return 28; }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Array.IndexOf(args, "--self-test") >= 0)
                return SelfTests.Run(args);
            string sourceReport = Array.Find(args, x => x.StartsWith("--codex-test=", StringComparison.OrdinalIgnoreCase));
            if (sourceReport != null)
            {
                try { Reading quota = CodexQuota.Read(""); File.WriteAllText(sourceReport.Substring(13), quota.Short + "\r\n" + quota.FullDetails); return quota.Available ? 0 : 22; }
                catch (Exception error) { File.WriteAllText(sourceReport.Substring(13), InfoHub.SafeError(error)); return 22; }
            }
            string desktopReport = Array.Find(args, x => x.StartsWith("--appbar-test=", StringComparison.OrdinalIgnoreCase));
            string workReport = Array.Find(args, x => x.StartsWith("--work-test=", StringComparison.OrdinalIgnoreCase));
            string notePreview = Array.Find(args, x => x.StartsWith("--work-preview=", StringComparison.Ordinal));
            if (notePreview != null)
            {
                try { WorkTests.Preview(notePreview.Substring(15)); return 0; }
                catch (Exception error) { File.WriteAllText(notePreview.Substring(15) + ".txt", error.ToString()); return 25; }
            }
            string barSample = Array.Find(args, x => x.StartsWith("--bar-sample=", StringComparison.OrdinalIgnoreCase));
            if (barSample != null) return WorkTests.BarSample(barSample.Substring(13), Array.IndexOf(args, "--dark") >= 0);
            if (workReport != null)
            {
                try
                {
                    var demo = WorkTests.Demo(); if (Array.IndexOf(args, "--dark") >= 0) demo.Theme = "Dark";
                    using (var form = new WorkForm(demo, delegate { return true; }))
                    {
                        form.Text += " · 示例检查（不写入配置）";
                        // Keep inspection stable while developer tools take focus;
                        // the same non-topmost pin is available in the real panel.
                        form.KeepOpen = true;
                        form.ShowInTaskbar = true; // Expose only the sample to desktop inspection tools.
                        form.ShowDialog();
                    }
                    File.WriteAllText(workReport.Substring(12), "PASS: keyword workspace closed; no real configuration was written."); return 0;
                }
                catch (Exception error) { File.WriteAllText(workReport.Substring(12), error.ToString()); return 25; }
            }
            string settingsReport = Array.Find(args, x => x.StartsWith("--settings-test=", StringComparison.OrdinalIgnoreCase));
            if (settingsReport != null)
            {
                try
                {
                    bool workSample = Array.IndexOf(args, "--work-sample") >= 0;
                    bool mouseSample = Array.IndexOf(args, "--mouse-sample") >= 0;
                    var sampleSettings = workSample ? WorkTests.Demo() : new Settings { FirstRun = false };
                    if (mouseSample) sampleSettings.Items.Insert(4, "MouseBattery");
                    if (Array.IndexOf(args, "--dark") >= 0) sampleSettings.Theme = "Dark";
                    using (var form = new SettingsForm(sampleSettings, workSample ? "Tracks" : mouseSample ? "Connections" : null))
                    {
                        File.WriteAllText(settingsReport.Substring(16), "Settings constructed; waiting for the dialog to close.");
                        form.ShowDialog();
                        File.WriteAllText(settingsReport.Substring(16), "PASS: settings dialog opened and closed without saving real configuration.");
                    }
                    return 0;
                }
                catch (Exception error) { File.WriteAllText(settingsReport.Substring(16), error.ToString()); return 24; }
            }

            using (var mutex = new Mutex(false, MutexName))
            {
                if (!Acquire(mutex, 0))
                {
                    if (desktopReport != null) return 21;
                    if (Array.IndexOf(args, "--startup") >= 0) return 0;
                    string action = RequestedAction(args);
                    string endpoint = action != null ? ActionEvent + action : RestoreRequested(args) ? ActionEvent + "Restore" : ShowEvent;
                    // A double click can race both cold startup (no IPC yet)
                    // and shutdown (IPC gone but mutex not yet released).
                    for (int i = 0; ; i++)
                    {
                        if (TrySignal(endpoint)) return 0;
                        if (Acquire(mutex, 100)) break;
                        if (i == 29) return 21;
                    }
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    var fault = e.ExceptionObject as Exception;
                    if (fault != null) Log.Info("Unhandled " + fault.GetType().FullName + ": " + fault.StackTrace);
                };
                try
                {
                    if (desktopReport != null) return DesktopTests.Run(desktopReport.Substring(14));
                    Log.Info("Monitor starting " + Application.ProductVersion + (Array.IndexOf(args, "--startup") >= 0 ? " via Windows startup." : "."));
                    using (var context = new MonitorContext(args)) Application.Run(context);
                }
                catch (Exception error)
                {
                    Log.Error(error);
                    if (RestoreRequested(args))
                        MessageBox.Show("无法启动任务栏监控。请查看 " + Path.Combine(AppPaths.DirectoryPath, "error.log"), "任务栏监控", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
                finally { mutex.ReleaseMutex(); }
            }
            // Only reached after the normal message loop returned, editor saves
            // completed, all windows were disposed and the mutex was released.
            // Do not leave the logon task occupied by a non-UI foreground thread.
            Log.Info("Monitor exited normally. PID " + System.Diagnostics.Process.GetCurrentProcess().Id);
            Environment.Exit(0);
            return 0;
        }

        private static bool Acquire(Mutex mutex, int timeout)
        {
            try { return mutex.WaitOne(timeout); }
            catch (AbandonedMutexException) { return true; }
        }

        private static bool TrySignal(string name)
        {
            try { using (var signal = EventWaitHandle.OpenExisting(name)) return signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }
    }

    internal static class Log
    {
        internal static void Info(string text)
        {
            try
            {
                string folder = AppPaths.DirectoryPath;
                Directory.CreateDirectory(folder); File.AppendAllText(Path.Combine(folder, "runtime.log"), DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch { }
        }
        internal static void Error(Exception error)
        {
            try
            {
                string folder = AppPaths.DirectoryPath;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "error.log");
                if (File.Exists(path) && new FileInfo(path).Length > 262144) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + error + Environment.NewLine);
            }
            catch
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "TaskbarSystemMonitor-error.log"), DateTime.Now.ToString("s") + " " + error + Environment.NewLine); }
                catch { /* Logging must not prevent shell cleanup. */ }
            }
        }
    }
}
