using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents the kind of an <c>FString</c>, which reads as its UTF-16 text without the terminator.
/// </summary>
internal sealed class StringKind : LayoutKind<StringLayout>
{
    private const string ClassName = "StrProperty";

    /// <inheritdoc/>
    public override IReadOnlyList<string> ClassNames { get; } = [ClassName];

    /// <inheritdoc/>
    public override TResult Accept<TResult>(PropertyVisitor<TResult> visitor, UnrealProperty property)
    {
        return visitor.VisitValue<string>(property);
    }

    /// <summary>
    ///     Reads the offsets of the data pointer and the count of the array inside an <c>FString</c>.
    /// </summary>
    /// <remarks>
    ///     Adds <c>FString.Data</c>, the offset of the array in the string, when the document has it. Unreal Engine 3 documents don't.
    /// </remarks>
    /// <param name="profile">The offsets of the document.</param>
    /// <returns>
    ///     The layout or a failure with the missing offsets of the array.
    /// </returns>
    public override Result<StringLayout> Read(KindProfile profile)
    {
        var offsets = profile.For(ClassName);
        int array = offsets.ReadOrNull("FString", "Data") ?? 0;
        int data = offsets.Read("FScriptArray", "Data");
        int count = offsets.Read("FScriptArray", "ArrayNum");

        return offsets.Finish(new StringLayout(array + data, array + count));
    }

    /// <inheritdoc/>
    protected override Result<PropertyAccess> Bind(UnrealProperty property, ClassReader classReader, StringLayout layout)
    {
        return new StringAccess(property, layout, classReader.Bounds.MaxChars);
    }
}

file sealed class StringAccess(
    UnrealProperty property,
    StringLayout layout,
    int maxChars) : ValueAccess<string>(property)
{
    private readonly StringLayout _layout = layout;

    private char[] _chars = [];
    private byte[] _slots = [];

    // Read the slots in 1 read and compare the length of each used slot first, so only a used slot of the same length reads its characters.
    public override Result<int> FindUsed(IMemoryReader memory, SparseArray sparseArray, Address data, int slotCount, int slotSize, string value)
    {
        if (slotCount == 0)
        {
            return -1;
        }

        if (Property.Offset < 0)
        {
            return ValueError.OffsetNegative(Property.Name, Property.Offset);
        }

        // Read up to the count of the last slot, so the count of every slot is inside the bytes of the read.
        long end = ((long)(slotCount - 1) * slotSize) + Property.Offset + _layout.Count + sizeof(int);

        if (end > MaxSpan)
        {
            return base.FindUsed(memory, sparseArray, data, slotCount, slotSize, value);
        }

        if (_slots.Length < end)
        {
            _slots = new byte[Math.Max((int)end, (int)Math.Min(_slots.Length * 2L, int.MaxValue))];
        }

        var slots = _slots.AsSpan(0, (int)end);

        if (memory.Read(data, slots).TryUnwrapErr(out var error))
        {
            return ValueError.Unreadable(data, Property.Name, data, error);
        }

        for (int slot = 0; slot < slotCount; slot++)
        {
            if (!sparseArray.IsUsed(slot))
            {
                continue;
            }

            // Skip a slot of another length. The count includes the terminator, so 0 and 1 are both empty.
            int count = LayoutBytes.Read<int>(slots.Slice((slot * slotSize) + Property.Offset + _layout.Count), memory.Layout.ByteOrder);

            if (count >= 0 && Math.Max(count - 1, 0) != value.Length)
            {
                continue;
            }

            if (!Matches(memory, data + ((long)slot * slotSize), value).TryUnwrap(out bool matches, out error))
            {
                return error;
            }

            if (matches)
            {
                return slot;
            }
        }

        return -1;
    }

    public override Result<string> Read(IMemoryReader memory, Address container, string? last)
    {
        if (!ReadChars(memory, container).TryUnwrap(out int length, out var error))
        {
            return error;
        }

        // Return the last text when it's equal, so a text that doesn't change doesn't allocate.
        return last is not null && _chars.AsSpan(0, length).SequenceEqual(last.AsSpan()) ? last : new string(_chars, 0, length);
    }

    public override Result<bool> Matches(IMemoryReader memory, Address container, string value)
    {
        return ReadChars(memory, container).TryUnwrap(out int length, out var error)
            ? _chars.AsSpan(0, length).SequenceEqual(value.AsSpan())
            : error;
    }

    // Read the characters into the kept buffer and return their number without the terminator.
    private Result<int> ReadChars(IMemoryReader memory, Address container)
    {
        var start = container + Property.Offset;
        var countAddress = start + _layout.Count;

        if (!memory.Read<int>(countAddress).TryUnwrap(out int count, out var error))
        {
            return ValueError.Unreadable(container, Property.Name, countAddress, error);
        }

        if (count < 0)
        {
            return ValueError.StringCountNegative(Property.Name, count);
        }

        // Read 0 and 1 as empty without the data, because the count includes the terminator and an empty FString doesn't allocate.
        if (count <= 1)
        {
            return 0;
        }

        int length = count - 1;

        if (length > maxChars)
        {
            return ValueError.StringTooLong(Property.Name, length, maxChars);
        }

        var dataAddress = start + _layout.Data;

        if (!memory.ReadPointer(dataAddress).TryUnwrap(out var data, out error))
        {
            return ValueError.Unreadable(container, Property.Name, dataAddress, error);
        }

        if (data == Address.Zero)
        {
            return ValueError.StringDataNull(Property.Name, length);
        }

        if (_chars.Length < length)
        {
            _chars = new char[Math.Max(length, (int)Math.Min(_chars.Length * 2L, int.MaxValue))];
        }

        var chars = _chars.AsSpan(0, length);

        if (memory.Read(data, MemoryMarshal.AsBytes(chars)).TryUnwrapErr(out error))
        {
            return ValueError.Unreadable(container, Property.Name, data, error);
        }

        LayoutBytes.ToProcessOrder(chars, memory.Layout.ByteOrder);

        return length;
    }
}
