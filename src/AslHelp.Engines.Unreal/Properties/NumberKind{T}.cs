using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents a kind whose value is 1 number of <typeparamref name="T"/> at the offset of the property, like <c>IntProperty</c>.
/// </summary>
/// <typeparam name="T">The type of the number.</typeparam>
/// <param name="className">The property class without a prefix, like <c>IntProperty</c>.</param>
internal sealed class NumberKind<T>(
    string className) : PropertyKind
    where T : unmanaged
{
    /// <inheritdoc/>
    public override IReadOnlyList<string> ClassNames { get; } = [className];

    /// <inheritdoc/>
    public override bool IsNumber => true;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(PropertyVisitor<TResult> visitor, UnrealProperty property)
    {
        return visitor.VisitValue<T>(property);
    }

    /// <inheritdoc/>
    public override Result<PropertyAccess> Bind(UnrealProperty property, ClassReader classReader)
    {
        return new NumberAccess<T>(property);
    }
}

file sealed class NumberAccess<T>(
    UnrealProperty property) : ValueAccess<T>(property)
    where T : unmanaged
{
    // Keep the bytes of elements that sit apart and the keys of the last lookup, so a read on every tick doesn't allocate.
    private byte[] _bytes = [];
    private T[] _keys = [];

    // Read the keys in runs of slots that fit in 1 read and compare them in the process, because a set or a map can have 1024 slots.
    // Skip a run without a used slot and stop at the run with the match, so large slots don't read the whole column.
    public override Result<int> FindUsed(IMemoryReader memory, SparseArray sparseArray, Address data, int slotCount, int slotSize, T value)
    {
        int size = Unsafe.SizeOf<T>();

        if (Property.Offset < 0)
        {
            return ValueError.OffsetNegative(Property.Name, Property.Offset);
        }

        if (slotSize < size)
        {
            return base.FindUsed(memory, sparseArray, data, slotCount, slotSize, value);
        }

        int perRun = Math.Max(1, Math.Min(slotCount, ((MaxSpan - Property.Offset - size) / slotSize) + 1));

        if (_keys.Length < perRun)
        {
            _keys = new T[Math.Max(perRun, (int)Math.Min(_keys.Length * 2L, int.MaxValue))];
        }

        var comparer = EqualityComparer<T>.Default;

        for (int first = 0; first < slotCount; first += perRun)
        {
            int count = Math.Min(perRun, slotCount - first);

            if (!sparseArray.IsAnyUsed(first, count))
            {
                continue;
            }

            var keys = _keys.AsSpan(0, count);

            if (ReadMany(memory, data + ((long)first * slotSize), slotSize, keys, []).TryUnwrapErr(out var error))
            {
                return error;
            }

            for (int i = 0; i < count; i++)
            {
                if (sparseArray.IsUsed(first + i) && comparer.Equals(keys[i], value))
                {
                    return first + i;
                }
            }
        }

        return -1;
    }

    public override Result<T> Read(IMemoryReader memory, Address container, T last)
    {
        var address = container + Property.Offset;

        return memory.Read<T>(address).TryUnwrap(out var value, out var error)
            ? value
            : ValueError.Unreadable(container, Property.Name, address, error);
    }

    // Read every element in 1 read, like the elements of an int array, and also when the numbers sit apart, like the keys of the pairs
    // of a map, because a read is a system call.
    public override Result ReadMany(IMemoryReader memory, Address data, int stride, Span<T> values, ReadOnlySpan<T> last)
    {
        int size = Unsafe.SizeOf<T>();

        if (values.IsEmpty)
        {
            return Result.Ok();
        }

        if (Property.Offset < 0)
        {
            return ValueError.OffsetNegative(Property.Name, Property.Offset);
        }

        if (stride == size && Property.Offset == 0)
        {
            if (memory.Read(data, MemoryMarshal.AsBytes(values)).TryUnwrapErr(out var error))
            {
                return ValueError.Unreadable(data, Property.Name, data, error);
            }

            LayoutBytes.ToProcessOrder(values, memory.Layout.ByteOrder);

            return Result.Ok();
        }

        long span = ((long)(values.Length - 1) * stride) + Property.Offset + size;

        return stride < size || span > MaxSpan
            ? base.ReadMany(memory, data, stride, values, last)
            : ReadApart(memory, data, stride, values, (int)span);
    }

    // Read the bytes from the first element to the end of the last one and take each number at its offset.
    private Result ReadApart(IMemoryReader memory, Address data, int stride, Span<T> values, int span)
    {
        if (_bytes.Length < span)
        {
            _bytes = new byte[Math.Max(span, (int)Math.Min(_bytes.Length * 2L, int.MaxValue))];
        }

        var bytes = _bytes.AsSpan(0, span);

        if (memory.Read(data, bytes).TryUnwrapErr(out var error))
        {
            return ValueError.Unreadable(data, Property.Name, data, error);
        }

        var order = memory.Layout.ByteOrder;

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = LayoutBytes.Read<T>(bytes.Slice((i * stride) + Property.Offset), order);
        }

        return Result.Ok();
    }
}
