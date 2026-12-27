using AslHelp.Memory;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Tests;

internal sealed partial class FakeGame
{
    /// <summary>
    ///     The offset of the code pointer in a function.
    /// </summary>
    public const int FuncOffset = 0xB0;

    /// <summary>
    ///     The offset of the flags in a function.
    /// </summary>
    public const int FunctionFlagsOffset = 0x88;

    private const uint BlueprintEventFlags = 0x0800_0800;
    private const uint NativeFlags = 0x0002_0400;

    private readonly Dictionary<string, Address> _functions = [];

    /// <summary>
    ///     Gets the address of the code of <c>GameModeBase.Tick</c>.
    /// </summary>
    public Address BaseTickEntry => Module.Range.Start + 0x500;

    /// <summary>
    ///     Gets the address of the code of <c>OnDataChanged</c>.
    /// </summary>
    public Address DataChangedEntry => Module.Range.Start + 0x600;

    /// <summary>
    ///     Gets the address of the code of <c>Reset</c>.
    /// </summary>
    public Address ResetEntry => Module.Range.Start + 0x700;

    /// <summary>
    ///     Gets the address of the code of <c>FixtureGameMode.Tick</c>.
    /// </summary>
    public Address TickEntry => Module.Range.Start + 0x800;

    // Gets the address of the code that every script function points at.
    private Address ProcessInternal => Module.Range.Start + 0x900;

    /// <summary>
    ///     Gets the address of the function <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The name of the class and the function, like <c>FixtureGameMode.Tick</c>.</param>
    /// <returns>
    ///     The address.
    /// </returns>
    public Address FunctionAddress(string name)
    {
        return _functions[name];
    }

    // Adds the class Function with 1 class that derives from it, then the functions of the game modes and the data object.
    private void AddFunctions(Address functionClass, Address delegateFunctionClass, Address functions)
    {
        AddClass(functionClass, "Function", Address.Zero, _coreUObjectPackage);
        AddClass(delegateFunctionClass, "DelegateFunction", functionClass, _coreUObjectPackage);

        LinkFunctions(
            GameModeBaseClass,
            AddFunction(GameModeBaseClass, "GameModeBase", "Reset", functions, functionClass, NativeFlags, ResetEntry),
            AddFunction(GameModeBaseClass, "GameModeBase", "Tick", functions + 0x1000, functionClass, NativeFlags, BaseTickEntry));
        LinkFunctions(
            FixtureGameModeClass,
            AddFunction(FixtureGameModeClass, "FixtureGameMode", "Tick", functions + 0x2000, functionClass, NativeFlags, TickEntry),
            AddFunction(
                FixtureGameModeClass,
                "FixtureGameMode",
                "ReceiveBeginPlay",
                functions + 0x3000,
                functionClass,
                BlueprintEventFlags,
                ProcessInternal));
        LinkFunctions(
            FixtureDataClass,
            AddFunction(FixtureDataClass, "FixtureData", "OnDataChanged", functions + 0x4000, delegateFunctionClass, NativeFlags, DataChangedEntry));
    }

    // Adds a function as an object of its class and stores its address under the names of its owner and itself.
    private Address AddFunction(Address owner, string ownerName, string name, Address function, Address klass, uint flags, Address func)
    {
        Memory.AddObject(function, ObjectLayout, Id(name), outer: owner, klass: klass);
        Memory.Write(function + FunctionFlagsOffset, flags);
        Memory.WritePointer(function + FuncOffset, func);
        _functions[$"{ownerName}.{name}"] = function;

        return function;
    }

    // Puts the functions in front of the fields that the children chain of the class already has.
    private void LinkFunctions(Address owner, params Address[] functions)
    {
        var next = Memory.ReadPointer(owner + ObjectChildrenOffset).Unwrap();

        for (int i = functions.Length - 1; i >= 0; i--)
        {
            Memory.WritePointer(functions[i] + _childLayout.Next, next);
            next = functions[i];
        }

        Memory.WritePointer(owner + ObjectChildrenOffset, next);
    }
}
