using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Unreal.Properties;

/// <summary>
///     Represents the kind of a struct in an object, which a path goes into by the offset of the property without a pointer read.
/// </summary>
/// <remarks>
///     A struct reads as a <see cref="StructValue"/> with its members by name in offset order, each in the type of its kind,
///     also as an element of an array, a set or a map.
/// </remarks>
internal sealed class StructKind : LayoutKind<int>
{
    private const string ClassName = "StructProperty";

    /// <inheritdoc/>
    public override IReadOnlyList<string> ClassNames { get; } = [ClassName];

    /// <inheritdoc/>
    public override TResult Accept<TResult>(PropertyVisitor<TResult> visitor, UnrealProperty property)
    {
        return visitor.VisitStruct(property);
    }

    /// <summary>
    ///     Reads the offset of the pointer to the struct type in a struct property.
    /// </summary>
    /// <param name="profile">The offsets of the document.</param>
    /// <returns>
    ///     The offset or a failure with its path.
    /// </returns>
    public override Result<int> Read(KindProfile profile)
    {
        var offsets = profile.For(ClassName);

        return offsets.Finish(offsets.ReadProperty(ClassName, "Struct"));
    }

    /// <summary>
    ///     Creates the access that goes into the struct of <paramref name="property"/>.
    /// </summary>
    /// <remarks>
    ///     Reads the pointer to the struct type and its name once, because the engine doesn't change a loaded property.
    /// </remarks>
    /// <param name="property">The property.</param>
    /// <param name="classReader">The reader of the game.</param>
    /// <param name="layout">The offset of the pointer to the struct type.</param>
    /// <returns>
    ///     The access or a failure when the struct pointer or the name of the struct doesn't read.
    /// </returns>
    protected override Result<PropertyAccess> Bind(UnrealProperty property, ClassReader classReader, int layout)
    {
        var address = property.Address + layout;

        if (!classReader.Memory.ReadPointer(address).TryUnwrap(out var structType, out var error))
        {
            return ValueError.StructTypeUnreadable(property.Name, address, error);
        }

        if (structType == Address.Zero)
        {
            return new FailedAccess(property, ValueError.StructTypeNull(property.Name, property.Address, layout));
        }

        return classReader.StructAt(structType).TryUnwrap(out var type, out error)
            ? new StructAccess(property, type, classReader)
            : error;
    }
}

file sealed class StructAccess(
    UnrealProperty property,
    UnrealClass structType,
    ClassReader classReader) : ValueAccess<StructValue>(property)
{
    private readonly ClassReader _classReader = classReader;
    private readonly UnrealClass _structType = structType;

    private StructMembers? _members;

    // A member that fails every read fails every read of the whole struct too.
    public override bool AlwaysFails => _members is { AlwaysFails: true };

    public override Result<StructValue> Read(IMemoryReader memory, Address container, StructValue? last)
    {
        if (_members is null)
        {
            List<UnrealProperty> members = [];

            foreach (var item in _classReader.PropertiesOf(_structType.Address))
            {
                if (!item.TryUnwrap(out var member, out var error))
                {
                    return error;
                }

                members.Add(member);
            }

            if (!StructMembers.Bind(_structType.Name, members).TryUnwrap(out _members, out var bindError))
            {
                return bindError;
            }
        }

        return _members.Read(memory, container + Property.Offset, last);
    }

    public override Result<Container> Step(IMemoryReader memory, Address container)
    {
        return new Container(container + Property.Offset, _structType);
    }
}

// Read the members of 1 struct type boxed, with the names shared by every value it reads.
file sealed class StructMembers
{
    private readonly PropertyAccess[] _accesses;
    private readonly string[] _names;
    private readonly object?[] _scratch;
    private readonly string _typeName;

    private StructMembers(string typeName, string[] names, PropertyAccess[] accesses)
    {
        _typeName = typeName;
        _names = names;
        _accesses = accesses;
        _scratch = new object?[accesses.Length];
        AlwaysFails = Array.Exists(accesses, static access => access.AlwaysFails);
    }

    public bool AlwaysFails { get; }

    // Bind each member in offset order. A member of a kind the library doesn't read binds to an access that fails each read.
    public static Result<StructMembers> Bind(string typeName, IReadOnlyList<UnrealProperty> members)
    {
        var ordered = members.OrderBy(static member => member.Offset).ToArray();
        var accesses = new PropertyAccess[ordered.Length];

        for (int i = 0; i < ordered.Length; i++)
        {
            if (!ordered[i].Bind().TryUnwrap(out accesses[i]!, out var error))
            {
                return error;
            }
        }

        return new StructMembers(typeName, [.. ordered.Select(static member => member.Name)], accesses);
    }

    public Result<StructValue> Read(IMemoryReader memory, Address structAddress, StructValue? last)
    {
        // Pass on the boxes of last only when it comes from this struct type, because a class change can bring another struct.
        var lastValues = last is not null && ReferenceEquals(last.Names, _names) ? last.Values : null;
        bool same = lastValues is not null;

        for (int i = 0; i < _accesses.Length; i++)
        {
            object? lastValue = lastValues?[i];

            if (!_accesses[i].ReadBoxed(memory, structAddress, lastValue).TryUnwrap(out object? value, out var error))
            {
                return error;
            }

            _scratch[i] = value;
            same &= ReferenceEquals(value, lastValue);
        }

        return same ? last! : new StructValue(_typeName, _names, [.. _scratch]);
    }
}
