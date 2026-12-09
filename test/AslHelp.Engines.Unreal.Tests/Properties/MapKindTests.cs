using AslHelp.Engines.Unreal.Paths;
using AslHelp.Memory;
using NUnit.Framework;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Tests.Properties;

[TestFixtureSource(nameof(_fixtures))]
public sealed class MapKindTests(
    MemoryLayout memoryLayout,
    Address start,
    string shape)
{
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

    // Dict has FString keys, so "two" finds the second pair and reads its value at the offset of the value property.
    [Test]
    public void Element_StringKey_ReadsTheValueAtTheValueOffset()
    {
        Assert.That(Data.Member("Dict").Item("two").Read<int>().Unwrap(), Is.EqualTo(2));
    }

    // NameDict has name keys, so a text matches a name and a name with a number matches its text with the number.
    [TestCase(FakeGame.NameText, 7)]
    [TestCase("Hp_4", 8)]
    public void Element_NameKey_MatchesByTheNameText(string key, int expected)
    {
        Assert.That(Data.Member("NameDict").Item(key).Read<int>().Unwrap(), Is.EqualTo(expected));
    }

    // A long key converts to the int key type, so 5L finds the value 50 like an int key finds 60.
    [Test]
    public void Element_IntegerKeysOfOtherTypes_ConvertToTheKeyType()
    {
        var intDict = Data.Member("IntDict");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(intDict.Item(5L).Read<int>().Unwrap(), Is.EqualTo(50));
            Assert.That(intDict.Item(6).Read<int>().Unwrap(), Is.EqualTo(60));
        }
    }

    // A key the map doesn't have and a long that doesn't fit an int key fail with the map and the key.
    [TestCase(7L, "7")]
    [TestCase(5_000_000_000L, "5000000000")]
    public void Element_MissingKey_FailsWithTheKey(long key, string text)
    {
        Assert.That(
            Data.Member("IntDict").Item(key).Read<int>().UnwrapErr().Message,
            Is.EqualTo($"Can't read GWorld.GameMode.Data.IntDict[{text}]. IntDict doesn't have the key {text}."));
    }

    // An int key reads the keys of every slot in 1 read, so a lookup doesn't read the key of each slot apart.
    [Test]
    public void Element_IntKey_ReadsTheKeysOfEverySlotInOneRead()
    {
        var pairs = _fakeGame.CollectionData + 0x4700;
        var value = Data.Member("IntDict").Item(6);
        _ = value.Read<int>().Unwrap();
        int reads = _fakeGame.Memory.ReadsAt(pairs);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Read<int>().Unwrap(), Is.EqualTo(60));
            Assert.That(_fakeGame.Memory.ReadsAt(pairs) - reads, Is.EqualTo(1));
            Assert.That(_fakeGame.Memory.ReadsAt(pairs + 0x10) + _fakeGame.Memory.ReadsAt(pairs + 0x20), Is.Zero);
        }
    }

    // A name key reads the ids and numbers of every slot in 1 read and compares the kept texts, so a lookup doesn't read each name apart.
    [Test]
    public void Element_NameKey_ReadsTheNamesOfEverySlotInOneRead()
    {
        var pairs = _fakeGame.CollectionData + 0x4800;
        var value = Data.Member("NameDict").Item("Hp_4");
        _ = value.Read<int>().Unwrap();
        int reads = _fakeGame.Memory.ReadsAt(pairs);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Read<int>().Unwrap(), Is.EqualTo(8));
            Assert.That(_fakeGame.Memory.ReadsAt(pairs) - reads, Is.EqualTo(1));
            Assert.That(_fakeGame.Memory.ReadsAt(pairs + 0x4) + _fakeGame.Memory.ReadsAt(pairs + 0x10), Is.Zero);
        }
    }

    // A string key compares the length of each used slot first, so a key of another length reads no characters.
    [Test]
    public void Element_StringKeyOfAnotherLength_ReadsNoCharacters()
    {
        var chars = _fakeGame.CollectionData + 0x4600;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Data.Member("Dict").Item("three").Read<int>().IsErr, Is.True);
            Assert.That(_fakeGame.Memory.ReadsAt(chars) + _fakeGame.Memory.ReadsAt(chars + 0x10), Is.Zero);
        }
    }

    // A key property whose offset reads below 0 fails the lookup with the offset, because a key can't sit in front of the start of its slot.
    [Test]
    public void Element_IntKeyOffsetBelowZero_FailsWithTheOffset()
    {
        _fakeGame.Memory.WriteInt32(_fakeGame.PropertyAddress("IntDictKey") + FakeGame.PropertyOffsetOffset, -8);

        Assert.That(
            Data.Member("IntDict").Item(6).Read<int>().UnwrapErr().Message,
            Does.EndWith("IntDict has the offset -8, which is below 0. Check PropertyLayout.Offset."));
    }

    // Name and string keys check the offset before they read the slots, like number keys.
    [TestCase("NameDict", "Hp_4")]
    [TestCase("Dict", "two")]
    public void Element_TextKeyOffsetBelowZero_FailsWithTheOffset(string map, string key)
    {
        _fakeGame.Memory.WriteInt32(_fakeGame.PropertyAddress(map + "Key") + FakeGame.PropertyOffsetOffset, -8);

        Assert.That(
            Data.Member(map).Item(key).Read<int>().UnwrapErr().Message,
            Does.EndWith($"{map} has the offset -8, which is below 0. Check PropertyLayout.Offset."));
    }

    // MixedDict has struct values, so a key steps into the struct at the offset of the value property.
    [Test]
    public void Indexer_StructValue_StepsIntoTheValue()
    {
        Assert.That(Data.Member("MixedDict").Item(5).Member("B").Read<float>().Unwrap(), Is.EqualTo(6f));
    }

    // IntDict has int keys and int values, so it reads as a dictionary and a watcher keeps it while it doesn't change.
    [Test]
    public void CreateWatcher_IntToIntMap_ReadsADictionaryAndKeepsIt()
    {
        Dictionary<int, int> expected = new() { [4] = 40, [5] = 50, [6] = 60 };
        ManualTicks ticks = new();
        var watcher = Data.Member("IntDict").CreateWatcher<Dictionary<int, int>>(ticks);
        var first = watcher.Current;
        ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EquivalentTo(expected));
            Assert.That(watcher.Current, Is.SameAs(first));
        }
    }

    // A changed value creates a new dictionary, so Old keeps the value before.
    [Test]
    public void CreateWatcher_ChangedValue_CreatesANewDictionary()
    {
        ManualTicks ticks = new();
        var watcher = Data.Member("IntDict").CreateWatcher<Dictionary<int, int>>(ticks);
        _ = watcher.Current;

        _fakeGame.Memory.WriteInt32(_fakeGame.CollectionData + 0x4700 + 0x14, 55);
        ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current![5], Is.EqualTo(55));
            Assert.That(watcher.Old![5], Is.EqualTo(50));
        }
    }

    // A struct reads as a StructValue, so a map of mixed struct values reads a struct value per key.
    [Test]
    public void Read_StructValues_ReadsAStructValuePerKey()
    {
        Assert.That(
            Data.Member("MixedDict").Read<Dictionary<int, StructValue>>().Unwrap(),
            Is.EqualTo(new Dictionary<int, StructValue> { [5] = new("FixtureMixed", ["A", "B"], [5, 6f]) }));
    }

    // ObjectDict has object values, so a key steps into the object and the whole map boxes its values as addresses.
    [Test]
    public void Item_MapWithObjectValues_StepsIntoTheObject()
    {
        var objectDict = Data.Member("ObjectDict");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(objectDict.Item("other").Member("Hp").Read<int>().Unwrap(), Is.EqualTo(500));
            Assert.That(
                objectDict.Read().Unwrap(),
                Is.EqualTo(new Dictionary<string, Address> { ["data"] = _fakeGame.Data, ["other"] = _fakeGame.OtherData }));
        }
    }

    // A path key can't be an address, so a map keyed by objects reads whole and a key on it fails with the key type.
    [Test]
    public void Item_MapKeyedByObjects_FailsWithTheKeyType()
    {
        var objectKeyDict = Data.Member("ObjectKeyDict");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(objectKeyDict.Read().Unwrap(), Is.EqualTo(new Dictionary<Address, int> { [_fakeGame.Data] = 1, [_fakeGame.OtherData] = 2 }));
            Assert.That(
                objectKeyDict.Item(0).Read<int>().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data.ObjectKeyDict[0]. The keys of ObjectKeyDict are Address, which the key 0 can't match."));
        }
    }

    // Count after the map reads its number of pairs.
    [Test]
    public void Count_Map_ReadsTheNumberOfPairs()
    {
        Assert.That(Data.Member("IntDict").Count.Read<int>().Unwrap(), Is.EqualTo(3));
    }

    // 2 paths to MixedDict share 1 read, so another value read between 2 ticks keeps the dictionary of the watcher.
    [Test]
    public void CreateWatcher_OtherReadBetweenTicks_KeepsTheDictionary()
    {
        var b = _fakeGame.CollectionData + 0x4900 + 0x8;
        ManualTicks ticks = new();
        var watcher = Data.Member("MixedDict").CreateWatcher<Dictionary<int, StructValue>>(ticks);
        var first = watcher.Current;

        _fakeGame.Memory.WriteInt32(b, 1);
        _ = Data.Member("MixedDict").Read<Dictionary<int, StructValue>>().Unwrap();
        _fakeGame.Memory.Write(b, 6f);
        ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.SameAs(first));
            Assert.That(watcher.Changed, Is.False);
        }
    }
}
