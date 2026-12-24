using AslHelp.Memory;

namespace AslHelp.Engines.Unreal;

/// <summary>
///     Represents a function of a class and the code that runs when Blueprint or UnrealScript calls it.
/// </summary>
public sealed class UnrealFunction
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="UnrealFunction"/> class.
    /// </summary>
    /// <param name="address">The address of the function object.</param>
    /// <param name="name">The name of the function.</param>
    /// <param name="isNative">Whether the function is native.</param>
    /// <param name="entry">The address of the code of the function or the failure that <see cref="Entry"/> returns.</param>
    internal UnrealFunction(Address address, string name, bool isNative, Result<Address> entry)
    {
        Address = address;
        Name = name;
        IsNative = isNative;
        Entry = entry;
    }

    /// <summary>
    ///     Gets the address of the function object, not of its code.
    /// </summary>
    public Address Address { get; }

    /// <summary>
    ///     Gets the address of the code that runs when Blueprint or UnrealScript calls a native function,
    ///     or a failure for a script function and for a native function whose code pointer is 0.
    /// </summary>
    /// <remarks>
    ///     Script functions don't have an entry of their own, because the engine runs all of them through <c>UObject::ProcessInternal</c>.
    ///     A C++ call of a native function doesn't run the entry.
    /// </remarks>
    public Result<Address> Entry { get; }

    /// <summary>
    ///     Gets a value indicating whether the function is native, so its code is C++ and not Blueprint or UnrealScript.
    /// </summary>
    public bool IsNative { get; }

    /// <summary>
    ///     Gets the name of the function, like <c>K2_GetActorLocation</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Returns the name of the function.
    /// </summary>
    /// <returns>
    ///     The name.
    /// </returns>
    public override string ToString()
    {
        return Name;
    }
}
