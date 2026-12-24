using AslHelp.Memory;
using NUnit.Framework;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealGameFunctionTests(
    MemoryLayout memoryLayout,
    Address start,
    string shape)
{
    private const string BothMissing = "Can't read functions: the profile doesn't have offsets.UFunction.FunctionFlags, offsets.UFunction.Func.";
    private const string FuncMissing = "Can't read functions: the profile doesn't have offsets.UFunction.Func.";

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

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeGame(memoryLayout, start, shape);
        _game = _fakeGame.Attach();
    }

    // GameModeBase declares Reset, so a lookup on FixtureGameMode finds it up the super chain.
    [Test]
    public void FindFunction_FunctionOfASuperClass_ReturnsItByExactName()
    {
        var function = Find("FixtureGameMode").FindFunction("Reset").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.Address, Is.EqualTo(_fakeGame.FunctionAddress("GameModeBase.Reset")));
            Assert.That(function.Name, Is.EqualTo("Reset"));
            Assert.That(function.IsNative, Is.True);
            Assert.That(function.Entry.Unwrap(), Is.EqualTo(_fakeGame.ResetEntry));
        }
    }

    // Both game modes declare Tick, so the lookup on each class returns the entry of its own.
    [Test]
    public void FindFunction_OverrideInDerivedClass_ReturnsTheMostDerived()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Find("FixtureGameMode").FindFunction("Tick").Unwrap().Entry.Unwrap(), Is.EqualTo(_fakeGame.TickEntry));
            Assert.That(Find("GameModeBase").FindFunction("Tick").Unwrap().Entry.Unwrap(), Is.EqualTo(_fakeGame.BaseTickEntry));
        }
    }

    // Function names are case-sensitive, so tick fails like a function that no class declares.
    [Test]
    public void FindFunction_NameInOtherCase_FailsWithClassAndName()
    {
        Assert.That(
            Find("FixtureGameMode").FindFunction("tick").UnwrapErr().Message,
            Is.EqualTo("Class FixtureGameMode doesn't have a function tick."));
    }

    // The list has the 2 functions of the class itself, without Reset of its super class. A second get returns the kept list.
    [Test]
    public void Functions_DerivedClass_ListsOnlyItsOwnInDeclarationOrder()
    {
        var klass = Find("FixtureGameMode");
        var functions = klass.Functions.Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(functions.Select(static function => function.Name), Is.EqualTo(["Tick", "ReceiveBeginPlay"]));
            Assert.That(klass.Functions.Unwrap(), Is.SameAs(functions));
        }
    }

    // The class of OnDataChanged is DelegateFunction, which derives from Function. Through 4.24 its properties are on the same chain.
    [Test]
    public void Functions_PropertiesOnTheSameChain_StaysApartFromProperties()
    {
        var klass = Find("FixtureData");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.Functions.Unwrap().Select(static function => function.Name), Is.EqualTo(["OnDataChanged"]));
            Assert.That(klass.Functions.Unwrap()[0].Entry.Unwrap(), Is.EqualTo(_fakeGame.DataChangedEntry));
            Assert.That(klass.Properties.Unwrap().Select(static property => property.Name), Does.Not.Contain("OnDataChanged"));
            Assert.That(klass.FindProperty("Hp").IsOk, Is.True);
            Assert.That(klass.FindFunction("Hp").IsErr, Is.True);
        }
    }

    // ReceiveBeginPlay is a script function, whose code pointer all script functions share.
    [Test]
    public void Entry_ScriptFunction_FailsAsShared()
    {
        var function = Find("FixtureGameMode").FindFunction("ReceiveBeginPlay").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.IsNative, Is.False);
            Assert.That(
                function.Entry.UnwrapErr().Message,
                Is.EqualTo(
                    "Function ReceiveBeginPlay isn't native, so it runs through the shared UObject::ProcessInternal "
                    + "and doesn't have an entry of its own."));
        }
    }

    // A document of an older measure run doesn't have UFunction, so only the functions fail, with each offset that the document needs.
    [Test]
    public void FindFunction_ProfileWithoutFunctionMembers_FailsNamingThem()
    {
        string document = FakeGame.Document(shape, "indirect", "flat");
        var without = _fakeGame.Attach(JsonEdits.Remove(document, "offsets", "UFunction")).FindClass("FixtureGameMode").Unwrap();
        var withoutFunc = _fakeGame.Attach(JsonEdits.Remove(document, "offsets", "UFunction", "Func")).FindClass("FixtureGameMode").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without.FindFunction("Tick").UnwrapErr().Message, Is.EqualTo(BothMissing));
            Assert.That(without.Functions.UnwrapErr().Message, Is.EqualTo(BothMissing));
            Assert.That(without.FindProperty("Data").IsOk, Is.True);
            Assert.That(withoutFunc.FindFunction("Tick").UnwrapErr().Message, Is.EqualTo(FuncMissing));
        }
    }

    // A failed read isn't kept, so the same class finds its functions once the children pointer reads again.
    [Test]
    public void FindFunction_FailedReadThenGood_ReadsAgain()
    {
        var klass = Find("FixtureGameMode");
        var children = _fakeGame.FixtureGameModeClass + FakeGame.ObjectChildrenOffset;
        var first = _fakeGame.Memory.ReadPointer(children).Unwrap();

        _fakeGame.Memory.WritePointer(children, _fakeGame.UnreadableAddress);
        bool findFailed = klass.FindFunction("Tick").IsErr;
        bool listFailed = klass.Functions.IsErr;
        _fakeGame.Memory.WritePointer(children, first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(findFailed, Is.True);
            Assert.That(listFailed, Is.True);
            Assert.That(klass.FindFunction("Tick").Unwrap().Address, Is.EqualTo(_fakeGame.FunctionAddress("FixtureGameMode.Tick")));
            Assert.That(klass.Functions.Unwrap(), Has.Count.EqualTo(2));
        }
    }

    // The message has the function, the address of the failed read and the layout field with its offset.
    [TestCase(FakeGame.FunctionFlagsOffset, "flags", "FunctionFlags")]
    [TestCase(FakeGame.FuncOffset, "entry", "Func")]
    public void FindFunction_MemberUnreadable_FailsWithTheFunctionAndOffset(int offset, string part, string field)
    {
        var function = _fakeGame.FunctionAddress("FixtureGameMode.Tick");
        _fakeGame.Memory.Fail(function + offset);

        Assert.That(
            Find("FixtureGameMode").FindFunction("Tick").UnwrapErr().Message,
            Does.StartWith($"Can't read the {part} of the function at {function}: reading {function + offset} failed. ")
                .And.EndsWith($" Check FunctionLayout.{field} (0x{offset:X})."));
    }

    // The flags are 4 bytes, so the native bit in the 4 bytes behind them doesn't make the function native.
    [Test]
    public void FindFunction_NativeBitBehindTheFlags_IsNotNative()
    {
        _fakeGame.Memory.Write(_fakeGame.FunctionAddress("FixtureGameMode.ReceiveBeginPlay") + FakeGame.FunctionFlagsOffset + 4, 0x400u);

        Assert.That(Find("FixtureGameMode").FindFunction("ReceiveBeginPlay").Unwrap().IsNative, Is.False);
    }

    private UnrealClass Find(string name)
    {
        return _game.FindClass(name).Unwrap();
    }
}
