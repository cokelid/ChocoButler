using System;
using System.Windows.Forms;
#if DEBUG
using System.Runtime.InteropServices;
#endif

namespace ChocoButler
{
    static class Program
    {
#if DEBUG
        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();
#endif
        [STAThread]
        static int Main(string[] args)
        {
            // Elevated helper process of the upgrade progress window: no tray icon, no UI
            if (args.Length > 0 && args[0] == UpgradeWorker.Switch)
                return UpgradeWorker.Run(args);
#if DEBUG
            AllocConsole();
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayAppContext());
            return 0;
        }
    }
} 