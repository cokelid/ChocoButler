using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace ChocoButler
{
    // Knows which embedded icon belongs to a style and state. Shared by the tray and the settings preview.
    public static class IconCatalog
    {
        // Classic and Original keep the last icon while checking or installing. Returns null in that case.
        public static string? GetResourceName(IconStyle style, TrayState state, bool color, int spinnerFrame, bool lightTaskbar)
        {
            if (style != IconStyle.Animated)
            {
                return state switch
                {
                    TrayState.Idle => style == IconStyle.Original ? "chocobutler_original.ico" : "chocobutler.ico",
                    TrayState.UpdatesAvailable => "chocobutler_red.ico",
                    _ => null
                };
            }

            string name = state switch
            {
                TrayState.Idle => "normal",
                TrayState.UpdatesAvailable => "updates",
                TrayState.Checking => "search",
                _ => $"spin{spinnerFrame}"
            };
            return color ? $"color_{name}.ico" : $"anim_{(lightTaskbar ? "light" : "dark")}_{name}.ico";
        }

        // Only used by the Animated style: each state can be colored on its own.
        public static bool UsesColor(Settings settings, TrayState state) => state switch
        {
            TrayState.Idle => settings.ColorNormal,
            TrayState.Checking => settings.ColorChecking,
            TrayState.Installing => settings.ColorInstalling,
            _ => settings.ColorUpdates
        };

        // Picks the entry of the .ico that is closest to the requested size. Returns null if the resource is missing.
        public static Icon? Load(string fileName, Size size)
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ChocoButler.icons.{fileName}");
            if (stream == null)
            {
                Console.WriteLine($"[{DateTime.Now:G}] Failed to load icon {fileName}.");
                return null;
            }
            return new Icon(stream, size);
        }

        // The tray follows the taskbar theme, which can differ from the app theme. Missing value (older Windows): dark.
        public static bool TaskbarUsesLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
            }
            catch
            {
                return false;
            }
        }
    }
}
