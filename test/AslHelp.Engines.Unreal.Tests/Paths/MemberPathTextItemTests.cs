using AslHelp.Engines.Errors;
using AslHelp.Memory;
using NUnit.Framework;
using System;

namespace AslHelp.Engines.Unreal.Tests.Paths;

[TestFixtureSource(nameof(_fixtures))]
public sealed class MemberPathTextItemTests(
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

    // A Blueprint member can have a name with a space, which a script only writes as a text item. The key is case-sensitive like a member.
    [Test]
    public void Item_TextKeyAfterAnObject_ReadsTheMember()
    {
        _fakeGame.RenameProperty("Hp", "Max HP");
        var maxHp = Data.Item("Max HP");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(maxHp.Read<int>().Unwrap(), Is.EqualTo(FakeGame.Hp));
            Assert.That(maxHp.Read().Unwrap(), Is.EqualTo(FakeGame.Hp));
            Assert.That(maxHp.CreateWatcher<int>(new ManualTicks()).Current, Is.EqualTo(FakeGame.Hp));
            Assert.That(
                Data.Item("max hp").Read().UnwrapErr().Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data[\"max hp\"]. Class FixtureData doesn't have a property max hp."));
            Assert.That(maxHp.ToString(), Is.EqualTo("GWorld.GameMode.Data[\"Max HP\"]"));
        }
    }

    // Position is a struct, so the text item adds the offset of its member X.
    [Test]
    public void Item_TextKeyAfterAStruct_ReadsTheMember()
    {
        _fakeGame.RenameProperty("VectorX", "Pos X");

        Assert.That(Data.Member("Position").Item("Pos X").Read<float>().Unwrap(), Is.EqualTo(1f));
    }

    // A text item goes through an object pointer like a member, so the steps after it read the object and the collection it reaches.
    [Test]
    public void Item_TextKeysInALongerPath_ReadLikeMembers()
    {
        var data = _game.GWorld.Item("GameMode").Item("Data");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.Member("Hp").Read<int>().Unwrap(), Is.EqualTo(FakeGame.Hp));
            Assert.That(data.Item("IntArray").Item(1).Read<int>().Unwrap(), Is.EqualTo(200));
            Assert.That(data.Item("IntArray").Count.Read<int>().Unwrap(), Is.EqualTo(3));
            Assert.That(data.Item("Items").Item(1).Item("Hp").Read<int>().Unwrap(), Is.EqualTo(500));
        }
    }

    // A text item that the class doesn't have fails like a misspelled member, with the name without quotes.
    [Test]
    public void Item_TextKeyNotOnTheClass_FailsAsAShapeMismatch()
    {
        var error = Data.Item("Is Dead?").Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                error.Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data[\"Is Dead?\"]. Class FixtureData doesn't have a property Is Dead?."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }

    // ObjectDict is a map, so a text item after it looks the key up even when the key is the name of a member of its values.
    [Test]
    public void Item_TextKeyAfterAMapOfObjects_FindsTheKeyAndThenTheMember()
    {
        var objectDict = Data.Item("ObjectDict");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(objectDict.Item("other").Item("Hp").Read<int>().Unwrap(), Is.EqualTo(500));
            Assert.That(
                objectDict.Item("Hp").Read().UnwrapErr(),
                Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
        }
    }

    // A text item that reads a member isn't a collection, so an index after it fails with the text item as written.
    [Test]
    public void Item_IndexAfterATextKeyMember_FailsNotCollection()
    {
        var error = Data.Item("Position").Item(0).Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                error.Message,
                Is.EqualTo("Can't read GWorld.GameMode.Data[\"Position\"][0]. Data[\"Position\"] isn't a collection, so it can't take the index 0."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }

    // An empty text item is a member without a name, which no class has.
    [Test]
    public void Item_EmptyTextKeyAfterAnObject_FailsAsAShapeMismatch()
    {
        Assert.That(
            Data.Item("").Read().UnwrapErr(),
            Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
    }

    // The hop of a text item looks the member up per class, so a class loaded at the address of the old one finds its own offset.
    [Test]
    public void Item_TextKeyAfterTheClassChanges_ReadsTheMemberOfTheNewClass()
    {
        ManualTicks ticks = new();
        var watcher = _game.GWorld.Item("GameMode").Item("Data").CreateWatcher<Address>(ticks);
        _ = watcher.Current;

        _fakeGame.ReplaceFixtureGameModeClass();
        ticks.Value++;

        Assert.That(watcher.Current, Is.EqualTo(_fakeGame.OtherData));
    }

    // A text item resolves its member once per class, so a watcher of it doesn't allocate after the first tick.
    [Test]
    public void Item_TextKeyWatcherSteadyState_DoesNotAllocate()
    {
        ManualTicks ticks = new();
        var watcher = Data.Item("Hp").CreateWatcher<int>(ticks);
        var boxed = Data.Item("Hp").CreateWatcher(ticks);
        _ = watcher.Current;
        _ = boxed.Current;
        ticks.Value++;
        _ = watcher.Current;
        _ = boxed.Current;

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int count = 0; count < 100; count++)
        {
            ticks.Value++;
            _ = watcher.Current;
            _ = boxed.Current;
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.EqualTo(FakeGame.Hp));
            Assert.That(bytes, Is.Zero);
        }
    }

    // Only a string key reads a member, so a bool key after an object still fails because the object isn't a collection.
    [Test]
    public void Item_BoolKeyAfterAnObject_FailsNotCollection()
    {
        var error = Data.Item(true).Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Message, Is.EqualTo("Can't read GWorld.GameMode.Data[true]. Data isn't a collection, so it can't take the index true."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }
}
