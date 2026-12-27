using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System.Collections.Generic;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Represents the fixture class with the readers of its fields
///     and the spawned object that <see cref="UdkFixtureCheck.Run"/> reads the fixture value from.
/// </summary>
/// <param name="Class">The class called FixtureData.</param>
/// <param name="Instance">The spawned object of the class.</param>
/// <param name="FieldReader">The reader of the fields of a class.</param>
/// <param name="NameReader">The reader of the name of a field.</param>
internal sealed record UdkFixture(
    Address Class,
    Address Instance,
    StructReader FieldReader,
    ObjectReader NameReader)
{
    /// <summary>
    ///     Enumerates each field of <paramref name="klass"/> and its name in chain order.
    /// </summary>
    /// <remarks>
    ///     Skips a field whose name does not read and ends at the first link that does not read.
    /// </remarks>
    /// <param name="klass">The address of the class.</param>
    /// <returns>
    ///     The name and the address of each field.
    /// </returns>
    public IEnumerable<(string Name, Address Field)> NamedFieldsOf(Address klass)
    {
        foreach (var child in FieldReader.ChildrenOf(klass))
        {
            if (!child.TryUnwrap(out var field))
            {
                yield break;
            }

            if (NameReader.NameOf(field).TryUnwrap(out string? name))
            {
                yield return (name, field);
            }
        }
    }
}
