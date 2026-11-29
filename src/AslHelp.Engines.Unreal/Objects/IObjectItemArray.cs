using AslHelp.Memory;

namespace AslHelp.Engines.Unreal.Objects;

/// <summary>
///     Provides the reads of 1 position of an object array, which weak pointers and slot checks use to find their object.
/// </summary>
internal interface IObjectItemArray : IObjectArray
{
    /// <summary>
    ///     Reads the object and the serial number at position <paramref name="index"/>, which is how a weak pointer finds its object.
    /// </summary>
    /// <param name="index">The position, 0 or above.</param>
    /// <returns>
    ///     The item, an empty item for a position past the count or a failure when a read fails.
    ///     A shape that doesn't keep serial numbers returns <see langword="null"/> as the serial number.
    /// </returns>
    Result<ObjectItem> ReadItem(int index);

    /// <summary>
    ///     Reads the object at position <paramref name="index"/> without the serial numbers that 4.0 to 4.10 keep apart from the array,
    ///     which is how a slot check finds whether the slot still has its object.
    /// </summary>
    /// <param name="index">The position, 0 or above.</param>
    /// <returns>
    ///     The object, <see cref="Address.Zero"/> for an empty position or a position past the count or a failure when a read fails.
    /// </returns>
    Result<Address> ReadObject(int index);
}
