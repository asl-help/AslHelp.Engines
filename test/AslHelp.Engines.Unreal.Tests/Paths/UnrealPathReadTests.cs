using AslHelp.Engines.Errors;
using AslHelp.Memory;
using NUnit.Framework;
using static AslHelp.Engines.Unreal.Tests.JsonEdits;

namespace AslHelp.Engines.Unreal.Tests.Paths;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealPathReadTests(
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

    // A direct read boxes the value in the type of its kind.
    [Test]
    public void Read_IntMember_ReturnsTheBoxedInt()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Data.Member("Hp").Read().Unwrap(), Is.EqualTo(FakeGame.Hp));
            Assert.That(Data.Member("StringValue").Read().Unwrap(), Is.EqualTo(FakeGame.StringText));
        }
    }

    // The root alone doesn't have a property, so it reads as the address of its object.
    [Test]
    public void Read_Root_ReturnsItsAddress()
    {
        Assert.That(_game.GWorld.Path.Read().Unwrap(), Is.EqualTo(_fakeGame.World));
    }

    // A typed read gives the same value as the watcher of the same type.
    [Test]
    public void Read_Typed_EqualsTheWatcherValue()
    {
        var speed = Data.Member("Speed");

        Assert.That(speed.Read<float>().Unwrap(), Is.EqualTo(speed.Value<float>().CreateWatcher(new ManualTicks()).Current));
    }

    // A direct read in the tick of a watcher reads every segment again, so it sees a write that the watcher doesn't see until the next tick.
    [Test]
    public void Read_AfterAWatcherReadInTheTick_ReadsEverySegmentAgain()
    {
        var hp = Data.Member("Hp");
        _ = hp.Read<int>().Unwrap();
        int coldReads = _fakeGame.Memory.Reads;
        _ = hp.Read<int>().Unwrap();
        coldReads = _fakeGame.Memory.Reads - coldReads;

        var watcher = hp.Value<int>().CreateWatcher(new ManualTicks());
        _ = watcher.Current;
        _fakeGame.Memory.WriteInt32(_fakeGame.Data + FakeGame.HpOffset, 7);
        int reads = _fakeGame.Memory.Reads;
        int value = hp.Read<int>().Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value, Is.EqualTo(7));
            Assert.That(_fakeGame.Memory.Reads - reads, Is.EqualTo(coldReads));
            Assert.That(watcher.Current, Is.EqualTo(FakeGame.Hp));
        }
    }

    // A direct read between 2 watchers of 1 tick doesn't take the shared steps from the 2nd watcher.
    [Test]
    public void Read_Between2WatchersOfATick_DoesNotChangeTheSharedSteps()
    {
        ManualTicks ticks = new();
        var hp = Data.Member("Hp").Value<int>().CreateWatcher(ticks);
        var speed = Data.Member("Speed").Value<float>().CreateWatcher(ticks);
        _ = hp.Current;
        int reads = _fakeGame.Memory.Reads;
        _ = speed.Current;
        int withoutRead = _fakeGame.Memory.Reads - reads;

        ticks.Value++;
        _ = hp.Current;
        _ = Data.Member("Speed").Read<float>().Unwrap();
        reads = _fakeGame.Memory.Reads;
        _ = speed.Current;

        Assert.That(_fakeGame.Memory.Reads - reads, Is.EqualTo(withoutRead));
    }

    // A null object on the way is a read that can work later, not a shape mismatch.
    [Test]
    public void Read_NullObjectOnTheWay_FailsWithoutAShapeMismatch()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.GameMode + FakeGame.DataOffset, Address.Zero);

        var error = Data.Member("Hp").Read<int>().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Message, Is.EqualTo("Can't read GWorld.GameMode.Data.Hp: GWorld.GameMode.Data is null."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).False);
        }
    }

    // Hp is an IntProperty, so a string read fails as a shape mismatch with both types.
    [Test]
    public void Read_WrongType_FailsWithAShapeMismatch()
    {
        var error = Data.Member("Hp").Read<string>().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Message, Is.EqualTo("Can't read GWorld.GameMode.Data.Hp. Hp is IntProperty, which reads as Int32, not String."));
            Assert.That(error, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }

    // The not-found error of a class stays, so every read of the typo fails with the same error instance.
    [Test]
    public void Read_Typo_FailsWithTheSameShapeErrorOnEveryRead()
    {
        var typo = Data.Member("Hpp");

        var first = typo.Read().UnwrapErr();
        var second = typo.Read().UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(first, Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
        }
    }
}
