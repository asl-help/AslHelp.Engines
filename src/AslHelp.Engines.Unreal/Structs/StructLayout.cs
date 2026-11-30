namespace AslHelp.Engines.Unreal.Structs;

/// <summary>
///     Represents the offsets inside a struct.
/// </summary>
/// <param name="SuperStruct">The offset of the pointer to the struct that this struct derives from.</param>
/// <param name="Children">The offset of the pointer to the first field.</param>
public sealed record StructLayout(
    int SuperStruct,
    int Children);
