using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ChocoButler
{
    // UI side of an upgrade run: starts the elevated worker (one UAC prompt), reads its events from the pipe
    // and raises them on the thread that created the session.
    public sealed class UpgradeSession : IDisposable
    {
        private readonly IReadOnlyList<PackageRef> packages;
        private readonly SynchronizationContext? context = SynchronizationContext.Current;
        private readonly string pipeName = "ChocoButler-" + Guid.NewGuid().ToString("N");
        private readonly object writeLock = new();
        private readonly PackageResult?[] results;
        private Process? worker;
        private NamedPipeClientStream? client;
        private StreamWriter? writer;
        private int pendingCancels;
        private bool finishedRaised;
        private bool disposed;

        private readonly string workerPath;

        public UpgradeSession(IReadOnlyList<PackageRef> packages, string? workerPath = null)
        {
            this.packages = packages;
            this.workerPath = workerPath ?? Environment.ProcessPath!;
            results = new PackageResult?[packages.Count];
        }

        public event Action<UpgradeEvent>? Event;

        // Starts the elevated worker. Throws Win32Exception with NativeErrorCode 1223 when the UAC prompt is declined.
        public void Start(bool elevate = true)
        {
            var sid = WindowsIdentity.GetCurrent().User!.Value;
            worker = Process.Start(new ProcessStartInfo(workerPath)
            {
                Arguments = UpgradeWorker.BuildArguments(pipeName, sid, Environment.ProcessId, packages.Select(p => p.Name)),
                UseShellExecute = elevate,
                Verb = elevate ? "runas" : ""
            });
        }

        public void RequestCancel()
        {
            lock (writeLock)
            {
                if (writer == null) { pendingCancels++; return; }
                try { writer.WriteLine(UpgradeWire.CancelCommand); }
                catch (IOException) { }
            }
        }

        // Connects to the worker and pumps events until the run is finished.
        public async Task PumpAsync()
        {
            try
            {
                client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                if (!await ConnectAsync().ConfigureAwait(false))
                {
                    FinishUnexpectedly("Could not connect to the upgrade worker.");
                    return;
                }
                if (!PipePeer.ServerIsWorker(client, WorkerPid()))
                {
                    client.Dispose();
                    FinishUnexpectedly("The pipe is not served by the upgrade worker.");
                    return;
                }

                var w = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
                lock (writeLock)
                {
                    writer = w;
                    for (; pendingCancels > 0; pendingCancels--) w.WriteLine(UpgradeWire.CancelCommand);
                }

                using var reader = new StreamReader(client, Encoding.UTF8);
                string? line;
                while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                {
                    var ev = UpgradeWire.Deserialize(line);
                    if (ev != null) Raise(ev);
                }
                FinishUnexpectedly("The upgrade worker ended unexpectedly.");
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
                if (!disposed) FinishUnexpectedly("The connection to the upgrade worker was lost.");
            }
            catch (Exception ex)
            {
                // Never leave the UI without RunFinished, or the progress window cannot be closed (e.g. JsonException on a bad line)
                if (!disposed) FinishUnexpectedly($"Unexpected error in the upgrade session: {ex.Message}");
            }
        }

        // Known if ShellExecute returned the process handle; not guaranteed for an elevated process
        private int? WorkerPid()
        {
            try { return worker?.Id; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
        }

        private async Task<bool> ConnectAsync()
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < deadline)
            {
                if (worker is { HasExited: true }) return false;
                try
                {
                    using var cts = new CancellationTokenSource(500);
                    await client!.ConnectAsync(cts.Token).ConfigureAwait(false);
                    return true;
                }
                catch (OperationCanceledException) { }
                catch (TimeoutException) { }
            }
            return false;
        }

        // The pipe ended without RunFinished: report what is left as failed so the UI can finish cleanly.
        private void FinishUnexpectedly(string message)
        {
            if (finishedRaised) return;
            var list = new List<PackageResult>();
            for (int i = 0; i < packages.Count; i++)
                list.Add(results[i] ?? new PackageResult(packages[i], PackageOutcome.Failed, null, message));
            Raise(new RunStateChanged(RunState.Finished));
            Raise(new RunFinished(list));
        }

        private void Raise(UpgradeEvent ev)
        {
            if (ev is PackageFinished { Index: >= 0 } pf && pf.Index < results.Length) results[pf.Index] = pf.Result;
            if (ev is RunFinished) finishedRaised = true;
            if (context != null) context.Post(_ => Event?.Invoke(ev), null);
            else Event?.Invoke(ev);
        }

        public void Dispose()
        {
            disposed = true;
            try { client?.Dispose(); } catch (IOException) { }
            worker?.Dispose();
        }
    }
}
