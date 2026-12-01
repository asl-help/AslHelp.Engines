using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Globalization;

namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a member that did not read from a property.
/// </summary>
/// <remarks>
///     Each failure is a <see langword="file"/> record that stores its values and formats <see cref="ResultError.Message"/> on get,
///     because a search that tries every offset fails millions of reads and reads none of the messages.
/// </remarks>
internal abstract record PropertyError : ResultError
{
    /// <summary>
    ///     Creates the error for a name of a field class that did not read.
    /// </summary>
    /// <remarks>
    ///     Prints the name id address with "from", because the number or the name table can fail too and the cause shows which read failed.
    /// </remarks>
    /// <param name="property">The address of the property.</param>
    /// <param name="klass">The address of the field class.</param>
    /// <param name="address">The address of the name id.</param>
    /// <param name="offset">The offset of the name id in the field class.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError ClassNameUnreadable(Address property, Address klass, Address address, int offset, ResultError cause)
    {
        return new ClassNameUnreadableError(property, klass, address, offset, cause);
    }

    /// <summary>
    ///     Creates the error for a pointer to the field class that is 0.
    /// </summary>
    /// <param name="property">The address of the property.</param>
    /// <param name="offset">The offset of the pointer in the property.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError ClassNull(Address property, int offset)
    {
        return new ClassNullError(property, offset);
    }

    /// <summary>
    ///     Creates the error for a field on the chain whose class pointer is 0.
    /// </summary>
    /// <param name="type">The address of the struct.</param>
    /// <param name="position">The position on the chain, with the first field at 1.</param>
    /// <param name="offset">The offset of the pointer in the field.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError FieldClassNull(Address type, int position, int offset)
    {
        return new FieldClassNullError(type, position, offset);
    }

    /// <summary>
    ///     Creates the error for a field on the chain whose class or super chain did not read.
    /// </summary>
    /// <param name="type">The address of the struct.</param>
    /// <param name="position">The position on the chain, with the first field at 1.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError FieldClassUnreadable(Address type, int position, ResultError cause)
    {
        return new FieldClassUnreadableError(type, position, cause);
    }

    /// <summary>
    ///     Creates the error for a property chain that goes on past the limit.
    /// </summary>
    /// <param name="type">The address of the struct.</param>
    /// <param name="limit">The number of properties that the chain stops after.</param>
    /// <param name="offset">The offset of the next pointer in a property.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError ListPastLimit(Address type, int limit, int offset)
    {
        return new ListPastLimitError(type, limit, offset);
    }

    /// <summary>
    ///     Creates the error for a name number below 0.
    /// </summary>
    /// <param name="address">The address of the name id.</param>
    /// <param name="number">The number read behind the name id.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError NameNumberNegative(Address address, int number)
    {
        return new NameNumberNegativeError(address, number);
    }

    /// <summary>
    ///     Creates the error for a property whose class or class name did not read.
    /// </summary>
    /// <param name="property">The address of the property.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError ObjectClassUnreadable(Address property, ResultError cause)
    {
        return new ObjectClassUnreadableError(property, cause);
    }

    /// <summary>
    ///     Creates the error for a member of a property that did not read.
    /// </summary>
    /// <param name="member">The member that did not read.</param>
    /// <param name="owner">The address of the property, or of the struct for <see cref="Member.List"/>.</param>
    /// <param name="address">The address of the failed read.</param>
    /// <param name="offset">The offset of the member in the property or the struct.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PropertyError Unreadable(Member member, Address owner, Address address, int offset, ResultError cause)
    {
        return new UnreadableError(member, owner, address, offset, cause);
    }

    /// <summary>
    ///     Specifies the member of a property that did not read.
    /// </summary>
    public enum Member
    {
        /// <summary>
        ///     The array size.
        /// </summary>
        ArrayDim,

        /// <summary>
        ///     The pointer to the field class.
        /// </summary>
        Class,

        /// <summary>
        ///     The element size.
        /// </summary>
        ElementSize,

        /// <summary>
        ///     The pointer of a struct to its first property.
        /// </summary>
        List,

        /// <summary>
        ///     The name, with the address of the name id as the address of the failed read.
        /// </summary>
        /// <remarks>
        ///     The message prints the address with "from", because the number or the name table can fail too and the cause shows which read failed.
        /// </remarks>
        Name,

        /// <summary>
        ///     The next pointer.
        /// </summary>
        Next,

        /// <summary>
        ///     The offset.
        /// </summary>
        Offset,
    }
}

file sealed record ClassNameUnreadableError(
    Address Property,
    Address Class,
    Address Address,
    int Offset,
    ResultError Cause) : PropertyError
{
    public override string Message
        => SR.FormatPropertyClassNameUnreadable(Class, Property, Address, Cause.Message, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record ClassNullError(
    Address Property,
    int Offset) : PropertyError
{
    public override string Message => SR.FormatPropertyClassNull(Property, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FieldClassNullError(
    Address Type,
    int Position,
    int Offset) : PropertyError
{
    public override string Message => SR.FormatPropertyFieldClassNull(Position, Type, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FieldClassUnreadableError(
    Address Type,
    int Position,
    ResultError Cause) : PropertyError
{
    public override string Message => SR.FormatPropertyFieldClassUnreadable(Position, Type, Cause.Message);
}

file sealed record ListPastLimitError(
    Address Type,
    int Limit,
    int Offset) : PropertyError
{
    public override string Message => SR.FormatPropertyListPastLimit(Type, Limit, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record NameNumberNegativeError(
    Address Address,
    int Number) : PropertyError
{
    public override string Message => SR.FormatPropertyNameNumberNegative(Address, Number);
}

file sealed record ObjectClassUnreadableError(
    Address Property,
    ResultError Cause) : PropertyError
{
    public override string Message => SR.FormatPropertyObjectClassUnreadable(Property, Cause.Message);
}

file sealed record UnreadableError(
    PropertyError.Member Part,
    Address Owner,
    Address Address,
    int Offset,
    ResultError Cause) : PropertyError
{
    public override string Message
    {
        get
        {
            string offset = Offset.ToString("X", CultureInfo.InvariantCulture);

            return Part switch
            {
                Member.ArrayDim => SR.FormatPropertyArrayDimUnreadable(Owner, Address, Cause.Message, offset),
                Member.Class => SR.FormatPropertyClassUnreadable(Owner, Address, Cause.Message, offset),
                Member.ElementSize => SR.FormatPropertyElementSizeUnreadable(Owner, Address, Cause.Message, offset),
                Member.List => SR.FormatPropertyListUnreadable(Owner, Address, Cause.Message, offset),
                Member.Name => SR.FormatPropertyNameUnreadable(Owner, Address, Cause.Message, offset),
                Member.Next => SR.FormatPropertyNextUnreadable(Owner, Address, Cause.Message, offset),
                Member.Offset => SR.FormatPropertyOffsetUnreadable(Owner, Address, Cause.Message, offset),
                _ => throw new InvalidOperationException(),
            };
        }
    }
}
