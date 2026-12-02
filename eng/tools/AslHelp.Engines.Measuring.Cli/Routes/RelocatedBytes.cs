using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;

namespace AslHelp.Engines.Measuring.Cli.Routes;

/// <summary>
///     Represents the bytes of an image that change when the loader moves the image away from its preferred base.
/// </summary>
/// <remarks>
///     <para>
///         Windows puts an image at a multiple of 64 KiB, so a move adds a multiple of 0x10000 to each relocated address
///         and the 2 low bytes of the address never change.
///         A 32-bit image can get any base in the 4 GiB of a 32-bit process, so bytes 2 and 3 of a 32-bit address can take any value.
///         A 64-bit image gets a base below 0x8000_0000_0000, where the user space ends, so bytes 2 to 5 of a 64-bit address change
///         and bytes 6 and 7 stay 0, as in the file.
///     </para>
///     <para>
///         An image without <c>IMAGE_DLLCHARACTERISTICS_DYNAMIC_BASE</c> or without relocations loads at its preferred base,
///         so none of its bytes change.
///     </para>
/// </remarks>
internal sealed class RelocatedBytes
{
    private const int Dir64 = 10;
    private const int High = 1;
    private const int HighAdjust = 4;
    private const int HighLow = 3;

    private readonly ulong[] _bits;

    // Keep 1 bit per byte of the image and no list of RVAs, because an image of 70 MB has millions of changing bytes.
    private RelocatedBytes(ulong[] bits)
    {
        _bits = bits;
    }

    /// <summary>
    ///     Gets the bytes of an image that loads at its preferred base, which is none.
    /// </summary>
    public static RelocatedBytes None { get; } = new([]);

    /// <summary>
    ///     Gets a value indicating whether no byte changes.
    /// </summary>
    public bool IsEmpty => _bits.Length == 0;

    /// <summary>
    ///     Gets the RVA of each byte that changes, in ascending order, read from the bits on each enumeration.
    /// </summary>
    public IEnumerable<uint> Rvas
    {
        get
        {
            for (int word = 0; word < _bits.Length; word++)
            {
                for (ulong rest = _bits[word]; rest != 0; rest &= rest - 1)
                {
                    yield return (uint)((word * 64) + BitOperations.TrailingZeroCount(rest));
                }
            }
        }
    }

    /// <summary>
    ///     Reads the base relocation table of an image.
    /// </summary>
    /// <remarks>
    ///     Takes bytes 2 and 3 of each 32-bit address, bytes 2 to 5 of each 64-bit address and both bytes of the 16-bit word of a
    ///     high-half entry. A low-half entry adds the low 16 bits of the move, which are 0, so it doesn't change a byte.
    ///     Stops at a block whose size doesn't fit the table and leaves out the bytes at or past <paramref name="imageSize"/>.
    /// </remarks>
    /// <param name="table">The bytes of the table.</param>
    /// <param name="imageSize">The size of the image in memory.</param>
    /// <returns>
    ///     The bytes.
    /// </returns>
    public static RelocatedBytes Read(ReadOnlySpan<byte> table, uint imageSize)
    {
        ulong[] bits = new ulong[(imageSize + 63) / 64];
        bool any = false;
        int at = 0;

        while (at + 8 <= table.Length)
        {
            uint page = BinaryPrimitives.ReadUInt32LittleEndian(table[at..]);
            int size = BinaryPrimitives.ReadInt32LittleEndian(table[(at + 4)..]);

            if (size < 8 || size > table.Length - at)
            {
                break;
            }

            var entries = table[(at + 8)..(at + size)];

            for (int index = 0; index + 1 < entries.Length; index += 2)
            {
                ushort entry = BinaryPrimitives.ReadUInt16LittleEndian(entries[index..]);
                uint rva = page + (uint)(entry & 0xFFF);

                (int from, int to) = (entry >> 12) switch
                {
                    HighLow => (2, 4),
                    Dir64 => (2, 6),
                    High or HighAdjust => (0, 2),
                    _ => (0, 0),
                };

                for (int offset = from; offset < to; offset++)
                {
                    any |= Set(bits, rva + (uint)offset, imageSize);
                }

                // Skip the 2nd slot of a high-half entry with an adjustment, because it is the low half and not an entry.
                if (entry >> 12 == HighAdjust)
                {
                    index += 2;
                }
            }

            at += size;
        }

        return any ? new RelocatedBytes(bits) : None;
    }

    /// <summary>
    ///     Checks whether the byte at <paramref name="rva"/> changes.
    /// </summary>
    /// <param name="rva">The RVA of the byte.</param>
    /// <returns>
    ///     <see langword="true"/> if the loader changes the byte when it moves the image.
    /// </returns>
    public bool Contains(long rva)
    {
        long word = rva >> 6;

        return rva >= 0 && word < _bits.Length && (_bits[word] & (1UL << (int)(rva & 63))) != 0;
    }

    private static bool Set(ulong[] bits, uint rva, uint imageSize)
    {
        if (rva >= imageSize)
        {
            return false;
        }

        bits[rva >> 6] |= 1UL << (int)(rva & 63);

        return true;
    }
}
