using AslHelp.Engines.Errors;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Paths;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests.Paths;

[TestFixtureSource(nameof(_fixtures))]
public sealed class MemberPathEdgeTests(
    MemoryLayout memoryLayout,
    Address start,
    string shape)
{
    private const int ClassOffset = 0x10;
    private const int HopCount = 100;
    private const int ProbeCount = 1000;

    // Starts every address above the signed 4-byte range on x86 and above 4 GB on x64, so a 4-byte or sign-extended pointer read fails.
    private static readonly TestFixtureData[] _fixtures =
    [
        new(MemoryLayouts.X86, new Address(0x8000_0000), "uproperty"),
        new(MemoryLayouts.X86, new Address(0x8000_0000), "ffield"),
        new(MemoryLayouts.X64, new Address(0x7FF6_0000_0000), "uproperty"),
        new(MemoryLayouts.X64, new Address(0x7FF6_0000_0000), "ffield"),
    ];

    private FakeGame _fakeGame = null!;
    private UnrealGame _game = null!;

    private IMemberPath Data => _game.GWorld.Member("GameMode").Member("Data");

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeGame(memoryLayout, start, shape);
        _game = _fakeGame.Attach();
    }

    // A game mode whose block ends before Data reads its class and fails the pointer read with the hop and the address.
    [Test]
    public void Read_ObjectEndsBeforeTheMember_FailsWithTheHopAndTheAddress()
    {
        var gameMode = start + 0x26_0000;
        _fakeGame.Memory.Add(gameMode, new byte[0x20]);
        _fakeGame.Memory.WritePointer(gameMode + ClassOffset, _fakeGame.FixtureGameModeClass);
        _fakeGame.Memory.WritePointer(_fakeGame.World + FakeGame.GameModeOffset, gameMode);
        var pointer = gameMode + FakeGame.DataOffset;

        Assert.That(
            Data.Read<Address>().UnwrapErr().Message,
            Is.EqualTo(
                $"Can't read GWorld.GameMode.Data. Can't read Data of the object at {gameMode}: reading {pointer} failed. "
                + $"No block contains {pointer}."));
    }

    // An object the engine is still creating has a class pointer of 0, which fails the hop that reads from it.
    [Test]
    public void Read_ClassPointerZeroInTheMiddle_FailsWithTheHop()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + ClassOffset, Address.Zero);

        Assert.That(
            Data.Read<Address>().UnwrapErr().Message,
            Is.EqualTo(
                $"Can't read GWorld.GameMode.Data. The class pointer of the object at {_fakeGame.GameMode} is 0. "
                + "Check ObjectLayout.Class (0x10)."));
    }

    // A freed game mode can leave any bits in the pointer, so the highest address fails with a result and doesn't throw.
    [Test]
    public void Read_HighestAddressInTheMiddle_FailsWithTheClassRead()
    {
        Address garbage = new(memoryLayout.PointerSize == sizeof(ulong) ? ulong.MaxValue : uint.MaxValue);
        _fakeGame.Memory.WritePointer(_fakeGame.World + FakeGame.GameModeOffset, garbage);

        Assert.That(
            Data.Read<Address>().UnwrapErr().Message,
            Does.StartWith($"Can't read GWorld.GameMode.Data. Can't read the class of the object at {garbage}: "));
    }

    // Hp is an IntProperty, so a read of a member after it fails as a shape mismatch.
    [Test]
    public void Read_MemberAfterAValueMember_FailsAsAShapeMismatch()
    {
        var error = Data.Member("Hp").Member("X").Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                error.Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data.Hp.X at GWorld.GameMode.Data.Hp. Hp is IntProperty, which doesn't have members."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }

    // IntArray is a collection, so a read of a member after it fails, but the member Count reads the number of elements.
    [Test]
    public void Read_MemberAfterACollection_FailsUnlessItIsCount()
    {
        var intArray = Data.Member("IntArray");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                intArray.Member("Length").Read().UnwrapErr().Message,
                Is.EqualTo(
                    "Can't read GWorld.GameMode.Data.IntArray.Length. "
                    + "IntArray is a collection, so it takes an index or Count, not the member Length."));
            Assert.That(
                intArray.Member("count").Read().UnwrapErr().Message,
                Is.EqualTo(
                    "Can't read GWorld.GameMode.Data.IntArray.count. "
                    + "IntArray is a collection, so it takes an index or Count, not the member count."));
            Assert.That(intArray.Member("Count").Read<int>().Unwrap(), Is.EqualTo(3));
            Assert.That(intArray.Count.Read<int>().Unwrap(), Is.EqualTo(3));
        }
    }

    // The only member of a set or a map is Count, so count and COUNT fail like a member that doesn't exist.
    [TestCase("IntSet", "count")]
    [TestCase("IntSet", "COUNT")]
    [TestCase("IntDict", "count")]
    [TestCase("IntDict", "COUNT")]
    public void Read_CountInOtherCaseAfterASetOrAMap_FailsLikeAnyOtherMember(
        string collection,
        string name)
    {
        var path = Data.Member(collection);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                path.Member(name).Read().UnwrapErr().Message,
                Is.EqualTo(
                    $"Can't read GWorld.GameMode.Data.{collection}.{name}. "
                    + $"{collection} is a collection, so it takes an index or Count, not the member {name}."));
            Assert.That(path.Member("Count").Read<int>().Unwrap(), Is.EqualTo(path.Count.Read<int>().Unwrap()));
        }
    }

    // Names are case-sensitive at every step of a path, so gamemode fails in the middle and x fails after a struct.
    [Test]
    public void Read_NameInOtherCaseInTheMiddleOrAfterAStruct_FailsWithTheMember()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _game.GWorld.Member("gamemode").Member("Data").Read<Address>().UnwrapErr().Message,
                Does.EndWith("Class World doesn't have a property gamemode."));
            Assert.That(
                Data.Member("Position").Member("x").Read<float>().UnwrapErr().Message,
                Does.EndWith("Class Vector doesn't have a property x."));
        }
    }

    // The class of Data declares HP next to Hp of FixtureData, so 2 watchers on the same ticks read 2 values.
    [Test]
    public void CreateWatcher_TwoMembersThatDifferByCase_ReadTheirOwnValues()
    {
        _fakeGame.WriteClass(_fakeGame.Data, _fakeGame.CreateClass("FIXTUREDATA", _fakeGame.FixtureDataClass, "HP"));
        _fakeGame.Memory.WriteInt32(_fakeGame.Data + 0x80, 17);
        ManualTicks ticks = new();

        var hp = Data.Member("Hp").CreateWatcher<int>(ticks);
        var upper = Data.Member("HP").CreateWatcher<int>(ticks);

        Assert.That((hp.Current, upper.Current), Is.EqualTo((FakeGame.Hp, 17)));
    }

    // FIXTUREDATA with a property HP replaces FixtureData at its address, so a path doesn't read the property of the old class.
    [Test]
    public void Read_ClassReplacedByOneInOtherCase_ReadsOnlyTheNewMember()
    {
        var hp = Data.Member("Hp");
        var upper = Data.Member("HP");
        var before = (Hp: hp.Read<int>(), Upper: upper.Read<int>());

        _fakeGame.WriteName(_fakeGame.FixtureDataClass, "FIXTUREDATA");
        _fakeGame.RenameProperty("Hp", "HP");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((before.Hp.IsOk, before.Upper.IsOk), Is.EqualTo((true, false)));
            Assert.That(hp.Read<int>().UnwrapErr().Message, Does.EndWith("Class FIXTUREDATA doesn't have a property Hp."));
            Assert.That(upper.Read<int>().Unwrap(), Is.EqualTo(FakeGame.Hp));
        }
    }

    // IntArray takes an int index and IntDict int keys, so a read of a string key fails as a shape mismatch and an index past the count fails
    // as a miss.
    [Test]
    public void Read_KeyOfTheWrongType_FailsAsAShapeMismatch()
    {
        var intArray = Data.Member("IntArray");
        var pastTheCount = intArray.Item(3).Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                intArray.Item("two").Read().UnwrapErr().Message,
                Is.EqualTo(
                    "Can't read GWorld.GameMode.Data.IntArray[\"two\"]. "
                    + "The keys of IntArray are Int32, which the key \"two\" can't match."));
            Assert.That(Data.Member("IntDict").Item("two").Read().IsErr, Is.True);
            Assert.That(pastTheCount, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
        }
    }

    // Data is an object and Hp an int, so a read of an index after Data and of Count after Hp fails.
    [Test]
    public void Read_ItemOrCountOnANonCollection_Fails()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                Data.Item(1).Read().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data[1]. Data isn't a collection, so it can't take the index 1."));
            Assert.That(
                Data.Member("Hp").Count.Read().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data.Hp.Count at GWorld.GameMode.Data.Hp. Hp is IntProperty, which doesn't have members."));
        }
    }

    // Position is a struct and not an array, so a read of an index and of Count after it fails.
    [Test]
    public void Read_ItemOrCountOnANumberStruct_Fails()
    {
        var position = Data.Member("Position");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                position.Item(0).Read().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data.Position[0]. Position isn't a collection, so it can't take the index 0."));
            Assert.That(
                position.Count.Read().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data.Position.Count. Position isn't a collection, so it doesn't have a Count."));
            Assert.That(position.Member("X").Read<float>().Unwrap(), Is.EqualTo(1f));
        }
    }
    // A quote in a map key prints escaped in the path, so the text shows 1 key.
    [Test]
    public void ToString_AKeyWithAQuote_PrintsTheKeyEscaped()
    {
        Assert.That(Data.Member("Dict").Item("a\"][\"b").ToString(), Is.EqualTo("GWorld.GameMode.Data.Dict[\"a\\\"][\\\"b\"]"));
    }

    // 2 watchers of 1 struct share its bound property, so a read of the second doesn't change the value the first returned.
    [Test]
    public void CreateWatcher_TwoWatchersOfOneStruct_KeepTheirOwnValues()
    {
        ManualTicks secondTicks = new();
        var first = Data.Member("Position").CreateWatcher(new ManualTicks());
        var second = Data.Member("Position").CreateWatcher(secondTicks);
        var before = (StructValue)first.Current!;
        _ = second.Current;

        _fakeGame.Memory.Write(_fakeGame.Data + FakeGame.PositionOffset + 4, 5f);
        secondTicks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((StructValue)second.Current!)["Y"], Is.EqualTo(5f));
            Assert.That(before["Y"], Is.EqualTo(2f));
            Assert.That(first.Current, Is.SameAs(before));
        }
    }

    // A typed struct watcher keeps its value while no member changes, so Changed stays false.
    [Test]
    public void CreateWatcher_TypedStructSteadyState_KeepsTheValue()
    {
        ManualTicks ticks = new();
        var watcher = Data.Member("Mixed").CreateWatcher<StructValue>(ticks);
        var first = watcher.Current;
        ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.SameAs(first));
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A class at a freed address is another class, so the hop looks Data up again and doesn't use the offset of the old class.
    [Test]
    public void Read_ClassReplacedAtTheSameAddress_UsesTheOffsetOfTheNewClass()
    {
        var data = Data;
        var before = data.Read<Address>();

        _fakeGame.ReplaceFixtureGameModeClass();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before.Unwrap(), Is.EqualTo(_fakeGame.Data));
            Assert.That(data.Read<Address>().Unwrap(), Is.EqualTo(_fakeGame.OtherData));
        }
    }

    // The world points at itself, so 100 hops end at the world and a steady state read costs 1 slot read and 3 reads per hop.
    [Test]
    public void Read_HundredHopsThroughASelfPointer_ReadsThreePerHop()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.World + FakeGame.GameModeOffset, _fakeGame.World);
        var path = Enumerable.Range(0, HopCount).Aggregate(_game.GWorld, (prefix, _) => prefix.Member("GameMode"));
        _ = path.Read<Address>().Unwrap();

        int reads = _fakeGame.Memory.Reads;
        var world = path.Read<Address>().Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(world, Is.EqualTo(_fakeGame.World));
            Assert.That(_fakeGame.Memory.Reads - reads, Is.EqualTo(1 + (3 * HopCount)));
            Assert.That(path.ToString(), Has.Length.EqualTo("GWorld".Length + (HopCount * ".GameMode".Length)));
        }
    }

    // Reading a path with a null game mode doesn't allocate after the first read.
    [Test]
    public void Read_NullObjectSteadyState_DoesNotAllocate()
    {
        var data = Data;
        _fakeGame.Memory.WritePointer(_fakeGame.World + FakeGame.GameModeOffset, Address.Zero);
        _ = data.Read<Address>().UnwrapErr();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int count = 0; count < ProbeCount; count++)
        {
            _ = data.Read<Address>();
        }

        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    // Reading Data from a game mode of GameModeBase doesn't allocate after the first read.
    [Test]
    public void Read_MemberNotOnTheClassSteadyState_DoesNotAllocate()
    {
        var data = Data;
        _fakeGame.Memory.WritePointer(_fakeGame.World + FakeGame.GameModeOffset, _fakeGame.BaseGameMode);
        _ = data.Read<Address>().UnwrapErr();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int count = 0; count < ProbeCount; count++)
        {
            _ = data.Read<Address>();
        }

        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    // 2 paths from 1 prefix share its hop, so a failed read of 1 doesn't break the other.
    [Test]
    public void Read_SiblingPathFailsFirst_OtherPathStillReads()
    {
        var gameMode = _game.GWorld.Member("GameMode");
        var mana = gameMode.Member("Mana");
        var data = gameMode.Member("Data");

        var failure = mana.Read<Address>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                failure.UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Mana. Class FixtureGameMode doesn't have a property Mana."));
            Assert.That(data.Read<Address>().Unwrap(), Is.EqualTo(_fakeGame.Data));
        }
    }

    // A member name outside ASCII prints as is in the path and in the cause.
    [Test]
    public void Read_NonAsciiMember_FailsWithTheNameAsIs()
    {
        Assert.That(
            _game.GWorld.Member("ゲーム ü").Read<Address>().UnwrapErr().Message,
            Is.EqualTo("Can't read GWorld.ゲーム ü. Class World doesn't have a property ゲーム ü."));
    }

    // A watcher of a member of another kind fails the same way on every tick, so the read doesn't allocate after the first.
    [Test]
    public void Read_WrongKindSteadyState_DoesNotAllocate()
    {
        var speed = _game.GWorld.Member("GameMode").Member("Data").Member("Speed");
        _ = speed.Read<int>().UnwrapErr();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int count = 0; count < 1000; count++)
        {
            _ = speed.Read<int>();
        }

        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
