using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using System;
using System.Globalization;

namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a failed class, property or function lookup of <see cref="UnrealGame"/>.
/// </summary>
internal abstract record ClassError : ResultError
{
    /// <summary>
    ///     Creates the error for the entry of a native function whose code pointer is 0.
    /// </summary>
    /// <param name="name">The name of the function.</param>
    /// <param name="offset">The offset of the code pointer in a function.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError FunctionEntryNull(string name, int offset)
    {
        return new FunctionEntryNullError(name, offset);
    }

    /// <summary>
    ///     Creates the error for the entry of a script function, which runs through the code that all script functions share.
    /// </summary>
    /// <param name="name">The name of the function.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError FunctionEntryShared(string name)
    {
        return new FunctionEntrySharedError(name);
    }

    /// <summary>
    ///     Creates the error for a name that no class on the super chain of a class declares as a function.
    /// </summary>
    /// <param name="className">The name of the class.</param>
    /// <param name="name">The name of the function.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError FunctionNotFound(string className, string name)
    {
        return new FunctionNotFoundError(className, name);
    }

    /// <summary>
    ///     Creates the error for a member of a function that did not read.
    /// </summary>
    /// <param name="member">The member that did not read.</param>
    /// <param name="function">The address of the function.</param>
    /// <param name="address">The address of the member.</param>
    /// <param name="offset">The offset of the member in the function.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError FunctionUnreadable(Member member, Address function, Address address, int offset, ResultError cause)
    {
        return new FunctionUnreadableError(member, function, address, offset, cause);
    }

    /// <summary>
    ///     Creates the error for a chain of class pointers that doesn't end at <c>Class</c>, whose class is itself.
    /// </summary>
    /// <param name="obj">The address of the object the chain starts from.</param>
    /// <param name="offset">The offset of the class pointer in an object.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError MetaclassNotFound(Address obj, int offset)
    {
        return new MetaclassNotFoundError(obj, offset);
    }

    /// <summary>
    ///     Creates the error for a name that no loaded class has.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError NotFound(string name)
    {
        return new NotFoundError(name);
    }

    /// <summary>
    ///     Creates the error for an object whose class pointer is 0.
    /// </summary>
    /// <param name="obj">The address of the object.</param>
    /// <param name="offset">The offset of the class pointer in an object.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError Null(Address obj, int offset)
    {
        return new NullError(obj, offset);
    }

    /// <summary>
    ///     Creates the error for a name that no class on the super chain of a class declares as a property.
    /// </summary>
    /// <param name="className">The name of the class.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError PropertyNotFound(string className, string name)
    {
        return new PropertyNotFoundError(className, name);
    }

    /// <summary>
    ///     Creates the error for a search of the object array that failed on a read.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ClassError SearchFailed(string name, ResultError cause)
    {
        return new SearchFailedError(name, cause);
    }

    /// <summary>
    ///     Specifies the member of a function that did not read.
    /// </summary>
    public enum Member
    {
        /// <summary>
        ///     The flags.
        /// </summary>
        Flags,

        /// <summary>
        ///     The pointer to the code.
        /// </summary>
        Func,
    }
}

file sealed record FunctionEntryNullError(
    string Name,
    int Offset) : ClassError
{
    public override string Message => SR.FormatClassFunctionEntryNull(Name, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record FunctionEntrySharedError(
    string Name) : ClassError
{
    public override string Message => SR.FormatClassFunctionEntryShared(Name);
}

file sealed record FunctionNotFoundError(
    string ClassName,
    string Name) : ClassError
{
    public override string Message => SR.FormatClassFunctionNotFound(ClassName, Name);
}

file sealed record FunctionUnreadableError(
    ClassError.Member Part,
    Address Function,
    Address Address,
    int Offset,
    ResultError Cause) : ClassError
{
    public override string Message
    {
        get
        {
            string offset = Offset.ToString("X", CultureInfo.InvariantCulture);

            return Part switch
            {
                Member.Flags => SR.FormatClassFunctionFlagsUnreadable(Function, Address, Cause.Message, offset),
                Member.Func => SR.FormatClassFunctionFuncUnreadable(Function, Address, Cause.Message, offset),
                _ => throw new InvalidOperationException(),
            };
        }
    }
}

file sealed record MetaclassNotFoundError(
    Address Object,
    int Offset) : ClassError
{
    public override string Message => SR.FormatClassMetaclassNotFound(Object, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record NotFoundError(
    string Name) : ClassError
{
    public override string Message => SR.FormatClassNotFound(Name);
}

file sealed record NullError(
    Address Object,
    int Offset) : ClassError
{
    public override string Message => SR.FormatClassNull(Object, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record PropertyNotFoundError(
    string ClassName,
    string Name) : ClassError
{
    public override string Message => SR.FormatClassPropertyNotFound(ClassName, Name);
}

file sealed record SearchFailedError(
    string Name,
    ResultError Cause) : ClassError
{
    public override string Message => SR.FormatClassSearchFailed(Name, Cause.Message);
}
