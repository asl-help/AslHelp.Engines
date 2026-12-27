namespace AslHelp.Engines.Unreal.Structs;

/// <summary>
///     Represents the offsets inside a field on the children chain of a struct,
///     which has every field through Unreal Engine 4.24 and only the functions from 4.25.
/// </summary>
/// <param name="Next">The offset of the pointer to the next field.</param>
public sealed record ChildLayout(
    int Next);
