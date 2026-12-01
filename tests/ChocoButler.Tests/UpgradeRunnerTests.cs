using ChocoButler;
using Xunit;

namespace ChocoButler.Tests
{
    public class UpgradeRunnerTests
    {
        private static PackageRef Pkg(string name) => new(name, name, "1", "2");

        private sealed class FakeExecutor : IChocoExecutor
        {
            public Func<string, Action<ChocoEvent>, CancellationToken, Task<int>> Behavior { get; set; } = (_, _, _) => Task.FromResult(0);
            public List<string> Started { get; } = new();

            public Task<int> UpgradeAsync(string package, Action<ChocoEvent> onEvent, CancellationToken abort)
            {
                Started.Add(package);
                return Behavior(package, onEvent, abort);
            }
        }

        [Fact]
        public async Task FailedPackageDoesNotStopTheRun()
        {
            var exec = new FakeExecutor
            {
                Behavior = (name, onEvent, _) =>
                {
                    if (name == "b")
                    {
                        onEvent(new FailureReported("b", "boom"));
                        return Task.FromResult(1);
                    }
                    return Task.FromResult(0);
                }
            };
            var results = await new UpgradeRunner(exec).RunAsync(new[] { Pkg("a"), Pkg("b"), Pkg("c") });

            Assert.Equal(new[] { PackageOutcome.Succeeded, PackageOutcome.Failed, PackageOutcome.Succeeded }, results.Select(r => r.Outcome));
            Assert.Equal("boom", results[1].Message);
            Assert.Equal(new[] { "a", "b", "c" }, exec.Started);
        }

        [Fact]
        public async Task RebootExitCodeCountsAsSuccessWithHint()
        {
            var exec = new FakeExecutor { Behavior = (_, _, _) => Task.FromResult(3010) };
            var results = await new UpgradeRunner(exec).RunAsync(new[] { Pkg("a") });
            Assert.Equal(PackageOutcome.SucceededRebootRequired, results[0].Outcome);
        }

        [Fact]
        public async Task SoftCancelFinishesCurrentPackageAndSkipsTheRest()
        {
            var gate = new TaskCompletionSource<int>();
            var exec = new FakeExecutor { Behavior = (_, _, _) => gate.Task };
            var runner = new UpgradeRunner(exec);
            var run = runner.RunAsync(new[] { Pkg("a"), Pkg("b"), Pkg("c") });

            Assert.Equal(RunState.CancelRequested, runner.RequestCancel());
            gate.SetResult(0);
            var results = await run;

            Assert.Equal(new[] { PackageOutcome.Succeeded, PackageOutcome.Skipped, PackageOutcome.Skipped }, results.Select(r => r.Outcome));
            Assert.Equal(new[] { "a" }, exec.Started);
            Assert.Equal(RunState.Finished, runner.State);
        }

        [Fact]
        public async Task SecondCancelAbortsTheRunningProcess()
        {
            var exec = new FakeExecutor
            {
                Behavior = async (_, _, abort) =>
                {
                    await Task.Delay(Timeout.Infinite, abort);
                    return 0;
                }
            };
            var runner = new UpgradeRunner(exec);
            var run = runner.RunAsync(new[] { Pkg("a"), Pkg("b") });

            runner.RequestCancel();
            Assert.Equal(RunState.Aborting, runner.RequestCancel());
            var results = await run;

            Assert.Equal(new[] { PackageOutcome.Aborted, PackageOutcome.Skipped }, results.Select(r => r.Outcome));
        }

        [Fact]
        public async Task ExecutorExceptionBecomesFailedResult()
        {
            var exec = new FakeExecutor { Behavior = (_, _, _) => throw new InvalidOperationException("no choco") };
            var results = await new UpgradeRunner(exec).RunAsync(new[] { Pkg("a"), Pkg("b") });
            Assert.All(results, r => Assert.Equal(PackageOutcome.Failed, r.Outcome));
            Assert.Equal("no choco", results[0].Message);
        }

        [Fact]
        public async Task EventsReportProgressAndCounter()
        {
            var exec = new FakeExecutor
            {
                Behavior = (_, onEvent, _) =>
                {
                    onEvent(new DownloadProgress("a", "2", 40));
                    return Task.FromResult(0);
                }
            };
            var runner = new UpgradeRunner(exec);
            var events = new List<UpgradeEvent>();
            runner.Event += events.Add;
            await runner.RunAsync(new[] { Pkg("a"), Pkg("b") });

            Assert.Contains(events, e => e is PackageStarted { Index: 1, Total: 2 });
            Assert.Contains(events, e => e is PackageProgress { Percent: 40, Phase: UpgradePhase.Downloading });
            Assert.IsType<RunFinished>(events[^1]);
        }
    }
}
