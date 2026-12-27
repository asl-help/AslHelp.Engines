using AslHelp.Engines.Unreal.Objects;
using AslHelp.Memory;
using System;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Describes the objects that <see cref="UdkMembers.Measure"/> read.
/// </summary>
/// <param name="ObjectsByBaseName">
///     The objects of the object array by base name, the name without its number, or <see langword="null"/> for a name that does not read.
/// </param>
/// <param name="ClassClass">The class called Class.</param>
/// <param name="Reader">The reader with the offsets found.</param>
internal sealed record UdkMeasuredObjects(
    ILookup<string?, Address> ObjectsByBaseName,
    Address ClassClass,
    ObjectReader Reader)
{
    /// <summary>
    ///     Determines whether the class of <paramref name="obj"/> is called <paramref name="name"/>.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <param name="name">The name of the class.</param>
    /// <returns>
    ///     <see langword="true"/> when the class has that name, <see langword="false"/> when it has another name or a read fails.
    /// </returns>
    public bool ClassNameIs(Address obj, string name)
    {
        return Reader.ClassOf(obj).TryUnwrap(out var klass)
            && string.Equals(Reader.NameOf(klass).UnwrapOrDefault(), name, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Finds the class called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Compares the class of each object with that name, because a property or a spawned object can have the name of a class.
    /// </remarks>
    /// <param name="name">The name of the class.</param>
    /// <returns>
    ///     The address of the class or <see cref="Address.Zero"/> when no class has that name.
    /// </returns>
    public Address FindClass(string name)
    {
        return ObjectsByBaseName[name].FirstOrDefault(obj => Reader.ClassOf(obj).UnwrapOr(Address.Zero) == ClassClass);
    }
}
