using System;
using System.Text;
using System.Text.RegularExpressions;

namespace ZeroIchi.Views;

internal static partial class MacMenuText
{
    private const string Dots = "...";
    private const string Ellipsis = "…";

    [GeneratedRegex(@"\(_.\)")]
    private static partial Regex ParenthesizedAccessKey();

    public static string FromAccessKeyText(string text)
    {
        var withoutParenthesized = ParenthesizedAccessKey().Replace(text, "");
        var builder = new StringBuilder(withoutParenthesized.Length);
        for (var i = 0; i < withoutParenthesized.Length; i++)
        {
            if (withoutParenthesized[i] != '_')
            {
                builder.Append(withoutParenthesized[i]);
            }
            else if (i + 1 < withoutParenthesized.Length && withoutParenthesized[i + 1] == '_')
            {
                builder.Append('_');
                i++;
            }
        }

        var result = builder.ToString();
        return result.EndsWith(Dots, StringComparison.Ordinal) ? result[..^Dots.Length] + Ellipsis : result;
    }
}
