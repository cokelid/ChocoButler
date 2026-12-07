using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ChocoButler
{
    public sealed record PackageRef(string Name, string FullName, string Current, string Available);

    public enum UpgradePhase
    {
        Starting,
        Downloading,
        Installing,
        Finalizing
    }

    public enum PackageOutcome
    {
        Succeeded,
        SucceededRebootRequired,
        Failed,
        Aborted,
        Skipped
    }

    public sealed record PackageResult(PackageRef Package, PackageOutcome Outcome, int? ExitCode, string? Message);

    public enum RunState
    {
        Idle,
        Running,
        CancelRequested, // soft: current package is finished, the rest is skipped
        Aborting,        // hard: current choco process is stopped
        Finished
    }

    // Events parsed from the choco output of a single package
    public abstract record ChocoEvent;
    public sealed record DownloadProgress(string Package, string Version, int? Percent) : ChocoEvent;
    public sealed record PhaseChanged(UpgradePhase Phase, string Detail) : ChocoEvent;
    public sealed record FailureReported(string Package, string Reason) : ChocoEvent;
    public sealed record OutputLine(string Text) : ChocoEvent;

    // Progress of the whole run as seen by the UI
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(RunStateChanged), "state")]
    [JsonDerivedType(typeof(PackageStarted), "started")]
    [JsonDerivedType(typeof(PackageProgress), "progress")]
    [JsonDerivedType(typeof(PackageFinished), "finished")]
    [JsonDerivedType(typeof(RunFinished), "done")]
    public abstract record UpgradeEvent;
    public sealed record RunStateChanged(RunState State) : UpgradeEvent;
    public sealed record PackageStarted(int Index, int Total, PackageRef Package) : UpgradeEvent;
    public sealed record PackageProgress(PackageRef Package, UpgradePhase Phase, int? Percent, string Detail) : UpgradeEvent;
    public sealed record PackageFinished(int Index, int Total, PackageResult Result) : UpgradeEvent;
    public sealed record RunFinished(IReadOnlyList<PackageResult> Results) : UpgradeEvent;
}
