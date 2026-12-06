using System;
using System.Collections.Generic;
using ZeroIchi.Models.FileStructure.Ksy.Expressions;
using ZeroIchi.Models.FileStructure.Ksy.Model;

namespace ZeroIchi.Models.FileStructure.Ksy.Runtime;

internal sealed partial class KsyRun
{
    public KsValue GetInstance(KsObject obj, int index)
    {
        var attribute = obj.Type.Instances[index];
        ref var state = ref obj.Instance(index);
        if (TryGetResult(state, attribute, out var result)) return result;
        if (_frozen) return GetFrozenInstance(obj, index, attribute);

        EnterNesting();
        state.Status = KsyInstanceStatus.Evaluating;
        try
        {
            var value = attribute.Kind == KsyAttributeKind.ValueInstance
                ? EvaluateValueInstance(obj, index, attribute)
                : ReadParseInstance(obj, index, attribute);
            state.Value = value;
            state.Status = KsyInstanceStatus.Done;
            return value;
        }
        catch (Exception e) when (MarkFailed(obj, index, e))
        {
            throw;
        }
        finally
        {
            _depth--;
        }
    }

    private KsValue GetFrozenInstance(KsObject obj, int index, KsyAttribute attribute)
    {
        if (attribute.Kind != KsyAttributeKind.ValueInstance) throw new KsExpressionException($"Instance '{attribute.Id}' was not evaluated", -1, 0);

        var key = (obj, index);
        if (_frozenInstances.TryGetValue(key, out var state) && TryGetResult(state, attribute, out var result)) return result;

        EnterNesting();
        _frozenInstances[key] = new KsObject.InstanceState { Status = KsyInstanceStatus.Evaluating };
        try
        {
            var value = EvaluateValueInstance(obj, index, attribute);
            _frozenInstances[key] = new KsObject.InstanceState { Status = KsyInstanceStatus.Done, Value = value };
            return value;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _frozenInstances[key] = new KsObject.InstanceState { Status = KsyInstanceStatus.Failed, Error = ErrorOf(e) };
            throw;
        }
        finally
        {
            _depth--;
        }
    }

    private static bool TryGetResult(in KsObject.InstanceState state, KsyAttribute attribute, out KsValue value)
    {
        switch (state.Status)
        {
            case KsyInstanceStatus.Done:
                value = state.Value;
                return true;
            case KsyInstanceStatus.Failed:
                throw new KsyParseException(state.Error!);
            case KsyInstanceStatus.Evaluating:
                throw new KsyParseException($"{attribute.Path}: Cyclic reference to instance '{attribute.Id}'");
            default:
                value = default;
                return false;
        }
    }

    private static bool MarkFailed(KsObject obj, int index, Exception e)
    {
        if (e is OperationCanceledException) return false;
        ref var state = ref obj.Instance(index);
        state.Status = KsyInstanceStatus.Failed;
        state.Error = ErrorOf(e);
        return false;
    }

    private KsValue EvaluateValueInstance(KsObject obj, int index, KsyAttribute attribute)
    {
        if (attribute.If is { } condition && !EvaluateBool(condition, obj, attribute.Path, "if")) return KsValue.Null;

        if (_frozen) return ComputeValue(obj, attribute);

        var node = NewNode(attribute.Id, KsyNodeTable.None, attribute.Id, null, 0);
        Nodes.Attach(KsyNodeSlot.InstanceOf(obj.Node, index), node);
        return Guard(node, (obj, attribute, node), static (run, s) =>
        {
            var value = ComputeValue(s.obj, s.attribute);
            run.Nodes.Row(s.node).Value = value;
            return value;
        });
    }

    private static KsValue ComputeValue(KsObject obj, KsyAttribute attribute)
    {
        var value = Evaluate(attribute.Value!, obj, attribute.Path, "value");
        return attribute.Enum is { } enumType && value.Kind == KsValueKind.Int
            ? KsValue.FromEnum(enumType, value.AsInt)
            : value;
    }

    private KsValue ReadParseInstance(KsObject obj, int index, KsyAttribute attribute)
    {
        if (attribute.If is { } condition && !EvaluateBool(condition, obj, attribute.Path, "if")) return KsValue.Null;

        var io = obj.Stream;
        if (attribute.Io is { } ioExpr)
        {
            var value = Evaluate(ioExpr, obj, attribute.Path, "io");
            io = value.Kind == KsValueKind.Stream && value.AsStream is KsStream stream
                ? stream
                : throw new KsyParseException(
                    $"{attribute.Path}/io: Expected a stream (got {KsValue.KindName(value.Kind)})");
        }

        KsStream.State? saved = attribute.Pos is null ? null : io.SaveState();
        try
        {
            if (attribute.Pos is { } pos) io.Seek(EvaluateLong(pos, obj, attribute.Path, "pos"));
            return ReadAttribute(obj, attribute, io, KsyNodeSlot.InstanceOf(obj.Node, index), obj);
        }
        finally
        {
            if (saved is { } state) io.RestoreState(state);
        }
    }

    private void EvaluateForDisplay()
    {
        for (var i = 0; i < _objects.Count; i++)
        {
            var obj = _objects[i];
            if (Nodes.Row(obj.Node).IsIncomplete) continue;

            for (var j = 0; j < obj.Type.Instances.Count; j++)
            {
                if (obj.Instance(j).Status != KsyInstanceStatus.Unevaluated) continue;
                try
                {
                    GetInstance(obj, j);
                }
                catch (Exception e) when (e is not OutOfMemoryException and not OperationCanceledException && !IsLimit(e))
                {
                    if (Nodes.Instance(obj.Node, j) == KsyNodeTable.None)
                    {
                        var id = obj.Type.Instances[j].Id;
                        var node = Nodes.Add(id, KsyNodeTable.None, id, null, 0);
                        ref var row = ref Nodes.Row(node);
                        row.Error = ErrorOf(e);
                        row.End = 0;
                        Nodes.Attach(KsyNodeSlot.InstanceOf(obj.Node, j), node);
                    }
                }
            }
        }
    }
}
