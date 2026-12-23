using System.Diagnostics;

namespace ZeroIchi.Tests.IO;

internal static class TestExtendedAttributes
{
    // Linux lets ordinary users write only the "user." namespace
    public static string Name(string suffix) =>
        OperatingSystem.IsLinux() ? $"user.zeroichi.{suffix}" : $"com.zeroichi.{suffix}";

    public static void Write(string path, string name, string value)
    {
        if (OperatingSystem.IsLinux())
            Run("setfattr", "-n", name, "-v", value, path);
        else
            Run("xattr", "-w", name, value, path);
    }

    public static string Read(string path, string name) => OperatingSystem.IsLinux()
        ? Run("getfattr", "--only-values", "-n", name, path)
        : Run("xattr", "-p", name, path).TrimEnd('\n');

    public static void SetAcl(string path, params string[] arguments) => Run("setfacl", [.. arguments, path]);

    public static string ListNames(string path) => Run("getfattr", "--absolute-names", "-m", "-", path);

    private static string Run(string fileName, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(fileName)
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
            throw new InvalidOperationException($"{fileName} failed: {error}");
        return output;
    }
}
