using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents the reads of a property whose value is the address of an object, which a path goes on through.
/// </summary>
/// <param name="property">The object or weak object property.</param>
/// <param name="classReader">The reader of the game.</param>
internal abstract class PointerAccess(
    UnrealProperty property,
    ClassReader classReader) : ValueAccess<Address>(property)
{
    /// <inheritdoc/>
    public sealed override bool StepReadsMemory => true;

    /// <summary>
    ///     Gets the reader of the game.
    /// </summary>
    protected ClassReader ClassReader { get; } = classReader;

    /// <inheritdoc/>
    public sealed override Result<Container> Step(IMemoryReader memory, Address container)
    {
        return Read(memory, container, Address.Zero).TryUnwrap(out var target, out var error)
            ? new Container(target, null)
            : error;
    }
}
