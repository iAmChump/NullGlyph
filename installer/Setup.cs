using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows;
using System.Text;
using System.Linq;
using Microsoft.Win32;

internal static class Setup
{
    private const string Product = "NullGlyph";
    internal const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NullGlyph";
    internal const string Notices = "THIRD-PARTY-NOTICES.txt";
    internal static readonly string InstallDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
    internal static readonly string ReleaseVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

    [STAThread]
    private static int Main(string[] args)
    {
        bool quiet = Array.Exists(args, arg => arg.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        try
        {
            using (var mutex = new Mutex(false, @"Local\NullGlyphSetup"))
            {
                if (!mutex.WaitOne(0))
                    throw new InvalidOperationException("NullGlyph Setup is already running.");

                try
                {
                    string previous = FindInstallDirectory();
                    string directory = previous ?? InstallDirectory;
                    var profile = InstallProfile.Read(directory);
                    Func<string, InstallProfile, Action<int, string>, string> install = (target, options, progress) =>
                        Install(target, options, previous, Environment.GetFolderPath(Environment.SpecialFolder.Programs), UninstallKey, progress);
                    if (quiet)
                    {
                        install(directory, profile, (percent, message) => { });
                        return 0;
                    }
                    var app = new Application();
                    var wizard = new SetupWizard(directory, profile, previous != null, install);
                    app.Run(wizard.Window);
                    return wizard.ExitCode;
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }

        }
        catch (Exception error)
        {
            if (quiet)
                Console.Error.WriteLine(error.Message);
            else
                MessageBox.Show(error.Message, "NullGlyph Setup", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    private static string FindInstallDirectory()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            {
                string path = key == null ? null : key.GetValue("InstallLocation") as string;
                if (ContainsApp(path)) return path;
            }
        }
        catch (SecurityException) { }
        catch (UnauthorizedAccessException) { }
        try
        {
            string path = File.ReadAllText(InstallProfile.LocationFile);
            if (ContainsApp(path)) return path;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return ContainsApp(InstallDirectory) ? InstallDirectory : null;
    }

    private static bool ContainsApp(string path)
    {
        return !String.IsNullOrEmpty(path) && File.Exists(Path.Combine(path, Product + ".exe"));
    }

    internal static string Install(string directory, InstallProfile profile, string previous, string programs,
        string registration, Action<int, string> progress)
    {
        directory = NormalizeDirectory(directory);
        profile.Exports = NormalizeDirectory(profile.Exports, allowRoot: true);
        if (profile.Packs < 1 || profile.Packs > InstallProfile.All)
            throw new InvalidOperationException("Select at least one pack.");
        string executable = Path.Combine(directory, Product + ".exe");
        string uninstaller = Path.Combine(directory, "NullGlyph-Uninstall.exe");
        bool moving = previous != null && !String.Equals(directory, NormalizeDirectory(previous), StringComparison.OrdinalIgnoreCase);
        string previousExe = previous == null ? null : Path.Combine(previous, Product + ".exe");
        progress(0, "Checking folders and installed version");
        if (File.Exists(executable) && (previous == null || moving) &&
            (!File.Exists(Path.Combine(directory, InstallProfile.FileName)) ||
             FileVersionInfo.GetVersionInfo(executable).ProductVersion != ReleaseVersion))
            throw new InvalidOperationException("This folder already contains a NullGlyph executable. Select a different folder.");
        if (previousExe != null && File.Exists(previousExe))
        {
            var installed = FileVersionInfo.GetVersionInfo(previousExe);
            var installedVersion = new Version(installed.FileMajorPart, installed.FileMinorPart, installed.FileBuildPart, installed.FilePrivatePart);
            if (installedVersion > Assembly.GetExecutingAssembly().GetName().Version)
                throw new InvalidOperationException("A newer version of NullGlyph is already installed.");
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        string shortcut = FindShortcutPath(shell, programs, Product, executable, allowNew: true, previousTarget: moving ? previousExe : null);
        string startMenuName = Path.GetFileNameWithoutExtension(shortcut);
        Directory.CreateDirectory(directory);
        Directory.CreateDirectory(profile.Exports);
        if (moving) RunningInstall.Close(previousExe, progress);
        RunningInstall.Close(executable, progress);
        string packDirectory = Path.Combine(directory, "packs");
        Directory.CreateDirectory(packDirectory);
        string[] packResources = Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(name => name.StartsWith("pack/", StringComparison.Ordinal)).OrderBy(name => name).ToArray();
        string[] selected = packResources.Where(name => InstallProfile.HasPack(name.Substring(5), profile.Packs)).ToArray();
        for (int index = 0; index < selected.Length; index++)
        {
            string name = selected[index].Substring(5);
            InstallResource(Path.Combine(packDirectory, name), selected[index], 5 + index * 57 / selected.Length,
                5 + (index + 1) * 57 / selected.Length, "Installing " + name, progress);
        }
        InstallResource(uninstaller, "NullGlyph-Uninstall.exe", 62, 65, "Installing the Windows uninstaller", progress);
        InstallResource(Path.Combine(directory, Notices), Notices, 65, 68, "Installing third-party notices", progress);
        WriteConfiguration(Path.Combine(directory, InstallProfile.FileName), profile.Packs + "\n" + profile.Exports);
        InstallResource(executable, Product + ".exe", 68, 91, "Installing the NullGlyph desktop app", progress);
        foreach (string resource in packResources.Except(selected))
            File.Delete(Path.Combine(packDirectory, resource.Substring(5)));
        progress(92, "Creating the Start menu shortcut");
        SaveShortcut(shell, shortcut, executable, "Open NullGlyph", moving ? previousExe : null);
        if (registration == UninstallKey)
        {
            Directory.CreateDirectory(InstallProfile.UserDirectory);
            WriteConfiguration(InstallProfile.LocationFile, directory);
        }

        progress(96, "Registering NullGlyph in Installed apps");
        bool registered;
        try
        {
            Register(registration, directory, executable, uninstaller);
            registered = true;
        }
        catch (SecurityException)
        {
            registered = false;
        }
        catch (UnauthorizedAccessException)
        {
            registered = false;
        }
        if (!registered)
        {
            string oldUninstaller = moving ? Path.Combine(previous, "NullGlyph-Uninstall.exe") : null;
            string fallback = FindShortcutPath(shell, programs, "Uninstall NullGlyph", uninstaller, allowNew: true, previousTarget: oldUninstaller);
            SaveShortcut(shell, fallback, uninstaller, "Uninstall NullGlyph", oldUninstaller);
            if (moving) RemovePreviousFiles(previous, packResources);
            progress(100, "Created a Start menu uninstall shortcut");
            return "Open " + startMenuName + " from the Start menu. To remove it, use " +
                Path.GetFileNameWithoutExtension(fallback) + " in the Start menu.";
        }
        string uninstallShortcut = FindShortcutPath(shell, programs, "Uninstall NullGlyph", uninstaller, allowNew: false,
            previousTarget: moving ? Path.Combine(previous, "NullGlyph-Uninstall.exe") : null);
        if (uninstallShortcut != null)
            File.Delete(uninstallShortcut);
        if (moving) RemovePreviousFiles(previous, packResources);
        progress(100, "Installation complete");
        return "Open " + startMenuName + " from the Start menu. You can uninstall it from Windows Settings under Installed apps.";
    }

    private static string NormalizeDirectory(string directory, bool allowRoot = false)
    {
        if (String.IsNullOrWhiteSpace(directory) || directory.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            throw new InvalidOperationException("Enter a full Windows folder path, such as C:\\Apps\\NullGlyph.");
        directory = directory.Trim();
        string root = Path.GetPathRoot(directory);
        if (root == null || root.Length < 3)
            throw new InvalidOperationException("Enter a full Windows folder path, such as C:\\Apps\\NullGlyph.");
        string full = Path.GetFullPath(directory);
        if (full == Path.GetPathRoot(full))
        {
            if (allowRoot) return full;
            throw new InvalidOperationException("Choose a folder inside the drive for the application.");
        }
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static void RemovePreviousFiles(string directory, string[] packResources)
    {
        // The destination is registered before retiring the old files. Preserve anything the user put there.
        try
        {
            string packDirectory = Path.Combine(directory, "packs");
            if (Directory.Exists(packDirectory))
            {
                foreach (var resource in packResources) File.Delete(Path.Combine(packDirectory, resource.Substring(5)));
                if (!Directory.EnumerateFileSystemEntries(packDirectory).Any()) Directory.Delete(packDirectory);
            }
            foreach (var file in new[] { Product + ".exe", "NullGlyph-Uninstall.exe", InstallProfile.FileName, Notices })
                File.Delete(Path.Combine(directory, file));
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string FindShortcutPath(dynamic shell, string programs, string name, string target,
        bool allowNew, string previousTarget = null)
    {
        string available = null;
        for (int suffix = 1; suffix <= 100; suffix++)
        {
            string filename = suffix == 1 ? name : name + " (" + suffix + ")";
            string path = Path.Combine(programs, filename + ".lnk");
            if (File.Exists(path))
            {
                try
                {
                    dynamic link = shell.CreateShortcut(path);
                    string linkTarget = link.TargetPath;
                    if (String.Equals(linkTarget, target, StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(linkTarget, previousTarget, StringComparison.OrdinalIgnoreCase))
                        return path;
                }
                catch (COMException)
                {
                    // An unreadable shortcut still occupies its name.
                }
            }
            else if (available == null && !Directory.Exists(path))
            {
                available = path;
            }
        }
        if (allowNew && available == null)
            throw new IOException("No Start menu shortcut name is available for " + name + ".");
        return allowNew ? available : null;
    }

    private static void SaveShortcut(dynamic shell, string path, string target, string description, string previousTarget)
    {
        dynamic link = shell.CreateShortcut(path);
        string linkTarget = link.TargetPath;
        if (File.Exists(path) && !String.Equals(linkTarget, target, StringComparison.OrdinalIgnoreCase) &&
            !String.Equals(linkTarget, previousTarget, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The Start menu shortcut changed during setup. Run setup again.");
        link.TargetPath = target;
        link.WorkingDirectory = Path.GetDirectoryName(target);
        link.Description = description;
        link.Save();
    }

    private static void WriteConfiguration(string target, string value)
    {
        string staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, value, Encoding.UTF8);
            ReplaceFile(staging, target);
        }
        finally { File.Delete(staging); }
    }

    private static void ReplaceFile(string staging, string target)
    {
        if (File.Exists(target)) File.Replace(staging, target, null);
        else File.Move(staging, target);
    }

    private static void InstallResource(string target, string resource, int start, int end, string message, Action<int, string> progress)
    {
        string staging = Path.Combine(Path.GetDirectoryName(target), Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            progress(start, message);
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (FileStream output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[1024 * 1024];
                int length;
                int lastPercent = start;
                while ((length = payload.Read(buffer, 0, buffer.Length)) != 0)
                {
                    output.Write(buffer, 0, length);
                    int percent = start + (int)((end - start) * output.Position / payload.Length);
                    if (percent != lastPercent)
                    {
                        progress(percent, null);
                        lastPercent = percent;
                    }
                }
            }
            ReplaceFile(staging, target);
        }
        finally
        {
            File.Delete(staging);
        }
    }

    private static void Register(string registration, string directory, string executable, string uninstaller)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(registration))
        {
            key.SetValue("DisplayName", Product);
            key.SetValue("Publisher", Product);
            key.SetValue("DisplayVersion", ReleaseVersion);
            key.SetValue("DisplayIcon", executable);
            key.SetValue("InstallLocation", directory);
            key.SetValue("UninstallString", "\"" + uninstaller + "\"");
            key.SetValue("QuietUninstallString", "\"" + uninstaller + "\" /quiet");
            key.SetValue("EstimatedSize", (int)((new FileInfo(executable).Length + 1023) / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

}
