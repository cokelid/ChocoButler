using System;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ChocoButler
{
    // Checks who is on the other end of the upgrade pipe. The pipe name is visible in the command line of the worker,
    // so another process of the same user could squat on it or connect first.
    internal static class PipePeer
    {
        // Worker side: only the UI process that started the worker may connect
        public static bool ClientIs(NamedPipeServerStream server, int expectedPid)
            => GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) && pid == (uint)expectedPid;

        // UI side: the server must be the worker we started. Its pid is only known if ShellExecute handed out the process handle.
        public static bool ServerIsWorker(NamedPipeClientStream client, int? workerPid)
        {
            if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out uint pid)) return false;
            if (workerPid == (int)pid) return true;

            // A process of the same user can always be queried. If the query is denied the process is elevated or protected,
            // which a same-user attacker is not; otherwise it has to be this very executable.
            string? image = ImagePath(pid);
            return image == null || string.Equals(image, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }

        private static string? ImagePath(uint pid)
        {
            using var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (process.IsInvalid) return null;
            var path = new StringBuilder(1024);
            int size = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint pid);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
    }
}
