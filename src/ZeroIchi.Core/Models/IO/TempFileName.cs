using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ZeroIchi.Models.IO;

internal static class TempFileName
{
    private const int MaxFileNameBytes = 255;
    private const string Extension = ".zitmp";

    internal static string Create(string destinationPath) =>
        Create(destinationPath, RandomNumberGenerator.GetHexString(8, lowercase: true));

    internal static string Create(string destinationPath, string token)
    {
        var suffix = "." + token + Extension;
        var budget = MaxFileNameBytes - Encoding.UTF8.GetByteCount(suffix);
        var name = Truncate(Path.GetFileName(destinationPath), budget);
        return Path.Combine(Path.GetDirectoryName(destinationPath) ?? "", name + suffix);
    }

    private static string Truncate(string name, int maxBytes)
    {
        var length = 0;
        var bytes = 0;
        while (length < name.Length)
        {
            var elementLength = StringInfo.GetNextTextElementLength(name.AsSpan(length));
            var elementBytes = Encoding.UTF8.GetByteCount(name.AsSpan(length, elementLength));
            if (bytes + elementBytes > maxBytes)
                break;

            bytes += elementBytes;
            length += elementLength;
        }

        return name[..length];
    }
}
