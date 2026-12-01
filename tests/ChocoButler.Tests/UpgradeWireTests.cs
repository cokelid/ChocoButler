using ChocoButler;
using Xunit;

namespace ChocoButler.Tests
{
    public class UpgradeWireTests
    {
        private static readonly PackageRef Pkg = new("git", "Git", "1", "2");

        [Fact]
        public void AllEventTypesSurviveTheRoundTrip()
        {
            UpgradeEvent[] events =
            {
                new RunStateChanged(RunState.CancelRequested),
                new PackageStarted(1, 3, Pkg),
                new PackageProgress(Pkg, UpgradePhase.Downloading, 42, "Downloading"),
                new PackageProgress(Pkg, UpgradePhase.Installing, null, "Extracting"),
                new PackageFinished(1, 3, new PackageResult(Pkg, PackageOutcome.Failed, 1603, "boom")),
                new RunFinished(new[] { new PackageResult(Pkg, PackageOutcome.Skipped, null, null) })
            };
            foreach (var ev in events)
            {
                var line = UpgradeWire.Serialize(ev);
                Assert.DoesNotContain('\n', line);
                var back = UpgradeWire.Deserialize(line);
                Assert.IsType(ev.GetType(), back);
            }
        }

        [Fact]
        public void ValuesArePreserved()
        {
            var back = (PackageFinished)UpgradeWire.Deserialize(UpgradeWire.Serialize(
                new PackageFinished(2, 5, new PackageResult(Pkg, PackageOutcome.SucceededRebootRequired, 3010, "reboot"))))!;
            Assert.Equal(2, back.Index);
            Assert.Equal(PackageOutcome.SucceededRebootRequired, back.Result.Outcome);
            Assert.Equal(3010, back.Result.ExitCode);
            Assert.Equal("Git", back.Result.Package.FullName);
        }

        [Fact]
        public void WorkerRejectsInvalidArguments()
        {
            Assert.Equal(2, UpgradeWorker.Run(new[] { UpgradeWorker.Switch, "--pipe", "p", "--user-sid", "S-1-1-0", "--packages", "ok,bad name;calc" }));
            Assert.Equal(2, UpgradeWorker.Run(new[] { UpgradeWorker.Switch, "--pipe", "p", "--user-sid", "S-1-1-0" }));
        }
    }
}
