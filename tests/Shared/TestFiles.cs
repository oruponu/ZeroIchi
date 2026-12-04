namespace ZeroIchi.Tests;

internal static class TestFiles
{
    public static void ResizeFromAnotherHandle(string path, long length)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        RandomAccess.SetLength(handle, length);
    }
}
