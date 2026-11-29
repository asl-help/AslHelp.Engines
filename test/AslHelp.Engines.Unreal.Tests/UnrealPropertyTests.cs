using AslHelp.Engines.Unreal.Properties;
using AslHelp.Memory;
using NUnit.Framework;

namespace AslHelp.Engines.Unreal.Tests;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealPropertyTests(
    MemoryLayout memoryLayout,
    Address start,
    string shape)
{
    // Starts every address above the signed 4-byte range on x86 and above 4 GB on x64, so a 4-byte or sign-extended pointer read fails.
    private static readonly TestFixtureData[] _fixtures =
    [
        new(MemoryLayout.X86, new Address(0x8000_0000), "uproperty"),
        new(MemoryLayout.X86, new Address(0x8000_0000), "ffield"),
        new(MemoryLayout.X64, new Address(0x7FF6_0000_0000), "uproperty"),
        new(MemoryLayout.X64, new Address(0x7FF6_0000_0000), "ffield"),
    ];

    private FakeGame _fakeGame = null!;
    private UnrealGame _game = null!;

    private Address TopOfAddressRange => new(memoryLayout.PointerSize == sizeof(ulong) ? ulong.MaxValue : uint.MaxValue);

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeGame(memoryLayout, start, shape);
        _game = _fakeGame.Attach();
    }

    // Each value kind reaches VisitValue with the type a read gives and the visit doesn't read memory.
    [TestCase("Hp", "VisitValue<Int32>")]
    [TestCase("Speed", "VisitValue<Single>")]
    [TestCase("Int8Value", "VisitValue<SByte>")]
    [TestCase("UInt64Value", "VisitValue<UInt64>")]
    [TestCase("ByteValue", "VisitValue<Byte>")]
    [TestCase("BoolValue", "VisitValue<Boolean>")]
    [TestCase("StringValue", "VisitValue<String>")]
    [TestCase("NameValue", "VisitValue<String>")]
    [TestCase("Coord", "VisitStruct")]
    [TestCase("Kind", "VisitEnum")]
    [TestCase("TextValue", "VisitUnsupported")]
    public void Accept_DataProperty_VisitsTheMethodOfItsKind(string name, string expected)
    {
        var property = DataProperty(name);
        int reads = _fakeGame.Memory.Reads;

        var (kind, visited) = property.Accept(new KindVisitor());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kind, Is.EqualTo(expected));
            Assert.That(visited, Is.SameAs(property));
            Assert.That(_fakeGame.Memory.Reads, Is.EqualTo(reads));
        }
    }

    // A visitor that only overrides the abstract methods gets a struct and an enum as unsupported.
    [TestCase("Coord")]
    [TestCase("Kind")]
    public void Accept_VisitorWithoutShapeOverrides_GetsUnsupported(string name)
    {
        Assert.That(DataProperty(name).Accept(new ValueOnlyVisitor()), Is.EqualTo("unsupported"));
    }

    // A kind the library doesn't read fails with the class the engine prints.
    [Test]
    public void ReadBoxed_UnsupportedKind_FailsWithItsClassName()
    {
        Assert.That(ReadBoxed(_fakeGame.Data, "TextValue").UnwrapErr().Message, Is.EqualTo("TextValue is TextProperty, which the library doesn't read."));
    }

    // A value whose last byte is past the object fails with the property, the object and the read without throwing.
    [Test]
    public void ReadBoxed_ValuePastReadableMemory_FailsWithTheAddress()
    {
        _fakeGame.Memory.WriteInt32(_fakeGame.PropertyAddress("Int64Value") + FakeGame.PropertyOffsetOffset, 0xFC);
        var address = _fakeGame.Data + 0xFC;

        Assert.That(
            ReadBoxed(_fakeGame.Data, "Int64Value").UnwrapErr().Message,
            Is.EqualTo($"Can't read Int64Value of the object at {_fakeGame.Data}: reading {address} failed. No block contains {address}."));
    }

    // A garbage object pointer at the top of the address range wraps past the end and fails the read of each kind without throwing.
    [Test]
    public void ReadBoxed_ObjectAtTopOfAddressRange_FailsForEachKind()
    {
        var top = TopOfAddressRange;
        string objectText = $"of the object at {top}: ";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadBoxed(top, "Hp").UnwrapErr().Message, Does.StartWith($"Can't read Hp {objectText}"));
            Assert.That(ReadBoxed(top, "BoolValue").UnwrapErr().Message, Does.StartWith($"Can't read BoolValue {objectText}"));
            Assert.That(ReadBoxed(top, "NameValue").UnwrapErr().Message, Does.StartWith($"Can't read NameValue {objectText}"));
            Assert.That(ReadBoxed(top, "StringValue").UnwrapErr().Message, Does.StartWith($"Can't read StringValue {objectText}"));
        }
    }

    private UnrealProperty DataProperty(string name)
    {
        return _game.ClassOf(_fakeGame.Data).Unwrap().FindProperty(name).Unwrap();
    }

    // Read through the access of the kind, the way a path reads the member at its end.
    private Result<object?> ReadBoxed(Address obj, string name)
    {
        return DataProperty(name).Bind().Unwrap().ReadBoxed(_fakeGame.Memory, obj, null);
    }
}

file sealed class ValueOnlyVisitor : PropertyVisitor<string>
{
    public override string VisitUnsupported(UnrealProperty prop)
    {
        return "unsupported";
    }

    public override string VisitValue<T>(UnrealProperty prop)
    {
        return "value";
    }
}
