using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ChocoButler
{
    // Streaming parser for the output of one `choco upgrade <pkg>` run.
    // Feed arbitrary chunks as they arrive; choco's download progress is not newline terminated
    // ("Progress: Downloading ffmpeg 9.1.0... 31%" is repeated back to back), so it is matched
    // with a regex on the buffer instead of being split into lines.
    public sealed class ChocoOutputParser
    {
        private static readonly Regex ProgressRegex = new(@"Progress: Downloading (?<name>\S+) (?<ver>\S+)\.\.\. (?<pct>\d*)%", RegexOptions.Compiled);
        private static readonly Regex FailureLineRegex = new(@"^\s-\s(?<name>\S+)\s-\s(?<reason>.+)$", RegexOptions.Compiled);
        private static readonly char[] LineBreaks = { '\r', '\n' };

        private readonly StringBuilder buffer = new();
        private bool inFailures;
        private int? lastPercent;
        private bool lastPercentValid;

        public IReadOnlyList<ChocoEvent> Feed(string chunk)
        {
            var events = new List<ChocoEvent>();
            buffer.Append(chunk);
            var text = buffer.ToString();

            // 1. Download progress anywhere in the buffer. Only the latest value per chunk is reported.
            DownloadProgress? lastProgress = null;
            var matches = ProgressRegex.Matches(text);
            if (matches.Count > 0)
            {
                foreach (Match m in matches)
                {
                    int? pct = m.Groups["pct"].Value.Length > 0 ? int.Parse(m.Groups["pct"].Value) : null;
                    lastProgress = new DownloadProgress(m.Groups["name"].Value, m.Groups["ver"].Value, pct);
                }
                text = ProgressRegex.Replace(text, "");
            }
            if (lastProgress != null && (!lastPercentValid || lastProgress.Percent != lastPercent))
            {
                lastPercent = lastProgress.Percent;
                lastPercentValid = true;
                events.Add(new PhaseChanged(UpgradePhase.Downloading, "Downloading"));
                events.Add(lastProgress);
            }

            // 2. Complete lines; the unterminated rest stays in the buffer.
            int lastBreak = text.LastIndexOfAny(LineBreaks);
            string rest = lastBreak >= 0 ? text.Substring(lastBreak + 1) : text;
            if (lastBreak >= 0)
            {
                foreach (var line in text.Substring(0, lastBreak + 1).Split(LineBreaks, System.StringSplitOptions.RemoveEmptyEntries))
                    ParseLine(line, events);
            }
            buffer.Clear();
            buffer.Append(rest);
            return events;
        }

        // Call when the process ended, to flush an unterminated last line
        public IReadOnlyList<ChocoEvent> Complete()
        {
            var events = new List<ChocoEvent>();
            var rest = buffer.ToString();
            buffer.Clear();
            if (rest.Trim().Length > 0) ParseLine(rest, events);
            return events;
        }

        private void ParseLine(string line, List<ChocoEvent> events)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) return;
            events.Add(new OutputLine(trimmed));

            if (inFailures)
            {
                var f = FailureLineRegex.Match(line);
                if (f.Success)
                    events.Add(new FailureReported(f.Groups["name"].Value, f.Groups["reason"].Value.Trim()));
                return;
            }
            if (trimmed == "Failures")
            {
                inFailures = true;
                return;
            }

            if (trimmed.StartsWith("Downloading package from source") || (trimmed.StartsWith("Downloading ") && !trimmed.StartsWith("Downloading package")))
                events.Add(new PhaseChanged(UpgradePhase.Downloading, trimmed));
            else if (trimmed.Contains("package files install completed") || trimmed.StartsWith("Extracting ") || (trimmed.StartsWith("Installing ") && !trimmed.StartsWith("Installing the following")) || trimmed.StartsWith("Running "))
                events.Add(new PhaseChanged(UpgradePhase.Installing, trimmed));
            else if (trimmed.StartsWith("ShimGen ") || trimmed.StartsWith("Removing extracted") || trimmed.StartsWith("Renaming "))
                events.Add(new PhaseChanged(UpgradePhase.Finalizing, trimmed));
        }
    }
}
