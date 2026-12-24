using AslHelp.Memory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Finds the offsets of the flags and the code of a function, through functions of the class Object and of the fixture class.
/// </summary>
/// <remarks>
///     Runs after <see cref="UdkFixtureCheck"/>, because the search reads the functions of the fixture class through Children and Next.
/// </remarks>
internal sealed class UdkFunctionMembers
{
    /// <summary>
    ///     Represents the report key of the pointer to the code of a function.
    /// </summary>
    public const string Func = "UFunction.Func";

    /// <summary>
    ///     Represents the report key of the flags of a function.
    /// </summary>
    public const string FunctionFlags = "UFunction.FunctionFlags";

    private const uint EventFlag = 0x800;
    private const uint FinalFlag = 0x1;
    private const string FunctionClass = "Function";
    private const uint NativeFlag = 0x400;
    private const uint StaticFlag = 0x2000;

    // List the events of the fixture class. The engine runs both through ProcessInternal.
    private static readonly string[] _events = ["PostBeginPlay", "Timer"];

    // List the native functions of the class Object with their flags among Event, Final, Native and Static.
    private static readonly (string Name, uint Flags)[] _natives =
    [
        ("Cos", FinalFlag | NativeFlag | StaticFlag),
        ("IsA", FinalFlag | NativeFlag),
        ("Sin", FinalFlag | NativeFlag | StaticFlag),
    ];

    private readonly Dictionary<string, Address> _functions = [with(StringComparer.Ordinal)];
    private readonly UdkMeasuredObjects _measured;
    private readonly IMemory _memory;
    private readonly MemoryRange _moduleRange;
    private readonly Dictionary<string, int> _offsets;

    private UdkFunctionMembers(
        IMemory memory,
        MemoryRange moduleRange,
        UdkMeasuredObjects measured,
        UdkFixture fixture,
        Dictionary<string, int> offsets)
    {
        _memory = memory;
        _moduleRange = moduleRange;
        _measured = measured;
        _offsets = offsets;
        AddFunctions(fixture.NamedFieldsOf(measured.FindClass("Object")), _natives.Select(static native => native.Name));
        AddFunctions(fixture.NamedFieldsOf(fixture.Class), _events);
    }

    /// <summary>
    ///     Finds the offset of both members and adds it to <paramref name="offsets"/> or adds the reason to <paramref name="unmeasured"/>.
    /// </summary>
    /// <param name="memory">The memory of the process.</param>
    /// <param name="moduleRange">The range of the executable in the process.</param>
    /// <param name="measured">The objects found and the reader with the offsets found.</param>
    /// <param name="fixture">The fixture class and its spawned object.</param>
    /// <param name="offsets">The offset of each member, by member.</param>
    /// <param name="unmeasured">The reason for each member that was not found, by member.</param>
    public static void Measure(
        IMemory memory,
        MemoryRange moduleRange,
        UdkMeasuredObjects measured,
        UdkFixture fixture,
        Dictionary<string, int> offsets,
        Dictionary<string, string> unmeasured)
    {
        if (!offsets.ContainsKey(UdkMembers.PropertySize))
        {
            string needs = UdkSR.FormatUnmeasuredNeeds(UdkMembers.PropertySize);
            unmeasured[FunctionFlags] = needs;
            unmeasured[Func] = needs;

            return;
        }

        UdkFunctionMembers members = new(memory, moduleRange, measured, fixture, offsets);

        UdkMembers.RecordOnlyFit(
            FunctionFlags,
            members.OffsetsBy(sizeof(uint)).Where(members.FitsAsFlags),
            UdkSR.UnmeasuredFunctionFlags,
            UdkSR.FormatUnmeasuredFunctionFlagsAmbiguous,
            offsets,
            unmeasured);
        UdkMembers.RecordOnlyFit(
            Func,
            members.OffsetsBy(memory.Layout.PointerSize).Where(members.FitsAsCode),
            UdkSR.UnmeasuredFunc,
            UdkSR.FormatUnmeasuredFuncAmbiguous,
            offsets,
            unmeasured);
    }

    private void AddFunctions(IEnumerable<(string Name, Address Field)> fields, IEnumerable<string> names)
    {
        HashSet<string> wanted = [with(StringComparer.Ordinal), .. names];

        foreach ((string name, var field) in fields)
        {
            if (wanted.Contains(name) && _measured.ClassNameIs(field, FunctionClass))
            {
                _functions[name] = field;
            }
        }
    }

    // Check that the int has the known flags in every native, and in every event the flag Event without the flag Native.
    private bool FitsAsFlags(int at)
    {
        return _natives.All(native => HasFlags(native.Name, at, EventFlag | FinalFlag | NativeFlag | StaticFlag, native.Flags))
            && _events.All(name => HasFlags(name, at, EventFlag | NativeFlag, EventFlag));
    }

    private bool HasFlags(string function, int at, uint mask, uint flags)
    {
        return _functions.TryGetValue(function, out var address)
            && _memory.Read<uint>(address + at).TryUnwrap(out uint value)
            && (value & mask) == flags;
    }

    // Check that the pointers lead into the executable, to 1 address for both events and to a different address for each native.
    private bool FitsAsCode(int at)
    {
        var events = _events.Select(name => ReadCode(name, at)).Distinct().ToList();
        List<Address> all = [.. events, .. _natives.Select(native => ReadCode(native.Name, at))];

        return events.Count == 1 && all.All(_moduleRange.Contains) && all.Distinct().Count() == all.Count;
    }

    private Address ReadCode(string function, int at)
    {
        return _functions.TryGetValue(function, out var address) ? _memory.ReadPointer(address + at).UnwrapOr(Address.Zero) : Address.Zero;
    }

    // List the offsets from the size of the class Struct up to the size of the class Function, because both members belong to UFunction.
    private IEnumerable<int> OffsetsBy(int step)
    {
        int start = SizeOf("Struct");
        int end = SizeOf(FunctionClass);

        if (start == -1)
        {
            yield break;
        }

        for (int at = start; at + step <= end; at += step)
        {
            yield return at;
        }
    }

    private int SizeOf(string klass)
    {
        return _memory.Read<int>(_measured.FindClass(klass) + _offsets[UdkMembers.PropertySize]).UnwrapOr(-1);
    }
}
