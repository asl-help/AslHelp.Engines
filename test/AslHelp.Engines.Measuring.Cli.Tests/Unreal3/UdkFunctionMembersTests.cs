using AslHelp.Engines.Measuring.Cli.Unreal3;
using AslHelp.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UdkFunctionMembersTests(
    FakeLayout layout)
{
    // Use an offset between the sizes of Struct and Function in both layouts that is neither FunctionFlags nor Func.
    private const int FreeOffset = 0xA8;

    private static readonly TestFixtureData[] _fixtures =
    [
        new TestFixtureData(FakeLayout.Expected).SetArgDisplayNames("Expected"),
        new TestFixtureData(FakeLayout.Shifted).SetArgDisplayNames("Shifted"),
    ];

    private static readonly string[] _functions = ["IsA", "Sin", "Cos", "PostBeginPlay", "Timer"];

    // Use an address outside every block of the image.
    private static readonly Address _property = new(0x0600_0000);

    private static readonly IReadOnlyDictionary<string, UdkTarget> _targets = UdkTargets.ReadFile(TestTargets.Unreal3).Unwrap();

    private FakeImage _image = null!;

    private static IReadOnlyList<string> FirstNames => _targets.Values.OfType<UdkNameArrayTarget>().Single().FirstNames;

    [SetUp]
    public void SetUp()
    {
        _image = new FakeImage(layout, FirstNames);
    }

    // Both members of a function come back at the offsets of the build.
    [Test]
    public void Measure_KnownFunctions_FindsFlagsAndCode()
    {
        AssertFound(Measure());
    }

    // Copies of the flags and the code before and after the members of UFunction don't make either member ambiguous.
    [Test]
    public void Measure_CopiesOutsideTheMembersOfFunction_FindsFlagsAndCode()
    {
        CopyMember(layout.FunctionFlags, layout.StructSize - (2 * sizeof(uint)));
        CopyMember(layout.Func, layout.StructSize - sizeof(uint));
        CopyMember(layout.FunctionFlags, layout.FunctionSize);
        CopyMember(layout.Func, layout.FunctionSize + sizeof(uint));

        AssertFound(Measure());
    }

    // Both members stay unmeasured without the 2 events, because the search compares the natives with them.
    [Test]
    public void Measure_FixtureClassWithoutEvents_ReportsBothMembers()
    {
        _image.RemoveEvents();

        AssertBothUnmeasured(Measure());
    }

    // A function with a wrong flag rejects the offset of the flags without affecting the search for the code.
    [TestCase("IsA", 0x0001)]
    [TestCase("IsA", 0x2401)]
    [TestCase("Sin", 0x0401)]
    [TestCase("Cos", 0x2400)]
    [TestCase("Cos", 0x2C01)]
    [TestCase("Timer", 0x0002)]
    [TestCase("PostBeginPlay", 0x0C00)]
    public void Measure_FunctionWithWrongFlags_ReportsOnlyTheFlags(string function, int flags)
    {
        _image.Memory.WriteInt32(_image.FunctionCalled(function) + layout.FunctionFlags, flags);

        var measurement = Measure();

        AssertUnmeasured(measurement, UdkFunctionMembers.FunctionFlags, UdkSR.UnmeasuredFunctionFlags);
        Assert.That(measurement.Offsets, Does.ContainKey(UdkFunctionMembers.Func).WithValue(layout.Func));
    }

    // The 1st address past the executable isn't code of the executable.
    [Test]
    public void Measure_CodePastTheExecutable_ReportsOnlyTheCode()
    {
        WriteCode("Sin", FakeImage.ModuleRange.End);

        AssertOnlyCodeUnmeasured(Measure());
    }

    // 2 natives with the same address don't pass as code, because each known native has a thunk of its own.
    [Test]
    public void Measure_NativesWithOneAddress_ReportsOnlyTheCode()
    {
        WriteCode("Cos", CodeOf("Sin"));

        AssertOnlyCodeUnmeasured(Measure());
    }

    // A native at the address of the script functions doesn't pass as code, because only script functions run through ProcessInternal.
    [Test]
    public void Measure_NativeWithTheAddressOfScriptFunctions_ReportsOnlyTheCode()
    {
        WriteCode("IsA", CodeOf("Timer"));

        AssertOnlyCodeUnmeasured(Measure());
    }

    // 2 script functions with different addresses don't pass as code, because both run through ProcessInternal.
    [Test]
    public void Measure_ScriptFunctionsWithTwoAddresses_ReportsOnlyTheCode()
    {
        WriteCode("Timer", CodeOf("Timer") + 0x40);

        AssertOnlyCodeUnmeasured(Measure());
    }

    // Both members stay unmeasured when 1 of the known functions is missing, because the search checks every one of them.
    [TestCase("IsA")]
    [TestCase("Sin")]
    [TestCase("Cos")]
    [TestCase("PostBeginPlay")]
    [TestCase("Timer")]
    public void Measure_KnownNameOfAnotherClass_ReportsBothMembers(string function)
    {
        _image.Memory.WritePointer(_image.FunctionCalled(function) + layout.Class, _image.ClassCalled("World"));

        AssertBothUnmeasured(Measure());
    }

    // A property called Timer behind the event doesn't replace it, because a property and a function can have the same name.
    [Test]
    public void Measure_PropertyWithTheNameOfAnEvent_FindsFlagsAndCode()
    {
        var timer = _image.FunctionCalled("Timer");
        _image.Memory.Add(_property, new byte[0x100]);
        _image.Memory.WriteInt32(_property + layout.Name, _image.Memory.Read<int>(timer + layout.Name).Unwrap());
        _image.Memory.WritePointer(_property + layout.Outer, _image.ClassCalled(UdkFixtureCheck.ClassName));
        _image.Memory.WritePointer(_property + layout.Class, _image.ClassCalled("IntProperty"));
        _image.Memory.WritePointer(timer + layout.Next, _property);

        AssertFound(Measure());
    }

    // The functions in front of a damaged link still count.
    [Test]
    public void Measure_UnreadableLinkBehindTheEvents_FindsFlagsAndCode()
    {
        _image.Memory.WritePointer(_image.FunctionCalled("Timer") + layout.Next, _property);

        AssertFound(Measure());
    }

    // The search ends on a chain of fields that loops.
    [Test]
    public void Measure_FieldsThatLoop_FindsFlagsAndCode()
    {
        _image.Memory.WritePointer(_image.FunctionCalled("Timer") + layout.Next, _image.FunctionCalled("PostBeginPlay"));

        AssertFound(Measure());
    }

    // Flags outside the checked ones don't reject the offset, up to the highest bit.
    [Test]
    public void Measure_FunctionsWithEveryOtherFlag_FindsFlagsAndCode()
    {
        foreach ((string function, uint flags) in ((string, uint)[])
        [
            ("IsA", 0xFFFF_D7FF),
            ("Sin", 0xFFFF_F7FF),
            ("Cos", 0xFFFF_F7FF),
            ("PostBeginPlay", 0xFFFF_FBFF),
            ("Timer", 0xFFFF_FBFF),
        ])
        {
            _image.Memory.WriteInt32(_image.FunctionCalled(function) + layout.FunctionFlags, unchecked((int)flags));
        }

        AssertFound(Measure());
    }

    // The 1st and the last address of the executable both count as code.
    [Test]
    public void Measure_CodeAtBothEndsOfTheExecutable_FindsFlagsAndCode()
    {
        WriteCode("IsA", FakeImage.ModuleRange.Start);
        WriteCode("Sin", FakeImage.ModuleRange.End - 1);

        AssertFound(Measure());
    }

    // Script functions that share an address in front of the executable don't pass as code.
    [Test]
    public void Measure_ScriptFunctionsInFrontOfTheExecutable_ReportsOnlyTheCode()
    {
        WriteCode("PostBeginPlay", FakeImage.ModuleRange.Start - 1);
        WriteCode("Timer", FakeImage.ModuleRange.Start - 1);

        AssertOnlyCodeUnmeasured(Measure());
    }

    // Both members stay unmeasured without the class Function, because its size ends the search.
    [Test]
    public void Measure_NoClassCalledFunction_ReportsBothMembers()
    {
        _image.Memory.WritePointer(_image.ClassCalled("Function") + layout.Class, _image.ClassCalled("World"));

        AssertBothUnmeasured(Measure());
    }

    // Both members stay unmeasured without the class Struct, because its size starts the search.
    // Run the search alone, because UdkMembers already fails without the class.
    [Test]
    public void Measure_NoClassCalledStruct_ReportsBothMembers()
    {
        var names = UdkArrays.FindNames(_image.Memory, FakeImage.Base, _image.Sections, FirstNames).Unwrap();
        var objects = UdkArrays.FindObjects(_image.Memory, FakeImage.Base, _image.Sections, names.Rvas).Unwrap();
        Dictionary<string, int> offsets = [];
        Dictionary<string, string> unmeasured = [];
        var measured = UdkMembers.Measure(_image.Memory, names, objects, offsets, unmeasured).Unwrap();
        var fixture = UdkFixtureCheck.Run(_image.Memory, measured, offsets, NullLogger.Instance).Unwrap();

        _image.Memory.WritePointer(_image.ClassCalled("Struct") + layout.Class, _image.ClassCalled("World"));

        // Copy both members to offsets that a search from -1 in steps of 4 reads.
        CopyMember(layout.FunctionFlags, 0xA7);
        CopyMember(layout.Func, 0x9B);

        UdkFunctionMembers.Measure(_image.Memory, FakeImage.ModuleRange, measured, fixture, offsets, unmeasured);

        AssertBothUnmeasured(new PlayerMeasurement(new Dictionary<string, IReadOnlyList<uint>>(), offsets, unmeasured, "file.bin"));
    }

    // The search doesn't try any offset when Function is as large as Struct or smaller.
    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(-0x100)]
    public void Measure_FunctionNotLargerThanStruct_ReportsBothMembers(int difference)
    {
        _image.Memory.WriteInt32(_image.ClassCalled("Function") + layout.Size, layout.StructSize + difference);

        AssertBothUnmeasured(Measure());
    }

    // The last member of Function doesn't fit into a size that is 1 byte short. The last member is Func in 1 layout and FunctionFlags in the other.
    [Test]
    public void Measure_FunctionOneByteShorter_ReportsOnlyTheLastMember()
    {
        int lastMember = Math.Max(layout.Func, layout.FunctionFlags);
        _image.Memory.WriteInt32(_image.ClassCalled("Function") + layout.Size, lastMember + sizeof(uint) - 1);

        var measurement = Measure();

        if (lastMember == layout.Func)
        {
            AssertOnlyCodeUnmeasured(measurement);
        }
        else
        {
            AssertUnmeasured(measurement, UdkFunctionMembers.FunctionFlags, UdkSR.UnmeasuredFunctionFlags);
            Assert.That(measurement.Offsets, Does.ContainKey(UdkFunctionMembers.Func).WithValue(layout.Func));
        }
    }

    // 2 offsets that fit the flags leave them unmeasured, with both offsets in the reason.
    [Test]
    public void Measure_TwoOffsetsFitTheFlags_ReportsBothOffsets()
    {
        CopyMember(layout.FunctionFlags, FreeOffset);

        AssertUnmeasured(
            Measure(),
            UdkFunctionMembers.FunctionFlags,
            UdkSR.FormatUnmeasuredFunctionFlagsAmbiguous(LowerOf(layout.FunctionFlags), HigherOf(layout.FunctionFlags)));
    }

    // 2 offsets that fit the code leave it unmeasured, with both offsets in the reason.
    [Test]
    public void Measure_TwoOffsetsFitTheCode_ReportsBothOffsets()
    {
        CopyMember(layout.Func, FreeOffset);

        AssertUnmeasured(
            Measure(),
            UdkFunctionMembers.Func,
            UdkSR.FormatUnmeasuredFuncAmbiguous(LowerOf(layout.Func), HigherOf(layout.Func)));
    }

    // The sizes of Struct and Function limit the search, so both members need the offset of the size.
    [Test]
    public void Measure_PropertySizeUnmeasured_ReportsBothMembersAsNeedingIt()
    {
        _image = new FakeImage(layout with { ObjectSize = layout.Outer }, FirstNames);

        var measurement = Measure();
        string needs = UdkSR.FormatUnmeasuredNeeds(UdkMembers.PropertySize);

        AssertUnmeasured(measurement, UdkFunctionMembers.FunctionFlags, needs);
        AssertUnmeasured(measurement, UdkFunctionMembers.Func, needs);
    }

    private static void AssertBothUnmeasured(PlayerMeasurement measurement)
    {
        AssertUnmeasured(measurement, UdkFunctionMembers.FunctionFlags, UdkSR.UnmeasuredFunctionFlags);
        AssertUnmeasured(measurement, UdkFunctionMembers.Func, UdkSR.UnmeasuredFunc);
    }

    private static void AssertUnmeasured(PlayerMeasurement measurement, string member, string reason)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(measurement.Offsets, Does.Not.ContainKey(member));
            Assert.That(measurement.Unmeasured, Does.ContainKey(member).WithValue(reason));
        }
    }

    private static string HigherOf(int offset)
    {
        return $"0x{Math.Max(offset, FreeOffset):X}";
    }

    private static string LowerOf(int offset)
    {
        return $"0x{Math.Min(offset, FreeOffset):X}";
    }

    private void AssertFound(PlayerMeasurement measurement)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(measurement.Offsets, Does.ContainKey(UdkFunctionMembers.FunctionFlags).WithValue(layout.FunctionFlags));
            Assert.That(measurement.Offsets, Does.ContainKey(UdkFunctionMembers.Func).WithValue(layout.Func));
        }
    }

    private void AssertOnlyCodeUnmeasured(PlayerMeasurement measurement)
    {
        AssertUnmeasured(measurement, UdkFunctionMembers.Func, UdkSR.UnmeasuredFunc);
        Assert.That(measurement.Offsets, Does.ContainKey(UdkFunctionMembers.FunctionFlags).WithValue(layout.FunctionFlags));
    }

    private Address CodeOf(string function)
    {
        return _image.Memory.ReadPointer(_image.FunctionCalled(function) + layout.Func).Unwrap();
    }

    private void CopyMember(int from, int to)
    {
        foreach (string name in _functions)
        {
            var function = _image.FunctionCalled(name);
            _image.Memory.WriteInt32(function + to, _image.Memory.Read<int>(function + from).Unwrap());
        }
    }

    private PlayerMeasurement Measure()
    {
        return UdkMeasurement.Measure(
            _image.Memory,
            FakeImage.ModuleRange,
            _image.Sections,
            _targets,
            "file.bin",
            NullLogger.Instance,
            CancellationToken.None).Unwrap();
    }

    private void WriteCode(string function, Address code)
    {
        _image.Memory.WritePointer(_image.FunctionCalled(function) + layout.Func, code);
    }
}
