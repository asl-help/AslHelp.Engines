using AslHelp.Memory;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Finds the slot of a key in the sparse array of a set or a map.
/// </summary>
/// <remarks>
///     Compares the key of each used slot in slot order, because a lookup without the hash of the engine can't jump to the slot.
///     A number key reads the keys of every slot in 1 read, a name key reads the ids and numbers in 1 read and compares the kept texts,
///     and a string key compares the lengths before it reads any characters, so a lookup on every tick reads little more than the sparse array.
/// </remarks>
/// <typeparam name="TKey">The type of a key.</typeparam>
/// <param name="sparseArray">The sparse array of the set or the map.</param>
/// <param name="keyAccess">The read of the key in a slot.</param>
/// <param name="slotSize">The size of 1 slot in bytes.</param>
internal sealed class SparseLookup<TKey>(
    SparseArray sparseArray,
    ValueAccess<TKey> keyAccess,
    int slotSize)
{
    private readonly ValueAccess<TKey> _keyAccess = keyAccess;
    private readonly SparseArray _sparseArray = sparseArray;

    /// <summary>
    ///     Gets the size of 1 slot in bytes.
    /// </summary>
    public int SlotSize { get; } = slotSize;

    /// <summary>
    ///     Finds the used slot whose key equals <paramref name="key"/>.
    /// </summary>
    /// <param name="memory">The memory to read from.</param>
    /// <param name="container">The address of the object or struct with the set or the map.</param>
    /// <param name="key">The key in the key type.</param>
    /// <returns>
    ///     The address of the slot, <see cref="Address.Zero"/> when the key isn't in a used slot or a failure when a read fails.
    /// </returns>
    public Result<Address> Find(IMemoryReader memory, Address container, TKey key)
    {
        if (!_sparseArray.ReadSlots(memory, container).TryUnwrap(out var slots, out var error)
            || !_keyAccess.FindUsed(memory, _sparseArray, slots.Data, slots.SlotCount, SlotSize, key).TryUnwrap(out int slot, out error))
        {
            return error;
        }

        return slot < 0 ? Address.Zero : slots.Data + ((long)slot * SlotSize);
    }
}
