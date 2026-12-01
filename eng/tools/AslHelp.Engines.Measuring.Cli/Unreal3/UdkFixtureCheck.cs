using AslHelp.Engines.Unreal;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Represents the fixture class and the spawned object that <see cref="UdkFixtureCheck.Run"/> reads the fixture value from.
/// </summary>
/// <param name="Class">The class called FixtureData.</param>
/// <param name="Instance">The spawned object of the class.</param>
internal sealed record UdkFixture(
    Address Class,
    Address Instance);

/// <summary>
///     Checks the offsets found against the value the fixture game sets when play begins.
/// </summary>
internal static class UdkFixtureCheck
{
    /// <summary>
    ///     Represents the name of the class the fixture game spawns.
    /// </summary>
    public const string ClassName = "FixtureData";

    /// <summary>
    ///     Represents the value the fixture game writes into the field.
    /// </summary>
    public const int ExpectedValue = 1337;

    /// <summary>
    ///     Represents the name of the field to read.
    /// </summary>
    public const string FieldName = "IntValue";

    private const string DefaultObjectPrefix = "Default__";
    private const int UnknownOffset = -1;

    /// <summary>
    ///     Reads the field of the spawned object through the offsets found and refuses any other value than <see cref="ExpectedValue"/>.
    /// </summary>
    /// <param name="memory">The memory of the process.</param>
    /// <param name="measured">The objects found and the reader with the offsets found.</param>
    /// <param name="offsets">The offsets found.</param>
    /// <param name="logger">The logger for the value read.</param>
    /// <returns>
    ///     The fixture class and its spawned object
    ///     or a failure when Children, Next or Offset was not found, the class, the spawned object or the field does not exist,
    ///     the fields, the offset of the field or the value do not read or the value is not <see cref="ExpectedValue"/>.
    /// </returns>
    public static Result<UdkFixture> Run(IMemoryReader memory, UdkMeasuredObjects measured, IReadOnlyDictionary<string, int> offsets, ILogger logger)
    {
        foreach (string member in (string[])[UdkMembers.Children, UdkMembers.Next, UdkMembers.Offset])
        {
            if (!offsets.ContainsKey(member))
            {
                return new MeasureError(UdkSR.FormatFixtureCheckNeeds(member));
            }
        }

        var objects = measured.Reader;
        StructReader structReader = new(
            memory,
            objects,
            new StructLayout(UnknownOffset, offsets[UdkMembers.Children]),
            new ChildLayout(offsets[UdkMembers.Next]));

        // Compare the class and not only the name, because a property of the game has the same name as the class.
        var fixtureClass = measured.ObjectsByBaseName[ClassName]
            .FirstOrDefault(obj => objects.ClassOf(obj).UnwrapOr(Address.Zero) == measured.ClassClass);

        if (fixtureClass == Address.Zero)
        {
            return new MeasureError(UdkSR.FormatClassNotFound(ClassName));
        }

        // Try the objects with the base name of the class first, because the game spawns the instance as the class name with a number
        // and each other object costs 1 read.
        // Skip the class default objects, because they have the class too but not the value the game sets.
        // Skip an object whose name does not read, because a live instance always has a name.
        var instance = measured.ObjectsByBaseName[ClassName]
            .Concat(measured.ObjectsByBaseName
                .Where(static group => group.Key is { } name && !name.StartsWith(DefaultObjectPrefix, StringComparison.Ordinal))
                .SelectMany(static group => group))
            .FirstOrDefault(obj => objects.ClassOf(obj).UnwrapOr(Address.Zero) == fixtureClass);

        if (instance == Address.Zero)
        {
            return new MeasureError(UdkSR.FixtureInstanceNotFound);
        }

        var field = Address.Zero;
        ResultError? firstNameError = null;

        foreach (var child in structReader.ChildrenOf(fixtureClass))
        {
            if (!child.TryUnwrap(out var address, out var chainError))
            {
                return new MeasureError(UdkSR.FixtureChildrenUnreadable, chainError);
            }

            // Go on past a name that does not read, because the field behind it can still be IntValue.
            if (!objects.NameOf(address).TryUnwrap(out string? name, out var nameError))
            {
                firstNameError ??= nameError;

                continue;
            }

            if (string.Equals(name, FieldName, StringComparison.Ordinal))
            {
                field = address;

                break;
            }
        }

        if (field == Address.Zero)
        {
            return firstNameError is null
                ? new MeasureError(UdkSR.FixtureFieldNotFound)
                : new MeasureError(UdkSR.FixtureFieldNameUnreadable, firstNameError);
        }

        var offsetAddress = field + offsets[UdkMembers.Offset];

        if (!memory.Read<int>(offsetAddress).TryUnwrap(out int fieldOffset, out var error))
        {
            return new MeasureError(UdkSR.FormatFixtureOffsetUnreadable(offsetAddress), error);
        }

        var valueAddress = instance + fieldOffset;

        if (!memory.Read<int>(valueAddress).TryUnwrap(out int value, out error))
        {
            return new MeasureError(UdkSR.FormatFixtureValueUnreadable(valueAddress), error);
        }

        if (value != ExpectedValue)
        {
            return new MeasureError(UdkSR.FormatFixtureValueWrong(ExpectedValue, value));
        }

        logger.FixtureValueRead(value, instance);

        return new UdkFixture(fixtureClass, instance);
    }
}
