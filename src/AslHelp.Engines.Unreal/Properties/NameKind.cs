using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents the kind of a name, which reads as the text of its id in the name table with its number, like <c>Actor_4</c>.
/// </summary>
internal sealed class NameKind : LayoutKind<NameValueLayout>
{
    private const string ClassName = "NameProperty";

    /// <inheritdoc/>
    public override IReadOnlyList<string> ClassNames { get; } = [ClassName];

    /// <inheritdoc/>
    public override TResult Accept<TResult>(PropertyVisitor<TResult> visitor, UnrealProperty property)
    {
        return visitor.VisitValue<string>(property);
    }

    /// <summary>
    ///     Reads the offsets of the id and the number inside a name.
    /// </summary>
    /// <remarks>
    ///     Reads the id under the member name of the engine of the profile, like <c>ComparisonIndex</c>.
    /// </remarks>
    /// <param name="profile">The offsets of the document.</param>
    /// <returns>
    ///     The layout or a failure with the missing offsets.
    /// </returns>
    public override Result<NameValueLayout> Read(KindProfile profile)
    {
        var offsets = profile.For(ClassName);
        int index = offsets.Read("FName", profile.NameIndexMember);
        int number = offsets.Read("FName", "Number");

        return offsets.Finish(new NameValueLayout(index, number));
    }

    /// <inheritdoc/>
    protected override Result<PropertyAccess> Bind(UnrealProperty property, ClassReader classReader, NameValueLayout layout)
    {
        return new NameAccess(property, layout, classReader.NameTable);
    }
}

file sealed class NameAccess(
    UnrealProperty property,
    NameValueLayout layout,
    INameTable nameTable) : ValueAccess<string>(property)
{
    private const int MaxKeptTexts = 1024;

    private readonly NameValueLayout _layout = layout;
    private readonly INameTable _nameTable = nameTable;

    // Keep the text of each id and number, because the name table read allocates the text and a name array or key reads many names.
    private readonly Dictionary<long, string> _texts = [];

    private byte[] _slots = [];

    // Read the slots in 1 read and compare the kept text of each used slot, so a lookup reads the name table only for a name it hasn't seen.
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

        // Read up to the end of the name of the last slot, so the id and the number of every slot are inside the bytes of the read.
        long end = ((long)(slotCount - 1) * slotSize) + Property.Offset + Math.Max(_layout.Index, _layout.Number) + sizeof(int);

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

        var order = memory.Layout.ByteOrder;

        for (int slot = 0; slot < slotCount; slot++)
        {
            if (!sparseArray.IsUsed(slot))
            {
                continue;
            }

            var name = slots.Slice((slot * slotSize) + Property.Offset);
            int id = LayoutBytes.Read<int>(name.Slice(_layout.Index), order);
            int number = LayoutBytes.Read<int>(name.Slice(_layout.Number), order);

            if (!TextOf(data + ((long)slot * slotSize) + Property.Offset, id, number).TryUnwrap(out string? text, out error))
            {
                return error;
            }

            if (text == value)
            {
                return slot;
            }
        }

        return -1;
    }

    public override Result<string> Read(IMemoryReader memory, Address container, string? last)
    {
        var address = container + Property.Offset;
        var idAddress = address + _layout.Index;

        if (!memory.Read<int>(idAddress).TryUnwrap(out int id, out var error))
        {
            return ValueError.Unreadable(container, Property.Name, idAddress, error);
        }

        var numberAddress = address + _layout.Number;

        return memory.Read<int>(numberAddress).TryUnwrap(out int number, out error)
            ? TextOf(address, id, number)
            : ValueError.Unreadable(container, Property.Name, numberAddress, error);
    }

    // Take the text of an id and a number from the kept texts and read the name table only for one that isn't kept.
    private Result<string> TextOf(Address address, int id, int number)
    {
        if (number < 0)
        {
            return PropertyError.NameNumberNegative(address, number);
        }

        long key = ((long)id << 32) | (uint)number;

        if (_texts.TryGetValue(key, out string? kept))
        {
            return kept;
        }

        if (!_nameTable.Read(id).TryUnwrap(out string? text, out var error))
        {
            return error;
        }

        // Clear the kept texts at the bound, because a long-running game keeps creating names.
        if (_texts.Count >= MaxKeptTexts)
        {
            _texts.Clear();
        }

        string name = NameMembers.Join(text, number);
        _texts.Add(key, name);

        return name;
    }
}
