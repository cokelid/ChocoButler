namespace ChocoButler
{
    // Maps choco exit codes (see TrayAppContext before the per-package upgrade) to a per-package outcome
    public static class ExitCodeInterpreter
    {
        public static (PackageOutcome Outcome, string Message) Interpret(int exitCode)
        {
            return exitCode switch
            {
                0 => (PackageOutcome.Succeeded, "Upgrade completed successfully."),
                3010 => (PackageOutcome.SucceededRebootRequired, "Upgrade successful. Reboot required. (Exit code 3010)"),
                1641 => (PackageOutcome.SucceededRebootRequired, "Upgrade successful. Reboot initiated. (Exit code 1641)"),
                350 => (PackageOutcome.Failed, "Pending reboot detected, no action has occurred. (Exit code 350)"),
                1604 => (PackageOutcome.Failed, "Install suspended, incomplete. (Exit code 1604)"),
                -999 => (PackageOutcome.Failed, "Cancelled. Admin rights required! (Exit code -999)"),
                -1 => (PackageOutcome.Failed, "Error occurred during upgrade. Update manually. (Exit code -1)"),
                _ => (PackageOutcome.Failed, $"Unknown error. Exit code: {exitCode}. Open Log File for details (under Advanced menu)")
            };
        }
    }
}
