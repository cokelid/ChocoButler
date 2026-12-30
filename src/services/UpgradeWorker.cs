using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ChocoButler
{
    // Elevated process: ChocoButler.exe --upgrade-worker --pipe <name> --user-sid <sid> --parent-pid <pid> --lang <code> --packages a,b,c
    // Runs the packages with UpgradeRunner and streams the events to the UI process over a named pipe.
    // The package list is fixed by the command line; the pipe only accepts "cancel".
    public static class UpgradeWorker
    {
        public const string Switch = "--upgrade-worker";
        private static readonly Regex ValidPipe = new(@"^[A-Za-z0-9-]+$", RegexOptions.Compiled);

        public static string BuildArguments(string pipeName, string userSid, int parentPid, string language, System.Collections.Generic.IEnumerable<string> packages)
            => $"{Switch} --pipe {pipeName} --user-sid {userSid} --parent-pid {parentPid} --lang {language} --packages {string.Join(",", packages)}";

        public static int Run(string[] args)
        {
            string? pipe = Arg(args, "--pipe");
            string? sid = Arg(args, "--user-sid");
            bool hasParent = int.TryParse(Arg(args, "--parent-pid"), out int parentPid);
            Loc.Use(Arg(args, "--lang") is { Length: <= 8 } lang ? lang : null); // messages of this process follow the language of the UI
            var names = (Arg(args, "--packages") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (pipe == null || !ValidPipe.IsMatch(pipe) || sid == null || !hasParent || names.Length == 0 || names.Any(n => !ChocoLocator.ValidPackageName.IsMatch(n)))
                return 2;

            string? chocoPath = ChocoLocator.Resolve();
            if (chocoPath == null) return 4; // the elevated worker only runs the choco.exe of the Chocolatey install directory

            // Deny entries first: they are evaluated in order. Network logons of the same account must not reach the pipe.
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));

            using var server = NamedPipeServerStreamAcl.Create(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
            using (var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
            {
                try
                {
                    // Anyone else who connects first is dropped, the UI keeps retrying
                    while (true)
                    {
                        server.WaitForConnectionAsync(connectTimeout.Token).GetAwaiter().GetResult();
                        if (PipePeer.ClientIs(server, parentPid)) break;
                        server.Disconnect();
                    }
                }
                catch (OperationCanceledException) { return 3; }
            }

            var writer = new StreamWriter(server, new UTF8Encoding(false)) { AutoFlush = true };
            var reader = new StreamReader(server, Encoding.UTF8);
            var writeLock = new object();
            var runner = new UpgradeRunner(new ChocoProcess(chocoPath));

            runner.Event += ev =>
            {
                try
                {
                    lock (writeLock) writer.WriteLine(UpgradeWire.Serialize(ev));
                }
                catch (IOException) { AbortAll(runner); } // UI is gone
            };

            _ = Task.Run(async () =>
            {
                try
                {
                    string? line;
                    while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                    {
                        if (line == UpgradeWire.CancelCommand) runner.RequestCancel();
                    }
                }
                catch (IOException) { }
                AbortAll(runner); // UI closed the pipe (crashed or ended): stop everything
            });

            var packages = names.Select(n => new PackageRef(n, n, "", "")).ToList();
            runner.RunAsync(packages).GetAwaiter().GetResult();
            return 0;
        }

        private static void AbortAll(UpgradeRunner runner)
        {
            if (runner.State == RunState.Finished) return;
            runner.RequestCancel();
            runner.RequestCancel();
        }

        private static string? Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
