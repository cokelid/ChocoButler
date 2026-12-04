using System;
using System.IO;
using System.Text.RegularExpressions;

namespace ChocoButler
{
    // Finds choco.exe without relying on PATH or the working directory, which a user can influence.
    // The elevated worker must not run whatever "choco" resolves to in the user's environment.
    public static class ChocoLocator
    {
        // NuGet package ids start with a letter or digit; a leading '-' would be read by choco as an option
        public static readonly Regex ValidPackageName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.Compiled);

        // Machine-scope ChocolateyInstall (writable by admins only), else the default location. Null if not found.
        public static string? Resolve()
        {
            string? root = Environment.GetEnvironmentVariable("ChocolateyInstall", EnvironmentVariableTarget.Machine);
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey");

            string path = Path.Combine(root, "bin", "choco.exe");
            return File.Exists(path) ? path : null;
        }

        // For calls without elevation: fall back to the PATH lookup if choco is not at the known location
        public static string ResolveOrDefault() => Resolve() ?? "choco";
    }
}
