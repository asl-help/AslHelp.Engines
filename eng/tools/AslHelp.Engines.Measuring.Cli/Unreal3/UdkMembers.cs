using AslHelp.Engines.Unreal;
using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Lists the members to measure and finds their offsets through the classes of the Core package.
/// </summary>
/// <remarks>
///     Reads through <see cref="ObjectReader"/> and <see cref="StructReader"/> with the offsets found so far and -1 for the others.
///     Each search reads only the offsets found, so no read uses -1.
///     Each search then adds its offset to the layout the next search uses.
/// </remarks>
internal sealed class UdkMembers
{
    /// <summary>
    ///     Represents the report key of the pointer to the 1st field of a struct.
    /// </summary>
    public const string Children = "UStruct.Children";

    /// <summary>
    ///     Represents the report key of the size of 1 element of a property.
    /// </summary>
    public const string ElementSize = "UProperty.ElementSize";

    /// <summary>
    ///     Represents the report key of the shifted id of a name entry.
    /// </summary>
    public const string EntryIndex = "FNameEntry.Index";

    /// <summary>
    ///     Represents the report key of the text of a name entry.
    /// </summary>
    public const string EntryName = "FNameEntry.Name";

    /// <summary>
    ///     Represents the report key of the names of an enum.
    /// </summary>
    public const string EnumNames = "UEnum.Names";

    /// <summary>
    ///     Represents the report key of the pointer to the next field.
    /// </summary>
    public const string Next = "UField.Next";

    /// <summary>
    ///     Represents the report key of the pointer to the class of an object.
    /// </summary>
    public const string ObjectClass = "UObject.Class";

    /// <summary>
    ///     Represents the report key of the position of an object in the object array.
    /// </summary>
    public const string ObjectInternalInteger = "UObject.ObjectInternalInteger";

    /// <summary>
    ///     Represents the report key of the name id of an object.
    /// </summary>
    public const string ObjectName = "UObject.Name";

    /// <summary>
    ///     Represents the report key of the pointer to the outer object of an object.
    /// </summary>
    public const string ObjectOuter = "UObject.Outer";

    /// <summary>
    ///     Represents the report key of the offset of a property in its struct.
    /// </summary>
    public const string Offset = "UProperty.Offset";

    /// <summary>
    ///     Represents the report key of the pointer to the next property of a struct.
    /// </summary>
    public const string PropertyLinkNext = "UProperty.PropertyLinkNext";

    /// <summary>
    ///     Represents the report key of the size in bytes of the properties of a struct.
    /// </summary>
    public const string PropertySize = "UStruct.PropertySize";

    /// <summary>
    ///     Represents the report key of the pointer to the struct that a struct derives from.
    /// </summary>
    public const string SuperField = "UStruct.SuperField";

    /// <summary>
    ///     Represents the value of an offset that was not found.
    /// </summary>
    public const int UnknownOffset = -1;

    private const int LargestObjectSize = 0x200;
    private const int LargestOffset = 0x100;
    private const int LeastChildren = 5;
    private const int LeastNamedPercent = 95;
    private const int SampleLength = 512;

    private readonly int _indexOffset;
    private readonly IMemory _memory;
    private readonly INameTable _names;
    private readonly ILookup<string?, Address> _objectsByBaseName;
    private readonly Dictionary<string, int> _offsets;
    private readonly int _pointerSize;
    private readonly Dictionary<string, string> _unmeasured;

    private ObjectLayout _layout;
    private ObjectReader _objects;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UdkMembers"/> class.
    /// </summary>
    /// <param name="memory">The memory of the process.</param>
    /// <param name="names">The name array.</param>
    /// <param name="objects">The object array.</param>
    /// <param name="nameOffset">The offset of the name id in an object.</param>
    /// <param name="offsets">The offsets found so far.</param>
    /// <param name="unmeasured">The reasons for the members that were not found.</param>
    private UdkMembers(
        IMemory memory,
        UdkNameArray names,
        UdkObjectArray objects,
        int nameOffset,
        Dictionary<string, int> offsets,
        Dictionary<string, string> unmeasured)
    {
        _indexOffset = objects.IndexOffset;
        _memory = memory;
        _names = names.Table;
        _offsets = offsets;
        _pointerSize = memory.Layout.PointerSize;
        _unmeasured = unmeasured;
        _layout = new ObjectLayout(UnknownOffset, nameOffset, UnknownOffset);
        _objects = new ObjectReader(memory, _names, _layout);

        // Read every name once, because the readers do not cache and each class lookup would read all objects again.
        _objectsByBaseName = objects.Pointers.ToLookup(BaseNameOrNull);
    }

    /// <summary>
    ///     Finds the offset of every member and adds it to <paramref name="offsets"/> or adds the reason to <paramref name="unmeasured"/>.
    /// </summary>
    /// <param name="memory">The memory of the process.</param>
    /// <param name="names">The name array.</param>
    /// <param name="objects">The object array.</param>
    /// <param name="offsets">The offset of each member, by member.</param>
    /// <param name="unmeasured">The reason for each member that was not found, by member.</param>
    /// <returns>
    ///     The objects of the object array by base name, the class called Class and the reader with the offsets found
    ///     or a failure when the name, class or outer offset was not found or a class of the super chain does not exist.
    /// </returns>
    public static Result<UdkMeasuredObjects> Measure(
        IMemory memory,
        UdkNameArray names,
        UdkObjectArray objects,
        Dictionary<string, int> offsets,
        Dictionary<string, string> unmeasured)
    {
        offsets[EntryIndex] = names.Layout.Index;
        offsets[EntryName] = names.Layout.Name;
        offsets[ObjectInternalInteger] = objects.IndexOffset;

        if (!FindNameOffset(memory, names, objects).TryUnwrap(out int nameOffset, out var error))
        {
            return error;
        }

        UdkMembers members = new(memory, names, objects, nameOffset, offsets, unmeasured);

        if (!members.FindClassOffset().TryUnwrap(out var classClass, out error))
        {
            return error;
        }

        if (members.FindOuterAndStructMembers(classClass).TryUnwrapErr(out error))
        {
            return error;
        }

        return new UdkMeasuredObjects(members._objectsByBaseName, classClass, members._objects);
    }

    /// <summary>
    ///     Adds the only offset in <paramref name="fitting"/> to <paramref name="offsets"/> or adds a reason to <paramref name="unmeasured"/>.
    /// </summary>
    /// <param name="member">The report key of the member.</param>
    /// <param name="fitting">The offsets that fit the member.</param>
    /// <param name="reason">The reason when no offset fits.</param>
    /// <param name="formatAmbiguous">The function that formats the reason with the first 2 offsets when more than 1 offset fits.</param>
    /// <param name="offsets">The offset of each member, by member.</param>
    /// <param name="unmeasured">The reason for each member that was not found, by member.</param>
    public static void RecordOnlyFit(
        string member,
        IEnumerable<int> fitting,
        string reason,
        Func<string, string, string> formatAmbiguous,
        Dictionary<string, int> offsets,
        Dictionary<string, string> unmeasured)
    {
        var found = fitting.Take(2).ToList();

        if (found.Count == 1)
        {
            offsets[member] = found[0];
        }
        else
        {
            unmeasured[member] = found.Count == 0 ? reason : formatAmbiguous($"0x{found[0]:X}", $"0x{found[1]:X}");
        }
    }

    private static IEnumerable<int> OffsetsBy(int step)
    {
        for (int at = step; at < LargestOffset; at += step)
        {
            yield return at;
        }
    }

    private static List<Address> ReadableItems(IEnumerable<Result<Address>> items)
    {
        return [.. items.TakeWhile(static item => item.IsOk).Select(static item => item.Value)];
    }

    private static Result<int> FindNameOffset(IMemory memory, UdkNameArray names, UdkObjectArray objects)
    {
        var sample = ReadableItems(objects.Array.Read(SampleLength)).FindAll(static obj => obj != Address.Zero);
        int best = UnknownOffset;
        int mostDistinct = 0;

        foreach (int at in OffsetsBy(sizeof(int)))
        {
            if (at == objects.IndexOffset)
            {
                continue;
            }

            HashSet<string> distinct = [with(StringComparer.Ordinal)];
            int named = 0;

            foreach (var obj in sample)
            {
                // Count base names and leave out the number, because a count that grows along the array would make each name at a wrong offset distinct.
                if (memory.Read<int>(obj + at).TryUnwrap(out int id)
                    && memory.Read<int>(obj + at + sizeof(int)).TryUnwrap(out int number)
                    && number >= 0
                    && names.Table.Read(id).TryUnwrap(out string? name))
                {
                    named++;
                    _ = distinct.Add(name);
                }
            }

            // Compare the percentage in whole numbers, because named / sample.Count rounds down to 0.
            if (named * 100 >= sample.Count * LeastNamedPercent && distinct.Count > mostDistinct)
            {
                best = at;
                mostDistinct = distinct.Count;
            }
        }

        return best == UnknownOffset ? new MeasureError(UdkSR.NameOffsetNotFound) : best;
    }

    /// <summary>
    ///     Finds the class offset at which the object called Class points at itself.
    /// </summary>
    /// <returns>
    ///     The class called Class or a failure when the offset was not found.
    /// </returns>
    private Result<Address> FindClassOffset()
    {
        foreach (var obj in _objectsByBaseName["Class"])
        {
            int found = UnknownOffset;

            foreach (int at in OffsetsBy(_pointerSize))
            {
                if (at != _layout.Name && new ObjectReader(_memory, _names, _layout with { Class = at }).ClassOf(obj).UnwrapOr(Address.Zero) == obj)
                {
                    found = at;
                }
            }

            if (found != UnknownOffset)
            {
                UseLayout(_layout with { Class = found });

                return obj;
            }
        }

        return new MeasureError(UdkSR.ClassOffsetNotFound);
    }

    /// <summary>
    ///     Finds the outer offset and then every struct and property member.
    /// </summary>
    /// <param name="classClass">The class called Class.</param>
    /// <returns>
    ///     A failure when the outer offset was not found or a class of the super chain does not exist.
    /// </returns>
    private Result FindOuterAndStructMembers(Address classClass)
    {
        if (!RequireClass(classClass, "Field").TryUnwrap(out var fieldClass, out var error)
            || !RequireClass(classClass, "Object").TryUnwrap(out var objectClass, out error)
            || !FindOuterOffset(classClass, objectClass).TryUnwrap(out int outer, out error))
        {
            return error;
        }

        UseLayout(_layout with { Outer = outer });

        _offsets[ObjectClass] = _layout.Class;
        _offsets[ObjectName] = _layout.Name;
        _offsets[ObjectOuter] = _layout.Outer;

        if (!RequireClass(classClass, "State").TryUnwrap(out var stateClass, out error)
            || !RequireClass(classClass, "Struct").TryUnwrap(out var structClass, out error))
        {
            return error;
        }

        Address[] chain = [classClass, stateClass, structClass, fieldClass, objectClass];

        Record(SuperField, FindSuperOffset(chain), UdkSR.UnmeasuredSuperField);

        int sizeAt = Record(PropertySize, FindSizeOffset(chain), UdkSR.UnmeasuredPropertySize);

        var properties = FindChildren(objectClass);

        FindPropertyMembers(properties);
        FindEnumNames(fieldClass, sizeAt);

        return Result.Ok();
    }

    private Result<int> FindOuterOffset(Address classClass, Address objectClass)
    {
        int found = UnknownOffset;

        foreach (int at in OffsetsBy(_pointerSize))
        {
            if (at != _layout.Class && at != _layout.Name && at != _indexOffset)
            {
                ObjectReader reader = new(_memory, _names, _layout with { Outer = at });

                if (string.Equals(NameOrNull(reader.OuterOf(classClass).UnwrapOr(Address.Zero)), "Core", StringComparison.Ordinal)
                    && string.Equals(NameOrNull(reader.OuterOf(objectClass).UnwrapOr(Address.Zero)), "Core", StringComparison.Ordinal))
                {
                    found = at;
                }
            }
        }

        return found == UnknownOffset ? new MeasureError(UdkSR.OuterOffsetNotFound) : found;
    }

    private int FindSuperOffset(Address[] chain)
    {
        return OffsetsBy(_pointerSize).FirstOrDefault(
            at =>
            {
                var reader = Structs(new StructLayout(at, UnknownOffset), UnknownOffset);

                return reader.SuperOf(chain[^1]).UnwrapOr(Address.Zero) == Address.Zero
                    && chain.Zip(chain.Skip(1)).All(pair => reader.SuperOf(pair.First).UnwrapOr(Address.Zero) == pair.Second);
            },
            UnknownOffset);
    }

    private int FindSizeOffset(Address[] chain)
    {
        return OffsetsBy(sizeof(int)).FirstOrDefault(
            at =>
            {
                // Skip the index and the name id, because they can grow along the chain too and both sit in front of the size.
                if (at == _indexOffset || at == _layout.Name)
                {
                    return false;
                }

                // Compare along the chain, because each class adds members to the class it derives from.
                int smallest = ReadInt(chain[^1], at);

                return smallest > _layout.Outer
                    && smallest < LargestObjectSize
                    && chain.Zip(chain.Skip(1)).All(pair => ReadInt(pair.First, at) > ReadInt(pair.Second, at));
            },
            UnknownOffset);
    }

    /// <summary>
    ///     Finds the children and next offsets through the fields of the class Object.
    /// </summary>
    /// <param name="objectClass">The class called Object.</param>
    /// <returns>
    ///     The fields of the class Object or an empty list if the offsets were not found.
    /// </returns>
    private List<Address> FindChildren(Address objectClass)
    {
        foreach (int children in OffsetsBy(_pointerSize))
        {
            StructLayout layout = new(UnknownOffset, children);

            if (!Structs(layout, UnknownOffset).ChildrenOf(objectClass).Any(static field => field.IsOk))
            {
                continue;
            }

            foreach (int next in OffsetsBy(_pointerSize))
            {
                var fields = ReadableItems(Structs(layout, next).ChildrenOf(objectClass));
                var names = fields.ConvertAll(NameOrNull);

                if (fields.Count >= LeastChildren && names.Contains("Outer") && names.Contains("Name") && names.Contains("Class"))
                {
                    _offsets[Children] = children;
                    _offsets[Next] = next;

                    return fields;
                }
            }
        }

        _unmeasured[Children] = UdkSR.UnmeasuredChildren;
        _unmeasured[Next] = UdkSR.UnmeasuredChildren;

        return [];
    }

    /// <summary>
    ///     Finds the offset, element size and link offsets through the properties Outer, Name and Class of the class Object.
    /// </summary>
    /// <param name="fields">The fields of the class Object.</param>
    private void FindPropertyMembers(List<Address> fields)
    {
        if (fields.Count == 0)
        {
            string needs = UdkSR.FormatUnmeasuredNeeds(Children);

            _unmeasured[ElementSize] = needs;
            _unmeasured[Offset] = needs;
            _unmeasured[PropertyLinkNext] = needs;

            return;
        }

        var outer = FieldCalled(fields, "Outer");
        var name = FieldCalled(fields, "Name");
        var klass = FieldCalled(fields, "Class");

        int offset = OffsetsBy(sizeof(int)).FirstOrDefault(
            at => ReadInt(outer, at) == _layout.Outer && ReadInt(name, at) == _layout.Name && ReadInt(klass, at) == _layout.Class,
            UnknownOffset);

        // Allow 4 or 8 on Name, because a name is a 4-byte id with or without a 4-byte number.
        int elementSize = OffsetsBy(sizeof(int)).FirstOrDefault(
            at => at != offset && ReadInt(outer, at) == _pointerSize && ReadInt(klass, at) == _pointerSize && ReadInt(name, at) is 4 or 8,
            UnknownOffset);

        _ = Record(Offset, offset, UdkSR.UnmeasuredOffset);
        _ = Record(ElementSize, elementSize, UdkSR.UnmeasuredElementSize);
        _ = Record(PropertyLinkNext, FindLinkOffset(fields), UdkSR.UnmeasuredPropertyLinkNext);
    }

    /// <summary>
    ///     Finds the pointer that connects the properties of a struct and skips its other fields.
    /// </summary>
    /// <param name="fields">The fields of the class Object.</param>
    /// <returns>
    ///     The offset or -1 if it was not found.
    /// </returns>
    private int FindLinkOffset(List<Address> fields)
    {
        HashSet<Address> properties =
        [
            .. fields.Where(
                field => NameOrNull(_objects.ClassOf(field).UnwrapOr(Address.Zero)) is { } name
                    && name.EndsWith("Property", StringComparison.Ordinal)),
        ];

        return OffsetsBy(_pointerSize).FirstOrDefault(
            at =>
            {
                // Skip Next, because it connects the properties too in a struct that doesn't have any other fields.
                if (at == _offsets[Next])
                {
                    return false;
                }

                var pointers = properties.Select(property => ReadPointer(property, at)).ToList();

                return pointers.TrueForAll(pointer => pointer == Address.Zero || properties.Contains(pointer))
                    && pointers.Exists(pointer => pointer != Address.Zero);
            },
            UnknownOffset);
    }

    /// <summary>
    ///     Finds the names of an enum, whose offset is the size of the class Field.
    /// </summary>
    /// <remarks>
    ///     Takes the size without a check of its own, because the growth of the sizes along the chain of classes already checks its offset.
    /// </remarks>
    /// <param name="fieldClass">The class called Field.</param>
    /// <param name="sizeAt">The offset of the size of a class or -1 if it was not found.</param>
    private void FindEnumNames(Address fieldClass, int sizeAt)
    {
        if (sizeAt == UnknownOffset)
        {
            _unmeasured[EnumNames] = UdkSR.FormatUnmeasuredNeeds(PropertySize);

            return;
        }

        _offsets[EnumNames] = ReadInt(fieldClass, sizeAt);
    }

    private Address FieldCalled(List<Address> fields, string name)
    {
        return fields.Find(field => string.Equals(NameOrNull(field), name, StringComparison.Ordinal));
    }

    private Address FindClass(Address classClass, string name)
    {
        return _objectsByBaseName[name].FirstOrDefault(obj => _objects.ClassOf(obj).UnwrapOr(Address.Zero) == classClass);
    }

    // Read the base name without the number, because the lookups want base names and a full name allocates a string for each numbered object.
    private string? BaseNameOrNull(Address obj)
    {
        return obj != Address.Zero
            && _memory.Read<int>(obj + _layout.Name).TryUnwrap(out int id)
            && _names.Read(id).TryUnwrap(out string? name)
                ? name
                : null;
    }

    private string? NameOrNull(Address obj)
    {
        return _objects.NameOf(obj).UnwrapOrDefault();
    }

    private Result<Address> RequireClass(Address classClass, string name)
    {
        var found = FindClass(classClass, name);

        return found == Address.Zero ? new MeasureError(UdkSR.FormatClassNotFound(name)) : found;
    }

    private int Record(string member, int offset, string reason)
    {
        if (offset == UnknownOffset)
        {
            _unmeasured[member] = reason;
        }
        else
        {
            _offsets[member] = offset;
        }

        return offset;
    }

    private int ReadInt(Address obj, int at)
    {
        return _memory.Read<int>(obj + at).UnwrapOr(UnknownOffset);
    }

    private Address ReadPointer(Address obj, int at)
    {
        return _memory.ReadPointer(obj + at).UnwrapOr(Address.Zero);
    }

    private StructReader Structs(StructLayout layout, int next)
    {
        return new StructReader(_memory, _objects, layout, new ChildLayout(next));
    }

    private void UseLayout(ObjectLayout layout)
    {
        _layout = layout;
        _objects = new ObjectReader(_memory, _names, layout);
    }
}
