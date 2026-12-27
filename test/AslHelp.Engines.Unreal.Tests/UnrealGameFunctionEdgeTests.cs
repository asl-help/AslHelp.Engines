using AslHelp.Memory;
using NUnit.Framework;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealGameFunctionEdgeTests(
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

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeGame(memoryLayout, start, shape);
        _game = _fakeGame.Attach();
    }

    // World declares only properties, so its list is empty instead of a failure.
    [Test]
    public void Functions_ClassWithoutFunctions_IsEmpty()
    {
        var klass = Find("World");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.Functions.Unwrap(), Is.Empty);
            Assert.That(klass.FindFunction("Tick").UnwrapErr().Message, Is.EqualTo("Class World doesn't have a function Tick."));
        }
    }

    // Through 4.24 the properties are on the same chain. Reading them first doesn't change which functions the class finds.
    [Test]
    public void FindFunction_AfterProperties_StillFindsTheFunction()
    {
        var klass = Find("FixtureData");
        bool hpFound = klass.FindProperty("Hp").IsOk;
        var properties = klass.Properties.Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hpFound, Is.True);
            Assert.That(klass.FindFunction("OnDataChanged").Unwrap().Entry.Unwrap(), Is.EqualTo(_fakeGame.DataChangedEntry));
            Assert.That(klass.Functions.Unwrap(), Has.Count.EqualTo(1));
            Assert.That(klass.Properties.Unwrap(), Is.SameAs(properties));
        }
    }

    // A script can look up a function on every update, so a kept lookup doesn't read memory again. A missing name doesn't either.
    [Test]
    public void FindFunction_SecondCall_ReadsNothing()
    {
        var klass = Find("FixtureGameMode");
        var first = klass.FindFunction("Tick").Unwrap();
        int reads = _fakeGame.Memory.Reads;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.FindFunction("Tick").Unwrap(), Is.SameAs(first));
            Assert.That(klass.FindFunction("Missing").IsErr, Is.True);
            Assert.That(_fakeGame.Memory.Reads, Is.EqualTo(reads));
        }
    }

    // SparseDelegateFunction derives from Function through DelegateFunction.
    [Test]
    public void FindFunction_SparseDelegateFunction_IsAFunction()
    {
        var function = _fakeGame.FunctionAddress("FixtureData.OnDataChanged");
        _fakeGame.WriteClass(function, _fakeGame.CreateClass("SparseDelegateFunction", ClassOf(function)));

        Assert.That(Find("FixtureData").FindFunction("OnDataChanged").Unwrap().Address, Is.EqualTo(function));
    }

    // Tick_1 is another name than Tick, so Tick falls through to the super class.
    [Test]
    public void FindFunction_NameWithNumber_MatchesOnlyTheFullName()
    {
        var function = _fakeGame.FunctionAddress("FixtureGameMode.Tick");
        _fakeGame.Memory.WriteInt32(function + FakeGame.ObjectLayout.Name + sizeof(int), 2);
        var klass = Find("FixtureGameMode");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.FindFunction("Tick_1").Unwrap().Address, Is.EqualTo(function));
            Assert.That(klass.FindFunction("Tick").Unwrap().Address, Is.EqualTo(_fakeGame.FunctionAddress("GameModeBase.Tick")));
        }
    }

    // A chain of 64 classes ends at its null pointer and a longer one fails, while the functions of the class itself still read.
    [TestCase(64, false)]
    [TestCase(65, true)]
    public void FindFunction_SuperChainAroundLimit_FindsOnTheLastLevelAndFailsPastIt(int levels, bool fails)
    {
        // Append the classes behind GameModeBase, which is the 2nd level.
        var last = _fakeGame.GameModeBaseClass;

        for (int level = 3; level <= levels; level++)
        {
            var super = start + 0xE0_0000 + (level * 0x100);
            _fakeGame.Memory.AddObject(super, FakeGame.ObjectLayout, nameId: 0);
            _fakeGame.Memory.WritePointer(last + FakeGame.SuperStructOffset, super);
            last = super;
        }

        var function = _fakeGame.FunctionAddress("FixtureData.OnDataChanged");
        _fakeGame.Memory.WritePointer(function + FakeGame.ObjectLayout.Outer, last);
        _fakeGame.Memory.WritePointer(last + FakeGame.ObjectChildrenOffset, function);

        var klass = Find("FixtureGameMode");
        var found = klass.FindFunction("OnDataChanged");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.IsErr, Is.EqualTo(fails));
            Assert.That(found.Map(static found => found.Address).UnwrapOr(Address.Zero), Is.EqualTo(fails ? Address.Zero : function));
            Assert.That(klass.Functions.Unwrap(), Has.Count.EqualTo(2));
        }
    }

    // Only the bit 0x400 makes a function native. The other bits don't change that.
    [TestCase(0u, false)]
    [TestCase(0x400u, true)]
    [TestCase(0xFFFF_FBFFu, false)]
    [TestCase(0xFFFF_FFFFu, true)]
    public void IsNative_Flags_ReadsOnlyTheNativeBit(uint flags, bool isNative)
    {
        _fakeGame.Memory.Write(_fakeGame.FunctionAddress("FixtureGameMode.Tick") + FakeGame.FunctionFlagsOffset, flags);
        var function = Find("FixtureGameMode").FindFunction("Tick").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.IsNative, Is.EqualTo(isNative));
            Assert.That(function.Entry.IsOk, Is.EqualTo(isNative));
        }
    }

    // Both lookups still find the function because only its entry needs the code pointer.
    [Test]
    public void Entry_NativeFunctionWithFuncOfZero_Fails()
    {
        var tick = _fakeGame.FunctionAddress("FixtureGameMode.Tick");
        _fakeGame.Memory.WritePointer(tick + FakeGame.FuncOffset, Address.Zero);
        var klass = Find("FixtureGameMode");
        var function = klass.FindFunction("Tick").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.Address, Is.EqualTo(tick));
            Assert.That(function.IsNative, Is.True);
            Assert.That(klass.Functions.Unwrap().Select(static function => function.Name), Is.EqualTo(["Tick", "ReceiveBeginPlay"]));
            Assert.That(
                function.Entry.UnwrapErr().Message,
                Is.EqualTo("The code pointer of function Tick is 0. Check FunctionLayout.Func (0xB0)."));
        }
    }

    [Test]
    public void Entry_ScriptFunctionWithFuncOfZero_FailsAsShared()
    {
        _fakeGame.Memory.WritePointer(_fakeGame.FunctionAddress("FixtureGameMode.ReceiveBeginPlay") + FakeGame.FuncOffset, Address.Zero);

        Assert.That(
            Find("FixtureGameMode").FindFunction("ReceiveBeginPlay").Unwrap().Entry.UnwrapErr().Message,
            Does.StartWith("Function ReceiveBeginPlay isn't native, "));
    }

    // A field without a class can be a function, so both lookups fail instead of returning a shorter list.
    [Test]
    public void FindFunction_ClassPointerOfZero_FailsWithThePosition()
    {
        _fakeGame.WriteClass(_fakeGame.FunctionAddress("FixtureGameMode.ReceiveBeginPlay"), Address.Zero);
        var klass = Find("FixtureGameMode");
        string message = $"The class pointer of field 2 of the struct at {_fakeGame.FixtureGameModeClass} is 0. Check ObjectLayout.Class (0x10).";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.Functions.UnwrapErr().Message, Is.EqualTo(message));
            Assert.That(klass.FindFunction("Tick").UnwrapErr().Message, Is.EqualTo(message));
        }
    }

    // DelegateFunction only counts as a function through its super class, so a cut chain fails instead of hiding OnDataChanged.
    [TestCase(false)]
    [TestCase(true)]
    public void FindFunction_FunctionClassUnreadable_Fails(bool superOnly)
    {
        var function = _fakeGame.FunctionAddress("FixtureData.OnDataChanged");

        if (superOnly)
        {
            _fakeGame.Memory.Fail(ClassOf(function) + FakeGame.SuperStructOffset);
        }
        else
        {
            _fakeGame.WriteClass(function, _fakeGame.UnreadableAddress);
        }

        var klass = Find("FixtureData");
        string message = $"Can't read the class of field 1 of the struct at {_fakeGame.FixtureDataClass}. ";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.Functions.UnwrapErr().Message, Does.StartWith(message));
            Assert.That(klass.FindFunction("OnDataChanged").UnwrapErr().Message, Does.StartWith(message));
        }
    }

    // The list doesn't read super classes, so it stays when a super class is broken. The lookup fails until that class reads again.
    [Test]
    public void FindFunction_SuperClassBroken_FailsWhileTheOwnListStays()
    {
        var klass = Find("FixtureGameMode");
        var reset = _fakeGame.FunctionAddress("GameModeBase.Reset");
        var functionClass = ClassOf(reset);

        _fakeGame.WriteClass(reset, Address.Zero);
        var functions = klass.Functions.Unwrap();
        bool findFailed = klass.FindFunction("Reset").IsErr;
        _fakeGame.WriteClass(reset, functionClass);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(findFailed, Is.True);
            Assert.That(klass.FindFunction("Reset").Unwrap().Address, Is.EqualTo(reset));
            Assert.That(klass.FindFunction("Tick").Unwrap().Address, Is.EqualTo(functions[0].Address));
            Assert.That(klass.Functions.Unwrap(), Is.SameAs(functions));
        }
    }

    // The game freed FixtureGameMode and loaded GameMode at its address with only ReceiveBeginPlay, so the kept functions don't come back.
    [Test]
    public void FindFunction_ClassReplacedAtTheSameAddress_ReadsTheNewClass()
    {
        var old = Find("FixtureGameMode");
        bool oldFound = old.FindFunction("Tick").IsOk && old.Functions.IsOk;

        _fakeGame.WriteName(_fakeGame.FixtureGameModeClass, "GameMode");
        _fakeGame.Memory.WritePointer(
            _fakeGame.FixtureGameModeClass + FakeGame.ObjectChildrenOffset,
            _fakeGame.FunctionAddress("FixtureGameMode.ReceiveBeginPlay"));
        var replaced = _game.ClassOf(_fakeGame.GameMode).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(oldFound, Is.True);
            Assert.That(replaced.Name, Is.EqualTo("GameMode"));
            Assert.That(replaced.Address, Is.EqualTo(old.Address));
            Assert.That(replaced.Functions.Unwrap().Select(static function => function.Name), Is.EqualTo(["ReceiveBeginPlay"]));
            Assert.That(replaced.FindFunction("Tick").Unwrap().Address, Is.EqualTo(_fakeGame.FunctionAddress("GameModeBase.Tick")));
        }
    }

    private Address ClassOf(Address obj)
    {
        return _fakeGame.Memory.ReadPointer(obj + FakeGame.ObjectLayout.Class).Unwrap();
    }

    private UnrealClass Find(string name)
    {
        return _game.FindClass(name).Unwrap();
    }
}
