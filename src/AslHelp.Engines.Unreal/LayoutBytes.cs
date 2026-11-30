using AslHelp.Memory;
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AslHelp.Engines.Unreal;

/// <summary>
///     Decodes numbers that a read copied as raw bytes, in the byte order of the memory layout of the game.
/// </summary>
/// <remarks>
///     The typed reads of AslHelp.Memory apply the byte order of the layout themselves,
///     so only a read into a span of bytes, which takes several values in 1 read, needs this.
/// </remarks>
internal static class LayoutBytes
{
    private static readonly ByteOrder _processOrder = BitConverter.IsLittleEndian ? ByteOrder.LittleEndian : ByteOrder.BigEndian;

    /// <summary>
    ///     Reads the number of type <typeparamref name="T"/> at the start of <paramref name="bytes"/>.
    /// </summary>
    /// <typeparam name="T">The type of the number, like <see cref="int"/>, <see cref="ulong"/> or <see cref="char"/>.</typeparam>
    /// <param name="bytes">The bytes, at least as many as the size of <typeparamref name="T"/>.</param>
    /// <param name="order">The byte order of the game.</param>
    /// <returns>
    ///     The number.
    /// </returns>
    public static T Read<T>(ReadOnlySpan<byte> bytes, ByteOrder order)
        where T : unmanaged
    {
        var value = MemoryMarshal.Read<T>(bytes);

        return order == _processOrder ? value : Reverse(value);
    }

    /// <summary>
    ///     Turns each number that a read copied as raw bytes from the byte order of the game into the byte order of the process.
    /// </summary>
    /// <remarks>
    ///     Leaves the numbers as they are when both byte orders are the same or a number is 1 byte.
    /// </remarks>
    /// <typeparam name="T">The type of the numbers, like <see cref="int"/>, <see cref="ulong"/> or <see cref="char"/>.</typeparam>
    /// <param name="values">The numbers, which the call changes in place.</param>
    /// <param name="order">The byte order of the game.</param>
    public static void ToProcessOrder<T>(Span<T> values, ByteOrder order)
        where T : unmanaged
    {
        if (order == _processOrder || Unsafe.SizeOf<T>() == 1)
        {
            return;
        }

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Reverse(values[i]);
        }
    }

    // Reverse the bytes through the integer of the same size, because only a number of 2, 4 or 8 bytes has a byte order to turn.
    private static T Reverse<T>(T value)
        where T : unmanaged
    {
        switch (Unsafe.SizeOf<T>())
        {
            case sizeof(ushort):
            {
                ushort reversed = BinaryPrimitives.ReverseEndianness(Unsafe.As<T, ushort>(ref value));
                return Unsafe.As<ushort, T>(ref reversed);
            }

            case sizeof(uint):
            {
                uint reversed = BinaryPrimitives.ReverseEndianness(Unsafe.As<T, uint>(ref value));
                return Unsafe.As<uint, T>(ref reversed);
            }

            case sizeof(ulong):
            {
                ulong reversed = BinaryPrimitives.ReverseEndianness(Unsafe.As<T, ulong>(ref value));
                return Unsafe.As<ulong, T>(ref reversed);
            }

            default:
            {
                return value;
            }
        }
    }
}
