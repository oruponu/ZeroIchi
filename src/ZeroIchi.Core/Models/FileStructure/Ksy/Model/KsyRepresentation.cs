using System;
using System.Collections.Generic;

namespace ZeroIchi.Models.FileStructure.Ksy.Model;

internal readonly record struct KsyRepresentationFormat(bool Dec, bool Str, string Separator)
{
    public static readonly KsyRepresentationFormat Default = new(false, false, ", ");
}

internal readonly record struct KsyRepresentationPart(string? Literal, string[]? Path, KsyRepresentationFormat Format);

internal static class KsyRepresentation
{
    public static KsyRepresentationPart[] Parse(string template)
    {
        var parts = new List<KsyRepresentationPart>();
        var literalStart = 0;
        var search = 0;
        while (search < template.Length)
        {
            var open = template.IndexOf('{', search);
            if (open < 0) break;

            var end = template.AsSpan(open + 1).IndexOfAny('}', '\n');
            if (end < 0) break;

            var close = open + 1 + end;
            if (template[close] == '\n')
            {
                search = close + 1;
                continue;
            }

            if (open > literalStart) parts.Add(new(template[literalStart..open], null, default));
            parts.Add(Placeholder(template[(open + 1)..close]));
            literalStart = search = close + 1;
        }
        if (literalStart < template.Length) parts.Add(new(template[literalStart..], null, default));
        return [.. parts];
    }

    public static bool StartsWithItem(KsyRepresentationPart[] parts)
    {
        foreach (var part in parts)
        {
            if (part.Literal is null) return true;
            if (!string.IsNullOrWhiteSpace(part.Literal)) return false;
        }
        return false;
    }

    private static KsyRepresentationPart Placeholder(string content)
    {
        var colon = content.IndexOf(':');
        var path = colon < 0 ? content : content[..colon];
        var format = ParseFormat(colon < 0 ? "" : content[(colon + 1)..]);
        return new(null, path.Split('.'), format);
    }

    private static KsyRepresentationFormat ParseFormat(string text)
    {
        var format = KsyRepresentationFormat.Default;
        foreach (var option in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = option.IndexOf('=');
            var key = equals < 0 ? option : option[..equals];
            format = key switch
            {
                "dec" => format with { Dec = true },
                "str" => format with { Str = true },
                "sep" when equals >= 0 => format with { Separator = option[(equals + 1)..] },
                _ => format,
            };
        }
        return format;
    }
}
