using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal sealed class KsySummary
{
    private const int MaxDepth = 4;
    private const int MaxItems = 16;
    private const int MaxLength = 256;
    private const int MaxSteps = 1000;
    private const string Omitted = "…";

    private readonly HashSet<KsObject> _visiting = new(ReferenceEqualityComparer.Instance);
    private int _steps;

    public string Describe(KsObject obj)
    {
        _visiting.Clear();
        _steps = 0;
        var text = Summarize(obj, 0);
        return text.Length > MaxLength ? $"{text[..MaxLength]} ..." : text;
    }

    private string Summarize(KsObject obj, int depth)
    {
        _visiting.Add(obj);
        try
        {
            if (obj.Type.Representation is { } parts)
                return Expand(obj, parts, depth);

            if (obj.Type.ToStringExpr is { } expr)
            {
                try
                {
                    var value = KsEvaluator.Evaluate(expr, obj);
                    return Render(value, KsyRepresentationFormat.Default, depth);
                }
                catch (Exception e) when (e is KsExpressionException or KsyParseException)
                {
                    return "";
                }
            }
            return "";
        }
        finally
        {
            _visiting.Remove(obj);
        }
    }

    private string Expand(KsObject obj, KsyRepresentationPart[] parts, int depth)
    {
        if (parts is [{ Literal: { } only }]) return only;

        var sb = new StringBuilder();
        foreach (var part in parts)
            sb.Append(part.Literal ?? Resolve(obj, part, depth));
        return sb.ToString();
    }

    private string Resolve(KsObject obj, KsyRepresentationPart placeholder, int depth)
    {
        var value = KsValue.FromStruct(obj);
        foreach (var name in placeholder.Path!)
        {
            if (value.Kind != KsValueKind.Struct || value.AsStruct is not KsObject current) return "";
            try
            {
                if (!current.TryResolveName(name, out value)) return "";
            }
            catch (Exception e) when (e is KsExpressionException or KsyParseException)
            {
                return "";
            }
        }
        return Render(value, placeholder.Format, depth);
    }

    private string Render(KsValue value, KsyRepresentationFormat format, int depth)
    {
        _steps++;
        if (_steps > MaxSteps) return Omitted;

        switch (value.Kind)
        {
            case KsValueKind.Int:
                return format.Dec ? value.AsInt.ToString(CultureInfo.InvariantCulture) : Hex(value.AsInt);
            case KsValueKind.Enum:
                return value.EnumType.TryGetFourCc(value.EnumValue, out var code, out var name)
                    ? NumberText.FourCc(code, name)
                    : value.EnumType.GetName(value.EnumValue) ?? Hex(value.EnumValue);
            case KsValueKind.Bytes:
                return format.Str ? Ascii(value.AsBytes) : KsyDescriptions.Bytes(value.AsBytes);
            case KsValueKind.Struct:
                return value.AsStruct is KsObject child && depth < MaxDepth && !_visiting.Contains(child)
                    ? Summarize(child, depth + 1)
                    : Omitted;
            case KsValueKind.Array:
            {
                var items = value.AsArray;
                var sb = new StringBuilder();
                for (var i = 0; i < items.Count && i < MaxItems && sb.Length <= MaxLength; i++)
                {
                    if (i > 0) sb.Append(format.Separator);
                    sb.Append(Render(items[i], format, depth));
                }
                if (items.Count > MaxItems) sb.Append(format.Separator).Append(Omitted);
                return sb.ToString();
            }
            default:
                return KsyDescriptions.Describe(value).Text;
        }
    }

    private static string Hex(Int128 value)
    {
        var magnitude = value < 0 ? (UInt128)(-(value + 1)) + 1 : (UInt128)value;
        var digits = magnitude.ToString("X", CultureInfo.InvariantCulture);
        return value < 0 ? $"-0x{digits}" : $"0x{digits}";
    }

    private static string Ascii(IKsBytes bytes)
    {
        var prefix = bytes is KsStreamBytes stream
            ? stream.Prefix(KsyDescriptions.BytesLimit)
            : bytes.ToArray()[..(int)Math.Min(KsyDescriptions.BytesLimit, bytes.Length)];
        var sb = new StringBuilder("\"");
        foreach (var b in prefix) sb.Append(b is >= 0x20 and < 0x7F ? (char)b : '.');
        sb.Append('"');
        if (bytes.Length > KsyDescriptions.BytesLimit) sb.Append(" ...");
        return sb.ToString();
    }
}
