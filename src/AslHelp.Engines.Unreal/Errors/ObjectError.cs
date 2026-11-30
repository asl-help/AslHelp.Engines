using AslHelp.Memory;
using System;
using System.Globalization;

namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a member that did not read from an object.
/// </summary>
/// <remarks>
///     Each failure is a <see langword="file"/> record that stores its values and formats <see cref="ResultError.Message"/> on get,
///     because a search that tries every offset fails millions of reads and reads none of the messages.
/// </remarks>
internal abstract record ObjectError : ResultError
{
    // Share 1 instance, because the error has no values and a search can fail on many objects of 0.
    private static readonly ObjectError _nullObject = new NullObjectError();

    /// <summary>
    ///     Creates the error for a name id that did not read from the name table.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <param name="id">The name id read from the object.</param>
    /// <param name="offset">The offset of the name id in the object.</param>
    /// <param name="cause">The error of the name table.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ObjectError NameNotFound(Address obj, int id, int offset, ResultError cause)
    {
        return new NameNotFoundError(obj, id, offset, cause);
    }

    /// <summary>
    ///     Creates the error for a name number below 0.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <param name="number">The number read from the object.</param>
    /// <param name="offset">The offset of the name id in the object.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ObjectError NegativeNumber(Address obj, int number, int offset)
    {
        return new NegativeNumberError(obj, number, offset);
    }

    /// <summary>
    ///     Creates the error for an object pointer of 0.
    /// </summary>
    /// <returns>
    ///     The shared error.
    /// </returns>
    public static ObjectError NullObject()
    {
        return _nullObject;
    }

    /// <summary>
    ///     Creates the error for a member of an object that did not read.
    /// </summary>
    /// <param name="member">The member that did not read.</param>
    /// <param name="obj">The address of the object.</param>
    /// <param name="address">The address of the failed read.</param>
    /// <param name="offset">The offset of the member in the object.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ObjectError Unreadable(Member member, Address obj, Address address, int offset, ResultError cause)
    {
        return new UnreadableError(member, obj, address, offset, cause);
    }

    /// <summary>
    ///     Specifies the member of an object that did not read.
    /// </summary>
    public enum Member
    {
        /// <summary>
        ///     The class pointer.
        /// </summary>
        Class,

        /// <summary>
        ///     The name id or the name number.
        /// </summary>
        Name,

        /// <summary>
        ///     The outer pointer.
        /// </summary>
        Outer,
    }
}

file sealed record NameNotFoundError(
    Address Object,
    int Id,
    int Offset,
    ResultError Cause) : ObjectError
{
    public override string Message
        => SR.FormatObjectNameNotFound(Object, Id, Cause.Message, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record NegativeNumberError(
    Address Object,
    int Number,
    int Offset) : ObjectError
{
    public override string Message
        => SR.FormatObjectNameNumberNegative(Object, Number, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record NullObjectError : ObjectError
{
    public override string Message => SR.ObjectNull;
}

file sealed record UnreadableError(
    ObjectError.Member Part,
    Address Owner,
    Address Address,
    int Offset,
    ResultError Cause) : ObjectError
{
    public override string Message
    {
        get
        {
            string offset = Offset.ToString("X", CultureInfo.InvariantCulture);

            return Part switch
            {
                Member.Class => SR.FormatObjectClassUnreadable(Owner, Address, Cause.Message, offset),
                Member.Name => SR.FormatObjectNameUnreadable(Owner, Address, Cause.Message, offset),
                Member.Outer => SR.FormatObjectOuterUnreadable(Owner, Address, Cause.Message, offset),
                _ => throw new InvalidOperationException(),
            };
        }
    }
}
