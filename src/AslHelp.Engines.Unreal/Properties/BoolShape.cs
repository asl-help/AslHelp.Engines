using AslHelp.Engines.Unreal.Errors;
using AslHelp.Memory;
using System;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents where a bool property keeps the mask of its bit and creates the access that reads the bit.
/// </summary>
/// <remarks>
///     Unreal Engine 3 keeps a 4-byte mask with the 1 bit of the bool. Unreal Engine 4 and 5 keep a byte offset and a 1-byte field mask,
///     which is 0xFF for a native bool and the mask of the bit for a bitfield, like <c>uint8 bFirst : 1</c>.
///     Either way a read tests 1 byte of the value.
/// </remarks>
internal sealed class BoolShape
{
    private readonly int? _bitMaskOffset;
    private readonly int _byteOffsetOffset;
    private readonly int _fieldMaskOffset;

    private BoolShape(int? bitMaskOffset, int byteOffsetOffset, int fieldMaskOffset)
    {
        _bitMaskOffset = bitMaskOffset;
        _byteOffsetOffset = byteOffsetOffset;
        _fieldMaskOffset = fieldMaskOffset;
    }

    /// <summary>
    ///     Creates the shape of a 4-byte mask in the property, which is how Unreal Engine 3 stores bools.
    /// </summary>
    /// <param name="bitMaskOffset">The offset of the mask in the property.</param>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static BoolShape BitMask(int bitMaskOffset)
    {
        return new BoolShape(bitMaskOffset, 0, 0);
    }

    /// <summary>
    ///     Creates the shape of a byte offset and a 1-byte mask in the property, which is how Unreal Engine 4 and 5 store bools.
    /// </summary>
    /// <param name="byteOffsetOffset">The offset of the byte offset in the property.</param>
    /// <param name="fieldMaskOffset">The offset of the field mask in the property.</param>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static BoolShape ByteMask(int byteOffsetOffset, int fieldMaskOffset)
    {
        return new BoolShape(null, byteOffsetOffset, fieldMaskOffset);
    }

    /// <summary>
    ///     Reads the mask of <paramref name="property"/> and creates the access that reads its bit.
    /// </summary>
    /// <param name="memory">The memory to read from.</param>
    /// <param name="property">The property.</param>
    /// <returns>
    ///     The access or a failure when the mask doesn't read or a 4-byte mask doesn't have a bit or has bits in more than 1 byte.
    /// </returns>
    public Result<PropertyAccess> Bind(IMemoryReader memory, UnrealProperty property)
    {
        return _bitMaskOffset is { } bitMaskOffset
            ? BindBitMask(memory, property, bitMaskOffset)
            : BindByteMask(memory, property);
    }

    // Test the byte of the 4-byte mask that has the bit, because a bool owns 1 bit of the word.
    // Read the mask as raw bytes, so the byte with the bit sits at the same offset as in the value in either byte order.
    private static Result<PropertyAccess> BindBitMask(IMemoryReader memory, UnrealProperty property, int bitMaskOffset)
    {
        var address = property.Address + bitMaskOffset;
        Span<byte> mask = stackalloc byte[sizeof(uint)];

        if (memory.Read(address, mask).TryUnwrapErr(out var error))
        {
            return ValueError.MemberUnreadable(ValueError.Member.BoolMask, property.Name, address, error);
        }

        int byteOffset = 0;
        int bytesWithBits = 0;

        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i] != 0)
            {
                byteOffset = i;
                bytesWithBits++;
            }
        }

        // Fail a mask without a bit or with bits in 2 bytes, because the bit of a real bool is in 1 byte and the offset of the mask is wrong then.
        if (bytesWithBits != 1)
        {
            return ValueError.BoolMaskInvalid(property.Name, address, LayoutBytes.Read<uint>(mask, memory.Layout.ByteOrder), bitMaskOffset);
        }

        return new BoolAccess(property, byteOffset, mask[byteOffset]);
    }

    private Result<PropertyAccess> BindByteMask(IMemoryReader memory, UnrealProperty property)
    {
        var byteOffsetAddress = property.Address + _byteOffsetOffset;

        if (!memory.Read<byte>(byteOffsetAddress).TryUnwrap(out byte byteOffset, out var error))
        {
            return ValueError.MemberUnreadable(ValueError.Member.BoolMask, property.Name, byteOffsetAddress, error);
        }

        var fieldMaskAddress = property.Address + _fieldMaskOffset;

        if (!memory.Read<byte>(fieldMaskAddress).TryUnwrap(out byte fieldMask, out error))
        {
            return ValueError.MemberUnreadable(ValueError.Member.BoolMask, property.Name, fieldMaskAddress, error);
        }

        // Fail a field mask of 0, because a real one is 0xFF or the bit of a bitfield and every read would be false.
        return fieldMask == 0
            ? ValueError.BoolFieldMaskZero(property.Name, fieldMaskAddress, _fieldMaskOffset)
            : new BoolAccess(property, byteOffset, fieldMask);
    }
}

file sealed class BoolAccess(
    UnrealProperty property,
    int byteOffset,
    byte fieldMask) : ValueAccess<bool>(property)
{
    private readonly int _byteOffset = byteOffset;
    private readonly byte _fieldMask = fieldMask;

    public override Result<bool> Read(IMemoryReader memory, Address container, bool last)
    {
        var address = container + Property.Offset + _byteOffset;

        return memory.Read<byte>(address).TryUnwrap(out byte bits, out var error)
            ? (bits & _fieldMask) != 0
            : ValueError.Unreadable(container, Property.Name, address, error);
    }
}
