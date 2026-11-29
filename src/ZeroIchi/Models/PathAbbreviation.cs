using System;

namespace ZeroIchi.Models;

public static class PathAbbreviation
{
    private const string Ellipsis = "…";
    private static readonly char[] Separators = ['\\', '/'];

    public static string Shorten(string path, int maxLength)
    {
        if (path.Length <= maxLength) return path;

        var separator = path.Contains('\\') ? '\\' : '/';
        var rootLength = RootLength(path);
        var root = path[..rootLength];
        var parts = path[rootLength..].Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return path;

        var head = $"{root}{parts[0]}{separator}{Ellipsis}{separator}";
        var tail = parts[^1];
        if (head.Length + tail.Length > maxLength)
            return $"{root}{Ellipsis}{separator}{tail}";

        for (var i = parts.Length - 2; i > 0; i--)
        {
            var longer = $"{parts[i]}{separator}{tail}";
            if (head.Length + longer.Length > maxLength) break;
            tail = longer;
        }

        return head + tail;
    }

    private static int RootLength(string path)
    {
        if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            var server = path.IndexOfAny(Separators, 2);
            var share = server < 0 ? -1 : path.IndexOfAny(Separators, server + 1);
            return share < 0 ? path.Length : share + 1;
        }

        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && IsSeparator(path[2]))
            return 3;

        return path.Length >= 1 && IsSeparator(path[0]) ? 1 : 0;
    }

    private static bool IsSeparator(char c) => c is '\\' or '/';
}
