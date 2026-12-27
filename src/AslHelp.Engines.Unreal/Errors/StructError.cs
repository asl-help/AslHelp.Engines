using AslHelp.Memory;
using System;
using System.Globalization;

namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a member that did not read from a struct or a field.
/// </summary>
/// <remarks>
///     Each failure is a <see langword="file"/> record that stores its values and formats <see cref="ResultError.Message"/> on get,
///     because a search that tries every offset fails millions of reads and reads none of the messages.
/// </remarks>
internal abstract record StructError : ResultError
{
    /// <summary>
    ///     Creates the error for a super chain that goes on past the limit.
    /// </summary>
    /// <param name="type">The address of the struct the chain starts from.</param>
    /// <param name="limit">The number of levels that the chain stops after.</param>
    /// <param name="offset">The offset of the super pointer in a struct.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static StructError ChainPastLimit(Address type, int limit, int offset)
    {
        return new ChainPastLimitError(type, limit, offset);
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
    public static StructError FieldClassNull(Address type, int position, int offset)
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
    public static StructError FieldClassUnreadable(Address type, int position, ResultError cause)
    {
        return new FieldClassUnreadableError(type, position, cause);
    }

    /// <summary>
    ///     Creates the error for a field chain that goes on past the limit.
    /// </summary>
    /// <param name="type">The address of the struct.</param>
    /// <param name="limit">The number of fields that the chain stops after.</param>
    /// <param name="offset">The offset of the next pointer in a field.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static StructError FieldsPastLimit(Address type, int limit, int offset)
    {
        return new FieldsPastLimitError(type, limit, offset);
    }

    /// <summary>
    ///     Creates the error for a first field whose outer object is not the struct.
    /// </summary>
    /// <param name="type">The address of the struct.</param>
    /// <param name="field">The address of the first field.</param>
    /// <param name="outer">The outer object of the field.</param>
    /// <param name="offset">The offset of the outer pointer in the field.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static StructError FirstFieldOuterMismatch(Address type, Address field, Address outer, int offset)
    {
        return new FirstFieldOuterMismatchError(type, field, outer, offset);
    }

    /// <summary>
    ///     Creates the error for a pointer of a struct or a field that did not read.
    /// </summary>
    /// <param name="member">The pointer that did not read.</param>
    /// <param name="owner">The address of the struct, or of the field for <see cref="Member.Next"/>.</param>
    /// <param name="address">The address of the pointer.</param>
    /// <param name="offset">The offset of the pointer in the struct or the field.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static StructError Unreadable(Member member, Address owner, Address address, int offset, ResultError cause)
    {
        return new UnreadableError(member, owner, address, offset, cause);
    }

    /// <summary>
    ///     Creates the error for a struct on the super chain or a field on the field chain that did not read.
    /// </summary>
    /// <param name="member">The part that did not read.</param>
    /// <param name="type">The address of the struct the chain starts from.</param>
    /// <param name="position">The position on the chain, with the struct itself or the first field at 1.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static StructError Unreadable(Member member, Address type, int position, ResultError cause)
    {
        return new ChainUnreadableError(member, type, position, cause);
    }

    /// <summary>
    ///     Specifies the part of a struct or a field that did not read.
    /// </summary>
    public enum Member
    {
        /// <summary>
        ///     The name or the super pointer of a struct on the super chain.
        /// </summary>
        Chain,

        /// <summary>
        ///     The children pointer of a struct.
        /// </summary>
        Children,

        /// <summary>
        ///     The outer pointer of a field on the field chain.
        /// </summary>
        Field,

        /// <summary>
        ///     The next pointer of a field.
        /// </summary>
        Next,

        /// <summary>
        ///     The super pointer of a struct.
        /// </summary>
        Super,
    }
}

file sealed record ChainPastLimitError(
    Address Type,
    int Limit,
    int Offset) : StructError
{
    public override string Message => SR.FormatStructChainPastLimit(Type, Limit, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FieldClassNullError(
    Address Type,
    int Position,
    int Offset) : StructError
{
    public override string Message => SR.FormatStructFieldClassNull(Position, Type, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FieldClassUnreadableError(
    Address Type,
    int Position,
    ResultError Cause) : StructError
{
    public override string Message => SR.FormatStructFieldClassUnreadable(Position, Type, Cause.Message);
}

file sealed record FirstFieldOuterMismatchError(
    Address Type,
    Address Field,
    Address Outer,
    int Offset) : StructError
{
    public override string Message
        => SR.FormatStructFirstFieldOuterMismatch(Field, Type, Outer, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FieldsPastLimitError(
    Address Type,
    int Limit,
    int Offset) : StructError
{
    public override string Message => SR.FormatStructFieldsPastLimit(Type, Limit, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record UnreadableError(
    StructError.Member Part,
    Address Owner,
    Address Address,
    int Offset,
    ResultError Cause) : StructError
{
    public override string Message
    {
        get
        {
            string offset = Offset.ToString("X", CultureInfo.InvariantCulture);

            return Part switch
            {
                Member.Children => SR.FormatStructChildrenUnreadable(Owner, Address, Cause.Message, offset),
                Member.Next => SR.FormatStructFieldNextUnreadable(Owner, Address, Cause.Message, offset),
                Member.Super => SR.FormatStructSuperUnreadable(Owner, Address, Cause.Message, offset),
                _ => throw new InvalidOperationException(),
            };
        }
    }
}

file sealed record ChainUnreadableError(
    StructError.Member Part,
    Address Type,
    int Position,
    ResultError Cause) : StructError
{
    public override string Message => Part switch
    {
        Member.Chain => SR.FormatStructChainUnreadable(Type, Position, Cause.Message),
        Member.Field => SR.FormatStructFieldUnreadable(Position, Type, Cause.Message),
        _ => throw new InvalidOperationException(),
    };
}
