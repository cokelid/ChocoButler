using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ChocoButler
{
    public interface IChocoExecutor
    {
        // Runs `choco upgrade <package>` and returns the exit code.
        // When `abort` is cancelled the process is stopped and OperationCanceledException is thrown.
        Task<int> UpgradeAsync(string package, Action<ChocoEvent> onEvent, CancellationToken abort);
    }

    public sealed class ChocoProcess : IChocoExecutor
    {
        private readonly string chocoPath;
        private readonly TimeSpan ctrlCGrace;

        public ChocoProcess(string? chocoPath = null, TimeSpan? ctrlCGrace = null)
        {
            this.chocoPath = chocoPath ?? ChocoLocator.Resolve() ?? throw new FileNotFoundException("choco.exe not found in the Chocolatey install directory.");
            this.ctrlCGrace = ctrlCGrace ?? TimeSpan.FromSeconds(3);
        }

        public async Task<int> UpgradeAsync(string package, Action<ChocoEvent> onEvent, CancellationToken abort)
        {
            if (!ChocoLocator.ValidPackageName.IsMatch(package))
                throw new ArgumentException($"Invalid package name: {package}", nameof(package));

            var psi = new ProcessStartInfo(chocoPath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true, // closed right away: choco prompts must not wait for a console
                UseShellExecute = false,
                CreateNoWindow = true,
                // Never search the current directory for helper executables
                WorkingDirectory = Path.IsPathRooted(chocoPath) ? Path.GetDirectoryName(chocoPath)! : Environment.SystemDirectory
            };
            psi.ArgumentList.Add("upgrade");
            psi.ArgumentList.Add(package);
            psi.ArgumentList.Add("--yes");
            psi.ArgumentList.Add("--no-color");
            psi.ArgumentList.Add("--fail-on-not-installed"); // upgrade must never install a package that is not there yet

            using var process = new Process { StartInfo = psi };
            var parser = new ChocoOutputParser();
            var parserLock = new object();

            void Dispatch(string chunk)
            {
                lock (parserLock)
                {
                    foreach (var ev in parser.Feed(chunk)) onEvent(ev);
                }
            }

            process.Start();
            process.StandardInput.Close();
            var pumps = Task.WhenAll(Pump(process.StandardOutput, Dispatch), Pump(process.StandardError, Dispatch));

            using var registration = abort.Register(() => _ = StopAsync(process));
            await process.WaitForExitAsync().ConfigureAwait(false);
            await pumps.ConfigureAwait(false);
            lock (parserLock)
            {
                foreach (var ev in parser.Complete()) onEvent(ev);
            }

            abort.ThrowIfCancellationRequested();
            return process.ExitCode;
        }

        private static async Task Pump(StreamReader reader, Action<string> dispatch)
        {
            var buf = new char[512];
            int n;
            while ((n = await reader.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
                dispatch(new string(buf, 0, n));
        }

        // Hard abort: Ctrl-C first, then kill the whole process tree after a grace period.
        // Spike result: choco 2.7.5 ignores Ctrl-C while downloading/extracting, so the kill is the actual abort.
        private async Task StopAsync(Process process)
        {
            try
            {
                if (process.HasExited) return;
                ConsoleCtrl.SendCtrlC(process.Id);
                using var cts = new CancellationTokenSource(ctrlCGrace);
                try { await process.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { } // process already gone
        }
    }

    // Sends Ctrl-C to a console process from a process without a console of its own (WinExe).
    internal static class ConsoleCtrl
    {
        private static readonly object Gate = new();

        public static void SendCtrlC(int pid)
        {
            lock (Gate) // console attachment is process-wide
            {
                FreeConsole();
                if (!AttachConsole((uint)pid)) return;
                try
                {
                    SetConsoleCtrlHandler(IntPtr.Zero, true); // do not terminate ourselves
                    GenerateConsoleCtrlEvent(0 /* CTRL_C_EVENT */, 0);
                    Thread.Sleep(300); // let the event be delivered before detaching
                }
                finally
                {
                    FreeConsole();
                    SetConsoleCtrlHandler(IntPtr.Zero, false);
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint processId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool FreeConsole();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);
    }
}
