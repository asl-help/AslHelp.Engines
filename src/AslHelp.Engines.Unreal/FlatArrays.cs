using AslHelp.Memory;

namespace AslHelp.Engines.Unreal;

/// <summary>
///     Provides the read of 1 pointer of a flat engine array, which the engine moves when it grows.
/// </summary>
internal static class FlatArrays
{
    /// <summary>
    ///     Reads the pointer at <paramref name="index"/> of the data of the array at <paramref name="array"/>.
    /// </summary>
    /// <remarks>
    ///     Reads the data pointer again after the read and reads the pointer from the new data when it moved,
    ///     because the engine frees the old data when the array grows and each index keeps its place in the new data.
    ///     Keeps the first read, a failed one too, when the data pointer didn't move or doesn't read.
    /// </remarks>
    /// <param name="memory">The memory to read from.</param>
    /// <param name="array">The address of the array, which starts with the data pointer.</param>
    /// <param name="data">The data pointer that the read starts with.</param>
    /// <param name="index">The index of the pointer.</param>
    /// <param name="slot">The address that the pointer was read from, for the failure.</param>
    /// <returns>
    ///     The pointer or the failure of the read.
    /// </returns>
    public static Result<Address> ReadPointer(IMemoryReader memory, Address array, Address data, int index, out Address slot)
    {
        int pointerSize = memory.Layout.PointerSize;
        slot = data + ((long)index * pointerSize);
        var read = memory.ReadPointer(slot);

        if (memory.ReadPointer(array).TryUnwrap(out var moved, out _) && moved != data)
        {
            slot = moved + ((long)index * pointerSize);
            read = memory.ReadPointer(slot);
        }

        return read;
    }
}
