using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal sealed partial class KsyRun
{
    private static readonly KsyBytesType RawBytes = new();

    private int _depth;

    private KsObject ReadObject(KsyType type, KsObject? caller, IKsStruct? parent, KsStream io, KsValue[] args,
        int node)
    {
        var depth = (caller?.Depth ?? 0) + 1;
        if (depth > options.MaxDepth) throw NestingLimit();
        EnterNesting();
        try
        {
            var obj = new KsObject(this, type, parent, caller?.RootObject, io, args, node) { Depth = depth };
            _objects.Add(obj);
            Nodes.ReserveInstances(node, type.Instances.Count);
            obj.Endian = ResolveEndian(obj, caller);
            for (var i = 0; i < type.Seq.Count; i++) ReadSeqAttribute(obj, i);
            return obj;
        }
        finally
        {
            _depth--;
        }
    }

    private void EnterNesting()
    {
        if (_depth >= options.MaxDepth) throw NestingLimit();
        RuntimeHelpers.EnsureSufficientExecutionStack();
        _depth++;
    }

    private KsyParseException NestingLimit() =>
        new(FileStructureError.Limit(FileStructureErrorKind.NestingLimit, options.MaxDepth,
            $"Type nesting exceeds the limit ({options.MaxDepth})"))
        {
            IsLimit = true,
        };

    private static KsyByteOrder? ResolveEndian(KsObject obj, KsObject? caller)
    {
        switch (obj.Type.EffectiveEndian)
        {
            case KsyFixedEndian fixedEndian:
                return fixedEndian.Order;
            case KsySwitchEndian switchEndian when obj.Type.Endian is not null:
            {
                var path = obj.Type.Path;
                var on = Evaluate(switchEndian.On, obj, path, "meta/endian");
                KsyByteOrder? fallback = null;
                foreach (var endianCase in switchEndian.Cases)
                {
                    if (endianCase.Match is KsName { Name: "_" })
                    {
                        fallback = endianCase.Order;
                        continue;
                    }
                    var match = Evaluate(endianCase.Match, obj, path, "meta/endian");
                    if (Equal(endianCase.Match, on, match, path, "meta/endian")) return endianCase.Order;
                }
                return fallback ?? throw new KsyParseException(new FileStructureError(
                    FileStructureErrorKind.EndianSwitch, [Show(on)], $"{path}/meta/endian: No case matches {on}"));
            }
            case KsySwitchEndian:
                return caller?.Endian;
            default:
                return null;
        }
    }

    private void ReadSeqAttribute(KsObject obj, int index)
    {
        var attribute = obj.Type.Seq[index];
        if (attribute.If is { } condition && !EvaluateBool(condition, obj, attribute.Path, "if"))
        {
            obj.SetField(index, KsValue.Null);
            return;
        }
        var before = Nodes.Row(obj.Node).LastChild;
        obj.SetField(index, ReadAttribute(obj, attribute, obj.Stream, KsyNodeSlot.ChildOf(obj.Node), obj));
        var last = Nodes.Row(obj.Node).LastChild;
        if (last != before) obj.SetFieldNode(index, last);
    }

    private KsValue ReadAttribute(KsObject obj, KsyAttribute attribute, KsStream io, KsyNodeSlot slot,
        IKsEvalScope scope)
    {
        if (attribute.Repeat == KsyRepeatKind.None)
            return ReadElement(obj, attribute, io, KsyNodeTable.None, slot, scope);

        var container = NewNode(attribute.Id, KsyNodeTable.None, attribute.Id, io,
            attribute.DataType is KsyBitType ? io.BitStart : io.Position);
        Nodes.Row(container).IsContainer = true;
        Nodes.Row(container).IsHeadingList = ReferenceEquals(attribute, obj.Type.HeadingList);
        Nodes.Attach(slot, container);
        return Guard(container, (obj, attribute, io, container, scope),
            static (run, s) => run.ReadRepeat(s.obj, s.attribute, s.io, s.container, s.scope));
    }

    private KsValue ReadRepeat(KsObject obj, KsyAttribute attribute, KsStream io, int container, IKsEvalScope scope)
    {
        var items = new List<KsValue>();
        var element = new KsScope(scope);
        switch (attribute.Repeat)
        {
            case KsyRepeatKind.Eos:
                while (!io.IsEof) ReadItem();
                break;
            case KsyRepeatKind.Expr:
            {
                var count = EvaluateLong(attribute.RepeatExpr!, scope, attribute.Path, "repeat-expr");
                for (var i = 0L; i < count; i++) ReadItem();
                break;
            }
            default:
                do
                {
                    ReadItem();
                    element.Underscore = items[^1];
                } while (!EvaluateBool(attribute.RepeatExpr!, element, attribute.Path, "repeat-until"));
                break;
        }

        var value = KsValue.FromArray(items);
        Nodes.Row(container).Value = value;
        return value;

        void ReadItem()
        {
            element.Index = items.Count;
            items.Add(ReadElement(obj, attribute, io, items.Count, KsyNodeSlot.ChildOf(container), element));
        }
    }

    private KsValue ReadElement(KsObject obj, KsyAttribute attribute, KsStream io, int elementIndex,
        KsyNodeSlot slot, IKsEvalScope scope)
    {
        var node = NewNode(attribute.Id, elementIndex, attribute.Id, io,
            attribute.DataType is KsyBitType ? io.BitStart : io.Position);
        Nodes.Attach(slot, node);
        return Guard(node, (obj, attribute, io, node, scope),
            static (run, s) => run.ReadElementValue(s.obj, s.attribute, s.io, s.node, s.scope));
    }

    private KsValue ReadElementValue(KsObject obj, KsyAttribute attribute, KsStream io, int node, IKsEvalScope scope)
    {
        var value = attribute is { DataType: KsyBytesType, Contents: { } expected }
            ? ReadContents(attribute, expected, io, node, scope)
            : ReadData(obj, attribute, attribute.DataType!, io, node, scope);
        if (attribute.Enum is { } enumType && value.Kind == KsValueKind.Int)
            value = KsValue.FromEnum(enumType, value.AsInt);
        Nodes.Row(node).Value = value;
        if (attribute.Valid is { } validation && Validate(validation, value, attribute, scope) is { } error)
            Nodes.Row(node).Error = error;
        return value;
    }

    private KsValue ReadData(KsObject obj, KsyAttribute attribute, KsyDataType type, KsStream io, int node,
        IKsEvalScope scope)
    {
        switch (type)
        {
            case KsyIntType t:
                return KsValue.FromInt(io.ReadInteger(t.Size, t.Signed, IsBigEndian(t.Order, t.Size, obj, attribute)));
            case KsyFloatType t:
                return KsValue.FromFloat(io.ReadFloat(t.Size, IsBigEndian(t.Order, t.Size, obj, attribute)));
            case KsyBitType t:
            {
                var bits = io.ReadBits(t.Width, t.BitOrder == KsyByteOrder.Be);
                return t.IsBool ? KsValue.FromBool(bits != 0) : KsValue.FromInt(bits);
            }
            case KsySwitchType switchType:
                return ReadSwitch(obj, attribute, switchType, io, node, scope);
            case KsyUserType user when !HasSize(attribute):
                return ReadUser(obj, attribute, user, io, node, scope);
            case KsyNativeType native when !HasSize(attribute):
                return ReadNative(attribute, native, io, node, scope);
            default:
                return ReadSized(obj, attribute, type, io, node, scope);
        }
    }

    private KsValue ReadSwitch(KsObject obj, KsyAttribute attribute, KsySwitchType switchType, KsStream io,
        int node, IKsEvalScope scope)
    {
        var path = attribute.Path;
        var on = Evaluate(switchType.On, scope, path, "type/switch-on");
        KsyDataType? chosen = null;
        KsyDataType? fallback = null;
        foreach (var switchCase in switchType.Cases)
        {
            if (switchCase.Match is not { } match)
            {
                fallback = switchCase.Type;
                continue;
            }
            if (Equal(match, on, Evaluate(match, scope, path, "type/cases"), path, "type/cases"))
            {
                chosen = switchCase.Type;
                break;
            }
        }

        chosen ??= fallback;
        if (chosen is not null) return ReadData(obj, attribute, chosen, io, node, scope);
        return attribute.Size is not null || attribute.SizeEos
            ? ReadSized(obj, attribute, RawBytes, io, node, scope)
            : KsValue.Null;
    }

    private static FileStructureError? Validate(KsyValidation validation, KsValue value, KsyAttribute attribute,
        IKsEvalScope scope) => validation switch
    {
        KsyValidEq eq => ValidateEq(eq, value, scope, attribute.Path),
        KsyValidRange range => ValidateRange(range, value, scope, attribute.Path),
        KsyValidAnyOf anyOf => ValidateAnyOf(anyOf, value, scope, attribute.Path),
        KsyValidInEnum => ValidateInEnum(value),
        KsyValidExpr expr => ValidateExpr(expr, value, scope, attribute.Path),
    };

    private static FileStructureError? ValidateEq(KsyValidEq eq, KsValue value, IKsEvalScope scope, string path)
    {
        var expected = Evaluate(eq.Value, scope, path, "valid");
        return Equal(eq.Value, value, expected, path, "valid")
            ? null
            : new FileStructureError(FileStructureErrorKind.ValidEq, [Show(expected), Show(value)],
                $"Validation failed: expected {Show(expected)}, got {Show(value)}");
    }

    private static FileStructureError? ValidateRange(KsyValidRange range, KsValue value, IKsEvalScope scope,
        string path)
    {
        if (range.Min is { } min)
        {
            var limit = Evaluate(min, scope, path, "valid/min");
            if (Compare(min, value, limit, path, "valid/min") < 0)
            {
                return new FileStructureError(FileStructureErrorKind.ValidMin, [Show(value), Show(limit)],
                    $"Validation failed: {Show(value)} is less than {Show(limit)}");
            }
        }
        if (range.Max is { } max)
        {
            var limit = Evaluate(max, scope, path, "valid/max");
            if (Compare(max, value, limit, path, "valid/max") > 0)
            {
                return new FileStructureError(FileStructureErrorKind.ValidMax, [Show(value), Show(limit)],
                    $"Validation failed: {Show(value)} is greater than {Show(limit)}");
            }
        }
        return null;
    }

    private static FileStructureError? ValidateAnyOf(KsyValidAnyOf anyOf, KsValue value, IKsEvalScope scope,
        string path)
    {
        foreach (var option in anyOf.Values)
        {
            if (Equal(option, value, Evaluate(option, scope, path, "valid/any-of"), path, "valid/any-of"))
                return null;
        }
        return new FileStructureError(FileStructureErrorKind.ValidAnyOf, [Show(value)],
            $"Validation failed: {Show(value)} is not any of the allowed values");
    }

    private static FileStructureError? ValidateInEnum(KsValue value) =>
        value.Kind == KsValueKind.Enum && value.EnumType.GetName(value.EnumValue) is null
            ? new FileStructureError(FileStructureErrorKind.ValidInEnum, [value.EnumType.Name, Show(value)],
                $"Validation failed: {Show(value)} is not defined in enum '{value.EnumType.Name}'")
            : null;

    private static FileStructureError? ValidateExpr(KsyValidExpr expr, KsValue value, IKsEvalScope scope,
        string path) =>
        EvaluateBool(expr.Condition, new KsScope(scope) { Underscore = value }, path, "valid/expr")
            ? null
            : new FileStructureError(FileStructureErrorKind.ValidExpr, [Show(value)],
                $"Validation failed: {Show(value)} does not satisfy the expression");

    private static string Show(KsValue value) => KsyDescriptions.Describe(value).Text;

    private static bool HasSize(KsyAttribute attribute) =>
        attribute.Size is not null || attribute.SizeEos || attribute.Terminator is not null;

    private KsValue ReadUser(KsObject caller, KsyAttribute attribute, KsyUserType user, KsStream io, int node,
        IKsEvalScope scope)
    {
        var args = new KsValue[user.Arguments.Count];
        for (var i = 0; i < args.Length; i++)
        {
            var value = Evaluate(user.Arguments[i], scope, attribute.Path, "type");
            if (user.Type.Params[i].Enum is { } enumType && value.Kind == KsValueKind.Int)
                value = KsValue.FromEnum(enumType, value.AsInt);
            args[i] = value;
        }

        IKsStruct? parent = caller;
        if (attribute.Parent is { } parentExpr)
        {
            var value = Evaluate(parentExpr, scope, attribute.Path, "parent");
            parent = value.Kind switch
            {
                KsValueKind.Struct => value.AsStruct,
                KsValueKind.Bool when !value.AsBool => null,
                _ => throw new KsyParseException(
                    $"{attribute.Path}/parent: Expected an object (got {KsValue.KindName(value.Kind)})"),
            };
        }

        var child = ReadObject(user.Type, caller, parent, io, args, node);
        return KsValue.FromStruct(child);
    }

    private static bool IsBigEndian(KsyByteOrder? order, int size, KsObject obj, KsyAttribute attribute)
    {
        if (size == 1) return true;
        var resolved = order ?? obj.Endian
            ?? throw new KsyParseException($"{attribute.Path}: Endianness is not determined");
        return resolved == KsyByteOrder.Be;
    }

    private KsValue ReadSized(KsObject obj, KsyAttribute attribute, KsyDataType type, KsStream io, int node,
        IKsEvalScope scope)
    {
        var range = ReadRange(attribute, io, scope);
        var processed = attribute.Process is { } process
            ? Process(process, Load(io, range, attribute), scope, attribute)
            : null;
        return type switch
        {
            KsyBytesType => processed is null
                ? KsValue.FromBytes(new KsStreamBytes(io, range, options.MaxBytesLoad, ChargeLoad))
                : KsValue.FromBytes(processed),
            KsyStrType s => KsValue.FromString(s.Encoding.GetString(processed ?? Load(io, range, attribute))),
            KsyUserType user => ReadUser(obj, attribute, user, Window(io, range, processed), node, scope),
            KsyNativeType native => ReadNative(attribute, native, Window(io, range, processed), node, scope),
            _ => throw new KsyParseException($"{attribute.Path}: Unsupported data type"),
        };
    }

    private KsValue ReadNative(KsyAttribute attribute, KsyNativeType native, KsStream io, int node,
        IKsEvalScope scope)
    {
        var name = native.Native.Name;
        var args = new KsValue[native.Arguments.Count];
        for (var i = 0; i < args.Length; i++) args[i] = Evaluate(native.Arguments[i], scope, attribute.Path, "type");
        io.AlignToByte();
        var start = io.Position;
        KsyNativeResult result;
        try
        {
            result = native.Native.Read(io, args);
        }
        catch (Exception e) when (e is not KsyParseException and not OutOfMemoryException and not OperationCanceledException)
        {
            throw NativeError(name, e.Message, $"{attribute.Path}: Native type '{name}' failed: {e.Message}");
        }

        if (result.Consumed < 0 || result.Consumed > io.Size - start)
        {
            var detail = $"consumed {result.Consumed} byte(s) but {io.Size - start} remain";
            throw NativeError(name, detail, $"{attribute.Path}: Native type '{name}' {detail}");
        }
        io.Seek(start + result.Consumed);

        if (result.Nodes.Count > 0) Nodes.Row(node).FixedDescription = ("", ValueKind.None);
        AddNativeNodes(attribute, name, io, result.Nodes, node, start, start + result.Consumed);
        if (result.Error is { } error)
            throw NativeError(name, error, $"{attribute.Path}: Native type '{name}' failed: {error}");

        var consumed = new KsRange(start, result.Consumed);
        return KsValue.FromBytes(new KsStreamBytes(io, consumed, options.MaxBytesLoad, ChargeLoad));
    }

    private void AddNativeNodes(KsyAttribute attribute, string name, KsStream io,
        IReadOnlyList<KsyNativeNode> nodes, int parent, long from, long to)
    {
        foreach (var child in nodes)
        {
            if (child.Position < from || child.Length < 0 || child.Position > to - child.Length)
            {
                const string detail = "returned a node outside the bytes it read";
                throw NativeError(name, detail, $"{attribute.Path}: Native type '{name}' {detail}");
            }

            var childNode = NewNode(child.Name, KsyNodeTable.None, null, io, child.Position);
            ref var row = ref Nodes.Row(childNode);
            row.End = child.Position + child.Length;
            row.FixedDescription = (child.Description, child.ValueKind);
            Nodes.Attach(KsyNodeSlot.ChildOf(parent), childNode);
            AddNativeNodes(attribute, name, io, child.Children, childNode, child.Position,
                child.Position + child.Length);
        }
    }

    private static KsyParseException NativeError(string name, string detail, string message) =>
        new(new FileStructureError(FileStructureErrorKind.Native, [name, detail], message));

    private static KsStream Window(KsStream io, KsRange range, byte[]? processed) =>
        processed is null ? io.Substream(range.Start, range.Length) : KsStream.FromBytes(processed, io.CancellationToken);

    private static KsRange ReadRange(KsyAttribute attribute, KsStream io, IKsEvalScope scope)
    {
        KsRange raw;
        if (attribute.Size is { } size)
            raw = io.ReadRange(EvaluateLong(size, scope, attribute.Path, "size"));
        else if (attribute.SizeEos)
            raw = io.ReadToEnd();
        else if (attribute.Terminator is { } terminator)
            return io.ReadTerminated(terminator, attribute.Include, attribute.Consume, attribute.EosError);
        else
            throw new KsyParseException($"{attribute.Path}: Size is not specified");
        return io.Truncate(raw, attribute.PadRight, attribute.Terminator, attribute.Include);
    }

    private byte[] Load(KsStream io, KsRange range, KsyAttribute attribute)
    {
        if (range.Length > options.MaxBytesLoad)
        {
            throw new KsyParseException(FileStructureError.BytesLoadLimit(range.Length, options.MaxBytesLoad,
                $"{attribute.Path}: Byte array of {range.Length} bytes is too large to load (limit {options.MaxBytesLoad})"));
        }
        ChargeLoad(range.Length);
        return io.ReadArray(range);
    }

    private byte[] Process(KsyProcess process, byte[] data, IKsEvalScope scope, KsyAttribute attribute)
    {
        var argument = process.Argument is { } expr ? Evaluate(expr, scope, attribute.Path, "process") : KsValue.Null;
        byte[] result;
        try
        {
            result = process.Kind switch
            {
                KsyProcessKind.Zlib => KsProcess.Zlib(data, options.MaxDecompressedSize),
                KsyProcessKind.Xor => KsProcess.Xor(data, argument),
                KsyProcessKind.Rol => KsProcess.Rotate(data, argument, true),
                _ => KsProcess.Rotate(data, argument, false),
            };
        }
        catch (KsExpressionException e)
        {
            throw ExpressionError(attribute.Path, "process", e);
        }
        ChargeLoad(result.Length);
        return result;
    }

    private KsValue ReadContents(KsyAttribute attribute, byte[] expected, KsStream io, int node,
        IKsEvalScope scope)
    {
        var actual = io.ReadArray(io.ReadRange(expected.Length));
        if (attribute.Process is { } process) actual = Process(process, actual, scope, attribute);
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            Nodes.Row(node).Error = new FileStructureError(FileStructureErrorKind.ContentsMismatch,
                [KsyDescriptions.Hex(expected), KsyDescriptions.Hex(actual)],
                $"Contents mismatch: expected {KsyDescriptions.Hex(expected)}, got {KsyDescriptions.Hex(actual)}");
        }
        Nodes.Row(node).IsText = KsyDescriptions.IsPrintable(expected) && KsyDescriptions.IsPrintable(actual);
        return KsValue.FromBytes(actual);
    }
}
