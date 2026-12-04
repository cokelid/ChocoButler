namespace ChocoButler
{
    // Maps choco exit codes (see TrayAppContext before the per-package upgrade) to a per-package outcome
    public static class ExitCodeInterpreter
    {
        public static (PackageOutcome Outcome, string Message) Interpret(int exitCode)
        {
            return exitCode switch
            {
                0 => (PackageOutcome.Succeeded, Loc.T("Exit.Success")),
                3010 => (PackageOutcome.SucceededRebootRequired, Loc.T("Exit.3010")),
                1641 => (PackageOutcome.SucceededRebootRequired, Loc.T("Exit.1641")),
                350 => (PackageOutcome.Failed, Loc.T("Exit.350")),
                1604 => (PackageOutcome.Failed, Loc.T("Exit.1604")),
                -999 => (PackageOutcome.Failed, Loc.T("Exit.Minus999")),
                -1 => (PackageOutcome.Failed, Loc.T("Exit.Minus1")),
                _ => (PackageOutcome.Failed, Loc.T("Exit.Unknown", exitCode))
            };
        }
    }
}
