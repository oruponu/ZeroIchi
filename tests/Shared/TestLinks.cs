using System.Diagnostics;

namespace ZeroIchi.Tests;

internal static class TestLinks
{
    // Creating a symbolic link on Windows needs Developer Mode or an elevated process
    public static bool TryCreateSymbolicLink(string linkPath, string targetPath)
    {
        try
        {
            File.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static void CreateHardLink(string linkPath, string targetPath)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/H", linkPath, targetPath } }
            : new ProcessStartInfo("ln") { ArgumentList = { targetPath, linkPath } };
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Failed to create a hard link: {output}");
    }
}
