using AslHelp.Engines.Unreal.Errors;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Memory;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Structs;

/// <summary>
///     Provides reads of the functions of a class.
/// </summary>
/// <remarks>
///     Reads the memory on every call, because the game can free a function and reuse its address.
/// </remarks>
/// <param name="memory">The memory to read from.</param>
/// <param name="objectReader">The reader of the names of the functions.</param>
/// <param name="structReader">The reader of the fields of a class.</param>
/// <param name="layout">The offsets inside a function.</param>
internal sealed class FunctionReader(
    IMemory memory,
    ObjectReader objectReader,
    StructReader structReader,
    FunctionLayout layout)
{
    // Use the name of UFunction, which every function class derives from.
    private const string FunctionClass = "Function";

    // Use the value of FUNC_Native in EFunctionFlags, which is the same in Unreal Engine 3, 4 and 5.
    private const uint NativeFlag = 0x400;

    private readonly FunctionLayout _layout = layout;
    private readonly IMemory _memory = memory;
    private readonly ObjectReader _objectReader = objectReader;
    private readonly StructReader _structReader = structReader;

    /// <summary>
    ///     Enumerates the functions that <paramref name="type"/> declares itself in chain order.
    /// </summary>
    /// <param name="type">The address of the class.</param>
    /// <returns>
    ///     The addresses of the functions, then a failure if a read failed.
    /// </returns>
    public IEnumerable<Result<Address>> FunctionsOf(Address type)
    {
        return _structReader.ChildrenOf(type, FunctionClass);
    }

    /// <summary>
    ///     Reads the function at <paramref name="function"/>.
    /// </summary>
    /// <param name="function">The address of the function.</param>
    /// <returns>
    ///     The function or a failure when its name, its flags or its code pointer doesn't read.
    /// </returns>
    public Result<UnrealFunction> Read(Address function)
    {
        if (!_objectReader.NameOf(function).TryUnwrap(out string? name, out var error))
        {
            return error;
        }

        var flagsAddress = function + _layout.FunctionFlags;

        if (!_memory.Read<uint>(flagsAddress).TryUnwrap(out uint flags, out error))
        {
            return ClassError.FunctionUnreadable(ClassError.Member.Flags, function, flagsAddress, _layout.FunctionFlags, error);
        }

        var funcAddress = function + _layout.Func;

        if (!_memory.ReadPointer(funcAddress).TryUnwrap(out var func, out error))
        {
            return ClassError.FunctionUnreadable(ClassError.Member.Func, function, funcAddress, _layout.Func, error);
        }

        bool isNative = (flags & NativeFlag) != 0;
        Result<Address> entry = func;

        if (!isNative)
        {
            entry = ClassError.FunctionEntryShared(name);
        }
        else if (func == Address.Zero)
        {
            entry = ClassError.FunctionEntryNull(name, _layout.Func);
        }

        return new UnrealFunction(function, name, isNative, entry);
    }
}
