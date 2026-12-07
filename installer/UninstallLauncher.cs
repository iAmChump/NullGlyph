using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

internal static class UninstallLauncher
{
    private static void Main(string[] args)
    {
        bool quiet = Array.Exists(args, arg => arg.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        string script;
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Uninstall.ps1")))
            script = reader.ReadToEnd();
        string directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string directoryValue = Convert.ToBase64String(Encoding.Unicode.GetBytes(directory));
        string command = "$installDirectory = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('" + directoryValue + "'));\n" +
            "$quietUninstall = " + (quiet ? "$true" : "$false") + ";\n" +
            "$launcherProcess = " + Process.GetCurrentProcess().Id + ";\n" + script;
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command)),
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process.Start(start);
    }
}
