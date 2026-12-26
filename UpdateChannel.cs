using System;
using System.IO;

namespace ClipTyper
{
    /// <summary>How this copy of ClipTyper came onto the PC, and so how it is updated.</summary>
    internal enum UpdateChannel
    {
        /// <summary>Downloaded by hand: Portable, Slim or the plain ClipTyper.exe.</summary>
        Download,

        /// <summary>Installed by Setup. WinGet recognises that copy, no matter who started Setup.</summary>
        WinGet,
        Chocolatey,
        Scoop
    }

    internal static class UpdateChannels
    {
        private const string PackageName = "cliptyper"; // on Scoop and Chocolatey

        public static UpdateChannel Detect() => Detect(
            Environment.ProcessPath ?? "",
            SettingsManager.IsPortable,
            InstallHelper.IsSetupCopy,
            Environment.GetEnvironmentVariable("ChocolateyInstall"),
            File.Exists,
            Directory.Exists);

        internal static UpdateChannel Detect(
            string exePath,
            bool isPortable,
            bool isSetupCopy,
            string? chocolateyFolder,
            Func<string, bool> fileExists,
            Func<string, bool> folderExists)
        {
            if (isPortable)
            {
                return IsScoopFolder(Path.GetDirectoryName(exePath), fileExists) ? UpdateChannel.Scoop : UpdateChannel.Download;
            }
            if (!isSetupCopy)
            {
                return UpdateChannel.Download;
            }
            return !string.IsNullOrWhiteSpace(chocolateyFolder) && folderExists(Path.Combine(chocolateyFolder, "lib", PackageName))
                ? UpdateChannel.Chocolatey
                : UpdateChannel.WinGet;
        }

        /// <summary>
        /// Scoop keeps an app in ...\cliptyper\current (or \version) and leaves a note of the installation there.
        /// </summary>
        private static bool IsScoopFolder(string? folder, Func<string, bool> fileExists)
        {
            return folder != null &&
                   string.Equals(Path.GetFileName(Path.GetDirectoryName(folder)), PackageName, StringComparison.OrdinalIgnoreCase) &&
                   (fileExists(Path.Combine(folder, "scoop-install.json")) ||
                    fileExists(Path.Combine(folder, "install.json"))); // older Scoop versions
        }

        /// <summary>The command that updates this copy, or null if it has to be downloaded.</summary>
        public static string? GetCommand(UpdateChannel channel) => channel switch
        {
            UpdateChannel.WinGet => "winget upgrade unpaved028.ClipTyper",
            UpdateChannel.Chocolatey => $"choco upgrade {PackageName}",
            UpdateChannel.Scoop => $"scoop update {PackageName}",
            _ => null
        };
    }
}
