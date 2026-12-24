using AslHelp.Engines.Measuring.Cli.Unreal3;
using AslHelp.Memory;
using System.Collections.Generic;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

// Adds the functions of the class Object and the 2 events of the fixture class.
internal sealed partial class FakeImage
{
    private const uint CodeRva = 0x5000;
    private const ulong ModuleSize = 0x10000;

    private readonly Dictionary<string, Address> _functions = [];

    /// <summary>
    ///     Gets the range of the fake executable with its code.
    /// </summary>
    public static MemoryRange ModuleRange => new(Base, ModuleSize);

    /// <summary>
    ///     Finds the function called <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The name of the function.</param>
    /// <returns>
    ///     The address of the function.
    /// </returns>
    public Address FunctionCalled(string name)
    {
        return _functions[name];
    }

    /// <summary>
    ///     Ends the fields of the fixture class before its 2 events.
    /// </summary>
    public void RemoveEvents()
    {
        Memory.WritePointer(_staticArrayField + _layout.Next, Address.Zero);
    }

    // Adds Sin and Cos between the properties Class and Linker of the class Object and the events behind the fields of the fixture class.
    // Writes the same code address into both events, because every script function of the engine runs through ProcessInternal.
    private void AddFunctions()
    {
        var objectClass = _classes["Object"];
        var fixtureClass = _classes[UdkFixtureCheck.ClassName];

        _functions["IsA"] = _properties["IsA"];
        _functions["Sin"] = AddObjectOfClass("Sin", "Function", objectClass);
        _functions["Cos"] = AddObjectOfClass("Cos", "Function", objectClass);
        _functions["PostBeginPlay"] = AddObjectOfClass("PostBeginPlay", "Function", fixtureClass);
        _functions["Timer"] = AddObjectOfClass("Timer", "Function", fixtureClass);

        Memory.WritePointer(_properties["Class"] + _layout.Next, _functions["Sin"]);
        Memory.WritePointer(_functions["Sin"] + _layout.Next, _functions["Cos"]);
        Memory.WritePointer(_functions["Cos"] + _layout.Next, _properties["Linker"]);
        Memory.WritePointer(_staticArrayField + _layout.Next, _functions["PostBeginPlay"]);
        Memory.WritePointer(_functions["PostBeginPlay"] + _layout.Next, _functions["Timer"]);

        // Set the flags Public (0x20000) and Defined (0x2) too, because the search has to ignore the flags it doesn't check.
        (string Name, int Flags, uint Rva)[] functions =
        [
            ("IsA", 0x20401, CodeRva),
            ("Sin", 0x22401, CodeRva + 0x40),
            ("Cos", 0x22401, CodeRva + 0x80),
            ("PostBeginPlay", 0x20802, CodeRva + 0xC0),
            ("Timer", 0x20802, CodeRva + 0xC0),
        ];

        foreach ((string name, int flags, uint rva) in functions)
        {
            Memory.WriteInt32(_functions[name] + _layout.FunctionFlags, flags);
            Memory.WritePointer(_functions[name] + _layout.Func, Base + rva);
        }
    }
}
