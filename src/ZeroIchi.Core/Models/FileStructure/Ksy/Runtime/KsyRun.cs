using System;
using System.Collections.Generic;
using System.Threading;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal sealed partial class KsyRun(
    KsyFormat format, ByteBuffer buffer, KsyParseOptions options, CancellationToken cancellationToken = default)
{
    private readonly Dictionary<KsyType, KsyTypeLayout> _layouts = [];
    private readonly List<KsObject> _objects = [];
    private readonly KsySummary _summary = new();
    private readonly Dictionary<(KsObject Object, int Index), KsObject.InstanceState> _frozenInstances = [];
    private int _nodeCount;
    private long _loaded;
    private Exception? _observed;
    private long? _failOffset;
    private bool _frozen;

    public FileStructureNode Run()
    {
        var stream = KsStream.FromBuffer(buffer, cancellationToken);
        var root = Nodes.Add(format.Id, KsyNodeTable.None, null, stream, 0);
        try
        {
            Guard(root, (format.Root, stream, root),
                static (run, s) => run.ReadObject(s.Root, null, null, s.stream, [], s.root));
            Parsed = true;
            EvaluateForDisplay();
        }
        catch (Exception e) when (e is not OutOfMemoryException and not OperationCanceledException)
        {
            Failure = e;
        }

        _frozen = true;
        var builder = new FileStructureTreeBuilder(Nodes.Count + 1);
        builder.AddRoot(new FileStructureRow
        {
            Name = format.Id,
            ElementIndex = FileStructureRow.NoElement,
            Offset = 0,
            Length = buffer.Length,
            HasRange = true,
            Error = Nodes.Row(root).Error,
            IsIncomplete = Nodes.Row(root).IsIncomplete,
        });
        AddChildren(builder, root);
        if (Failure is { } failure) builder.Add(0, Unparsed(failure, Parsed));
        return builder.Build(cancellationToken).Root;
    }

    internal KsyNodeTable Nodes { get; } = new();

    internal Exception? Failure { get; private set; }

    internal bool Parsed { get; private set; }

    internal KsObject? RootObject => _objects.Count > 0 ? _objects[0] : null;

    internal void Thaw() => _frozen = false;

    public KsyTypeLayout Layout(KsyType type)
    {
        if (!_layouts.TryGetValue(type, out var layout)) _layouts[type] = layout = new KsyTypeLayout(type);
        return layout;
    }

    private int NewNode(string name, int elementIndex, string? fieldId, KsStream? stream, long start)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_nodeCount >= options.NodeBudget)
        {
            throw new KsyParseException(
                FileStructureError.Limit(FileStructureErrorKind.NodeBudget, options.NodeBudget, "Node budget exceeded"))
            {
                IsBudget = true,
                IsLimit = true,
            };
        }
        _nodeCount++;
        return Nodes.Add(name, elementIndex, fieldId, stream, start);
    }

    private void ChargeLoad(long bytes)
    {
        _loaded += bytes;
        if (_loaded > options.MaxTotalLoad)
        {
            throw new KsyParseException(FileStructureError.Limit(FileStructureErrorKind.LoadLimit, options.MaxTotalLoad,
                $"Data loaded into memory exceeds the limit ({options.MaxTotalLoad} bytes)"))
            {
                IsLimit = true,
            };
        }
    }

    private TResult Guard<TState, TResult>(int node, TState state, Func<KsyRun, TState, TResult> read)
    {
        try
        {
            var result = read(this, state);
            ref var row = ref Nodes.Row(node);
            row.End = row.Stream?.Position ?? row.Start;
            return result;
        }
        catch (Exception e) when (Observe(node, e))
        {
            throw;
        }
        finally
        {
            ref var row = ref Nodes.Row(node);
            if (row.End is null)
            {
                row.End = row.Stream?.Position ?? row.Start;
                row.IsIncomplete = true;
            }
        }
    }

    private bool Observe(int node, Exception e)
    {
        if (e is OperationCanceledException) return false;
        ref var row = ref Nodes.Row(node);
        if (!ReferenceEquals(_observed, e))
        {
            _observed = e;
            _failOffset = null;
            if (e is not KsyParseException { IsBudget: true }) row.Error = ErrorOf(e);
        }
        if (_failOffset is null && row.Stream is { IsFileBacked: true } stream)
            _failOffset = stream.FileOffset(stream.Position);
        return false;
    }

    private static bool IsLimit(Exception e) =>
        e is KsyParseException { IsLimit: true } or InsufficientExecutionStackException;

    private static FileStructureError ErrorOf(Exception e) => e switch
    {
        KsyParseException parse => parse.Error,
        KsExpressionException => FileStructureError.Other(e.Message),
        InsufficientExecutionStackException =>
            new(FileStructureErrorKind.StackLimit, [], "Nesting is too deep for the available stack"),
        _ => FileStructureError.Other($"Internal error: {e.Message}"),
    };

    private static KsyParseException ExpressionError(string path, string key, KsExpressionException e) =>
        new($"{path}/{key}: {e.Message}");

    private static KsValue Evaluate(KsExpr expr, IKsEvalScope scope, string path, string key)
    {
        try
        {
            return KsEvaluator.Evaluate(expr, scope);
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(path, key, e);
        }
    }

    private static bool EvaluateBool(KsExpr expr, IKsEvalScope scope, string path, string key)
    {
        try
        {
            return KsEvaluator.EvaluateBool(expr, scope);
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(path, key, e);
        }
    }

    private static long EvaluateLong(KsExpr expr, IKsEvalScope scope, string path, string key)
    {
        try
        {
            return KsEvaluator.EvaluateNonNegativeLong(expr, scope);
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(path, key, e);
        }
    }

    private static bool Equal(KsExpr node, KsValue left, KsValue right, string path, string key)
    {
        try
        {
            return KsEvaluator.ValuesEqual(node, left, right);
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(path, key, e);
        }
    }

    private static int Compare(KsExpr node, KsValue left, KsValue right, string path, string key)
    {
        try
        {
            return KsEvaluator.CompareValues(node, left, right);
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(path, key, e);
        }
    }

    private FileStructureRow Unparsed(Exception failure, bool parsed)
    {
        var offset = !parsed && ReferenceEquals(_observed, failure) && _failOffset is { } observed
            ? Math.Clamp(observed, 0, buffer.Length)
            : buffer.Length;
        return new FileStructureRow
        {
            Name = "",
            ElementIndex = FileStructureRow.NoElement,
            Offset = offset,
            Length = buffer.Length - offset,
            HasRange = true,
            IsUnparsed = true,
            Error = ErrorOf(failure),
        };
    }

    private void AddChildren(FileStructureTreeBuilder builder, int root)
    {
        var pending = new Queue<(int Node, int Output)>();
        pending.Enqueue((root, 0));
        while (pending.TryDequeue(out var item))
        {
            foreach (var child in Nodes.Children(item.Node))
            {
                cancellationToken.ThrowIfCancellationRequested();
                pending.Enqueue((child, builder.Add(item.Output, Output(builder, child))));
            }
        }
    }

    private void Describe(FileStructureTreeBuilder builder, in KsyNodeRow row, ref FileStructureRow output)
    {
        if (row.FixedDescription is var (fixedText, fixedKind))
        {
            (output.TextStart, output.TextLength) = builder.AddText(fixedText);
            output.ValueKind = fixedKind;
            return;
        }
        if (row.IsContainer) return;

        var value = row.Value;
        switch (value.Kind)
        {
            case KsValueKind.Struct when value.AsStruct is KsObject obj:
                try
                {
                    var summary = _summary.Describe(obj);
                    (output.TextStart, output.TextLength) = builder.AddText(summary.Text);
                    if (output.ElementIndex != FileStructureRow.NoElement)
                    {
                        output.HeadingStart = (byte)summary.HeadingStart;
                        output.HeadingLength = (byte)summary.HeadingLength;
                    }
                }
                finally
                {
                    _frozenInstances.Clear();
                }
                return;
            case KsValueKind.Int when FitsInLong(value.AsInt):
                (output.DescriptionKind, output.Number) = (DescriptionKind.Integer, (long)value.AsInt);
                break;
            case KsValueKind.Float:
                (output.DescriptionKind, output.Number) = (DescriptionKind.Float, BitConverter.DoubleToInt64Bits(value.AsFloat));
                break;
            case KsValueKind.Bool:
                (output.DescriptionKind, output.Number) = (DescriptionKind.Boolean, value.AsBool ? 1 : 0);
                break;
            case KsValueKind.Enum when value.EnumType.TryGetFourCc(value.EnumValue, out var code, out var name):
                (output.DescriptionKind, output.Number) = (DescriptionKind.FourCc, code);
                output.EnumName = name;
                output.ValueKind = ValueKind.Ascii;
                return;
            case KsValueKind.Enum when FitsInLong(value.EnumValue):
                (output.DescriptionKind, output.Number) = (DescriptionKind.Enum, (long)value.EnumValue);
                output.EnumName = value.EnumType.GetName(value.EnumValue);
                break;
            default:
                var (text, kind) = row.IsText
                    ? (KsyDescriptions.Text(value.AsBytes), ValueKind.Ascii)
                    : KsyDescriptions.Describe(value);
                (output.TextStart, output.TextLength) = builder.AddText(text);
                output.ValueKind = kind;
                return;
        }
        output.ValueKind = ValueKind.Numeric;
    }

    private static bool FitsInLong(Int128 value) => value >= long.MinValue && value <= long.MaxValue;

    private FileStructureRow Output(FileStructureTreeBuilder builder, int node)
    {
        var row = Nodes.Row(node);
        var hasRange = row.Stream is { IsFileBacked: true };

        var output = new FileStructureRow
        {
            Name = row.Name,
            ElementIndex = row.ElementIndex == KsyNodeTable.None ? FileStructureRow.NoElement : row.ElementIndex,
            FieldId = row.FieldId,
            Offset = hasRange ? row.Stream!.FileOffset(row.Start) : 0,
            Length = hasRange ? (row.End ?? row.Start) - row.Start : 0,
            HasRange = hasRange,
            Error = row.Error,
            IsIncomplete = row.IsIncomplete,
            IsHeadingList = row.IsHeadingList,
        };
        Describe(builder, row, ref output);
        if (!hasRange) output.ValueKind = ValueKind.None;
        return output;
    }
}
