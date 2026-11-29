using AslHelp.Engines.Errors;
using AslHelp.Memory;
using NUnit.Framework;

namespace AslHelp.Engines.Unreal.Tests.Paths;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealPathReadEdgeTests(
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

    private IMemberPath Data => _game.GWorld.Path.Member("GameMode").Member("Data");

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeGame(memoryLayout, start, shape);
        _game = _fakeGame.Attach();
    }

    // A step doesn't read the game, so a typo after a null object fails its read as a null object and as a shape mismatch once Data is back.
    [Test]
    public void Read_TypoAfterANullObject_FailsAsAShapeMismatchOnceTheObjectIsBack()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + FakeGame.DataOffset, Address.Zero);
        var typo = Data.Member("Hpp");
        var nullObject = typo.Read().UnwrapErr();

        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + FakeGame.DataOffset, _fakeGame.Data);
        var missing = typo.Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nullObject, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
            Assert.That(missing.Message, Is.EqualTo("Can't read GWorld.GameMode.Data.Hpp. Class FixtureData doesn't have a property Hpp."));
            Assert.That(missing, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }

    // A member in another case keeps the text the script wrote and reads once Data is back.
    [Test]
    public void Read_NullObjectNameInOtherCase_ReadsOnceDataIsBack()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + FakeGame.DataOffset, Address.Zero);
        var hp = Data.Member("hP");

        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + FakeGame.DataOffset, _fakeGame.Data);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hp.ToString(), Is.EqualTo("GWorld.GameMode.Data.hP"));
            Assert.That(hp.Read<int>().Unwrap(), Is.EqualTo(FakeGame.Hp));
        }
    }

    // An empty name isn't a member of any class, so a read fails as a shape mismatch.
    [Test]
    public void Read_EmptyName_FailsAsAShapeMismatch()
    {
        Assert.That(Data.Member("").Read().UnwrapErr(), Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
    }
    // A read of Count boxes the number of used slots of ObjectSet, not the 3 slots with the free one.
    [Test]
    public void Read_CountOfAnObjectSet_ReturnsTheUsedSlots()
    {
        Assert.That(Data.Member("ObjectSet").Count.Read().Unwrap(), Is.EqualTo(2));
    }

    // The 2nd used slot of ObjectSet points at OtherData, so a read after the free slot reads its Hp of 500.
    [Test]
    public void Read_MemberOfTheSecondUsedSlotOfAnObjectSet_SkipsTheFreeSlot()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Data.Member("ObjectSet").Item(1).Read().Unwrap(), Is.EqualTo(_fakeGame.OtherData));
            Assert.That(Data.Member("ObjectSet").Item(1).Member("Hp").Read<int>().Unwrap(), Is.EqualTo(500));
        }
    }

    // An object item of an array, a set and a map reads as an Address both boxed and typed.
    [Test]
    public void Read_ObjectItemOfEachCollection_ReadsAsAnAddress()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Data.Member("Items").Item(1).Read().Unwrap(), Is.EqualTo(_fakeGame.OtherData));
            Assert.That(Data.Member("ObjectSet").Item(0).Read<Address>().Unwrap(), Is.EqualTo(_fakeGame.Data));
            Assert.That(Data.Member("ObjectDict").Item("other").Read().Unwrap(), Is.EqualTo(_fakeGame.OtherData));
        }
    }

    // A failed read of the root reaches every caller as a MemberPathError that can work later.
    [Test]
    public void Read_RootSlotThatDoesNotRead_FailsWithoutAShapeMismatch()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.GWorldSlot, _fakeGame.UnreadableAddress);
        var hp = Data.Member("Hp");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hp.Read().UnwrapErr(), Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
            Assert.That(hp.Read<int>().UnwrapErr(), Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
        }
    }

    // The root alone only reads as an Address, so any other type fails as a shape mismatch.
    [Test]
    public void Read_RootAsAnotherType_FailsWithAShapeMismatch()
    {
        var error = _game.GWorld.Path.Read<int>().UnwrapErr();

        Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
    }
}
