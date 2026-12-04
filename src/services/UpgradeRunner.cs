using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ChocoButler
{
    // Runs the packages one after another. No UI dependency; events may be raised on any thread.
    // RequestCancel(): 1st call = soft (finish the current package, skip the rest),
    //                  2nd call = hard (abort the running choco process).
    // A failed package never stops the run.
    public sealed class UpgradeRunner
    {
        private readonly IChocoExecutor executor;
        private readonly object gate = new();
        private readonly CancellationTokenSource abortCts = new();
        private RunState state = RunState.Idle;

        public UpgradeRunner(IChocoExecutor executor)
        {
            this.executor = executor;
        }

        public event Action<UpgradeEvent>? Event;

        public RunState State
        {
            get { lock (gate) return state; }
        }

        public RunState RequestCancel()
        {
            RunState newState;
            lock (gate)
            {
                switch (state)
                {
                    case RunState.Running:
                        state = RunState.CancelRequested;
                        break;
                    case RunState.CancelRequested:
                        state = RunState.Aborting;
                        break;
                    default:
                        return state;
                }
                newState = state;
            }
            Raise(new RunStateChanged(newState));
            if (newState == RunState.Aborting) abortCts.Cancel();
            return newState;
        }

        public async Task<IReadOnlyList<PackageResult>> RunAsync(IReadOnlyList<PackageRef> packages)
        {
            lock (gate)
            {
                if (state != RunState.Idle) throw new InvalidOperationException("Runner can only be used once.");
                state = RunState.Running;
            }
            Raise(new RunStateChanged(RunState.Running));

            var results = new List<PackageResult>();
            for (int i = 0; i < packages.Count; i++)
            {
                var package = packages[i];
                if (State is RunState.CancelRequested or RunState.Aborting)
                {
                    results.Add(new PackageResult(package, PackageOutcome.Skipped, null, "Skipped (cancelled)."));
                    continue;
                }

                Raise(new PackageStarted(i, packages.Count, package));
                var result = await RunPackageAsync(package).ConfigureAwait(false);
                results.Add(result);
                Raise(new PackageFinished(i, packages.Count, result));
            }

            lock (gate) state = RunState.Finished;
            Raise(new RunStateChanged(RunState.Finished));
            Raise(new RunFinished(results));
            return results;
        }

        private async Task<PackageResult> RunPackageAsync(PackageRef package)
        {
            string? failureReason = null;
            void OnChocoEvent(ChocoEvent ev)
            {
                switch (ev)
                {
                    case DownloadProgress d:
                        Raise(new PackageProgress(package, UpgradePhase.Downloading, d.Percent, "Downloading"));
                        break;
                    case PhaseChanged p:
                        Raise(new PackageProgress(package, p.Phase, null, p.Detail));
                        break;
                    case FailureReported f:
                        failureReason ??= f.Reason;
                        break;
                }
            }

            try
            {
                int exitCode = await executor.UpgradeAsync(package.Name, OnChocoEvent, abortCts.Token).ConfigureAwait(false);
                var (outcome, message) = ExitCodeInterpreter.Interpret(exitCode);
                if (outcome == PackageOutcome.Failed && failureReason != null) message = failureReason;
                return new PackageResult(package, outcome, exitCode, message);
            }
            catch (OperationCanceledException)
            {
                return new PackageResult(package, PackageOutcome.Aborted, null,
                    "Aborted. The package may be left in an inconsistent state; reinstall it with `choco upgrade --force`.");
            }
            catch (Exception ex)
            {
                return new PackageResult(package, PackageOutcome.Failed, null, ex.Message);
            }
        }

        private void Raise(UpgradeEvent ev)
        {
            Event?.Invoke(ev);
        }
    }
}
