using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;

namespace AslHelp.Engines.Unreal.Objects;

/// <summary>
///     Provides reads of the name, the class and the outer object of an object.
/// </summary>
/// <remarks>
///     Reads the memory on every call, because the game can free an object and reuse its address.
/// </remarks>
/// <param name="memory">The memory to read from.</param>
/// <param name="nameTable">The table that the name ids of the objects point into, in any storage shape.</param>
/// <param name="layout">The offsets inside an object.</param>
/// <exception cref="ArgumentNullException">
///     <paramref name="memory"/>, <paramref name="nameTable"/> or <paramref name="layout"/> is <see langword="null"/>.
/// </exception>
public sealed class ObjectReader(
    IMemoryReader memory,
    INameTable nameTable,
    ObjectLayout layout)
{
    private readonly ObjectLayout _layout = layout ?? throw new ArgumentNullException(nameof(layout));
    private readonly IMemoryReader _memory = memory ?? throw new ArgumentNullException(nameof(memory));
    private readonly INameTable _nameTable = nameTable ?? throw new ArgumentNullException(nameof(nameTable));

    /// <summary>
    ///     Gets the offset of the class pointer inside an object, for the failure of a caller that finds a class pointer of 0.
    /// </summary>
    internal int ClassOffset => _layout.Class;

    /// <summary>
    ///     Gets the offset of the outer pointer inside an object, for the failure of a caller that finds another outer object.
    /// </summary>
    internal int OuterOffset => _layout.Outer;

    /// <summary>
    ///     Reads the name of <paramref name="obj"/> as the engine prints it.
    /// </summary>
    /// <remarks>
    ///     Returns the base name for name number 0 and the base name, <c>_</c> and the number minus 1 for a number above 0,
    ///     such as <c>Actor_4</c> for number 5.
    /// </remarks>
    /// <param name="obj">The address of the object.</param>
    /// <returns>
    ///     The name or a failure with the object and the failed read when <paramref name="obj"/> is <see cref="Address.Zero"/>,
    ///     a read fails or the name number is negative.
    /// </returns>
    public Result<string> NameOf(Address obj)
    {
        if (obj == Address.Zero)
        {
            return ObjectError.NullObject();
        }

        var idAddress = obj + _layout.Name;

        if (!NameMembers.Read(_memory, idAddress).TryUnwrap(out var name, out var error))
        {
            return ObjectError.Unreadable(ObjectError.Member.Name, obj, idAddress, _layout.Name, error);
        }

        (int id, int number) = name;

        if (number < 0)
        {
            return ObjectError.NegativeNumber(obj, number, _layout.Name);
        }

        return _nameTable.Read(id).TryUnwrap(out string? text, out error)
            ? NameMembers.Join(text, number)
            : ObjectError.NameNotFound(obj, id, _layout.Name, error);
    }

    /// <summary>
    ///     Reads the class of <paramref name="obj"/>.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <returns>
    ///     The address of the class or a failure with the object and the failed read when <paramref name="obj"/> is <see cref="Address.Zero"/>
    ///     or the read fails. A class pointer of 0 returns <see cref="Address.Zero"/>.
    /// </returns>
    public Result<Address> ClassOf(Address obj)
    {
        if (obj == Address.Zero)
        {
            return ObjectError.NullObject();
        }

        var address = obj + _layout.Class;

        return _memory.ReadPointer(address).TryUnwrap(out var klass, out var error)
            ? klass
            : ObjectError.Unreadable(ObjectError.Member.Class, obj, address, _layout.Class, error);
    }

    /// <summary>
    ///     Reads the outer object of <paramref name="obj"/>.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <returns>
    ///     The address of the outer object or a failure with the object and the failed read when <paramref name="obj"/> is <see cref="Address.Zero"/>
    ///     or the read fails. An outer pointer of 0 returns <see cref="Address.Zero"/>.
    /// </returns>
    public Result<Address> OuterOf(Address obj)
    {
        if (obj == Address.Zero)
        {
            return ObjectError.NullObject();
        }

        var address = obj + _layout.Outer;

        return _memory.ReadPointer(address).TryUnwrap(out var outer, out var error)
            ? outer
            : ObjectError.Unreadable(ObjectError.Member.Outer, obj, address, _layout.Outer, error);
    }
}
