using ChocoButler;
using Xunit;

namespace ChocoButler.Tests
{
    // Sample text is modeled on real choco 2.7.5 output captured in spec/spike/
    public class ChocoOutputParserTests
    {
        [Fact]
        public void BackToBackProgressWithoutLineBreakIsParsed()
        {
            var parser = new ChocoOutputParser();
            var events = parser.Feed("Progress: Downloading ffmpeg 9.1.0... 31%Progress: Downloading ffmpeg 9.1.0... 32%");
            var progress = Assert.Single(events.OfType<DownloadProgress>());
            Assert.Equal(("ffmpeg", "9.1.0", 32), (progress.Package, progress.Version, progress.Percent));
        }

        [Fact]
        public void ProgressSplitAcrossChunksIsParsed()
        {
            var parser = new ChocoOutputParser();
            Assert.Empty(parser.Feed("Progress: Downloading ffm").OfType<DownloadProgress>());
            var progress = Assert.Single(parser.Feed("peg 9.1.0... 18%").OfType<DownloadProgress>());
            Assert.Equal(18, progress.Percent);
        }

        [Fact]
        public void EmptyPercentIsReportedAsNull()
        {
            var parser = new ChocoOutputParser();
            var progress = Assert.Single(parser.Feed("Progress: Downloading ffmpeg 9.1.0... %").OfType<DownloadProgress>());
            Assert.Null(progress.Percent);
        }

        [Fact]
        public void RepeatedPercentIsReportedOnce()
        {
            var parser = new ChocoOutputParser();
            Assert.Single(parser.Feed("Progress: Downloading ffmpeg 9.1.0... 5%").OfType<DownloadProgress>());
            Assert.Empty(parser.Feed("Progress: Downloading ffmpeg 9.1.0... 5%").OfType<DownloadProgress>());
        }

        [Fact]
        public void PhasesAreDetectedFromLines()
        {
            var parser = new ChocoOutputParser();
            var events = parser.Feed(
                "Installing the following packages:\r\nffmpeg\r\n" +
                "Downloading package from source 'https://community.chocolatey.org/api/v2/'\r\n" +
                "ffmpeg package files install completed. Performing other installation steps.\r\n" +
                "Extracting 64-bit a.7z to b...\r\n" +
                " ShimGen has successfully created a shim for ffmpeg.exe\r\n");
            var phases = events.OfType<PhaseChanged>().Select(p => p.Phase).ToList();
            Assert.Equal(new[] { UpgradePhase.Downloading, UpgradePhase.Installing, UpgradePhase.Installing, UpgradePhase.Finalizing }, phases);
        }

        [Fact]
        public void FailureReasonIsExtractedFromFailuresSection()
        {
            var parser = new ChocoOutputParser();
            var events = parser.Feed(
                "Chocolatey upgraded 0/1 packages. 1 packages failed.\r\n" +
                " See the log for details (C:\\x\\chocolatey.log).\r\n\r\n" +
                "Failures\r\n" +
                " - foo - foo not installed. The package was not found with the source(s) listed.\r\n");
            var failure = Assert.Single(events.OfType<FailureReported>());
            Assert.Equal("foo", failure.Package);
            Assert.StartsWith("foo not installed", failure.Reason);
        }

        [Fact]
        public void CompleteFlushesUnterminatedLastLine()
        {
            var parser = new ChocoOutputParser();
            Assert.Empty(parser.Feed("Extracting 64-bit a.7z"));
            Assert.Contains(parser.Complete(), e => e is PhaseChanged { Phase: UpgradePhase.Installing });
        }
    }
}
