using System.Diagnostics;

namespace ZeroIchi.Tests.IO;

internal static class TestExtendedAttributes
{
    public static void Write(string path, string name, string value) => Run("-w", name, value, path);

    public static string Read(string path, string name) => Run("-p", name, path).TrimEnd('\n');

    private static string Run(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("xattr")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"xattr failed: {error}");
        return output;
    }
}
