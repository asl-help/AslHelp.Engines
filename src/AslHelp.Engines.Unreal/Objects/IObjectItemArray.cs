namespace AslHelp.Engines.Unreal.Objects;

/// <summary>
///     Provides the reads of 1 position of an object array, which weak pointers use to find their object.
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
}
