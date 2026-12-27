using AslHelp.Memory;
using NUnit.Framework;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests;

public sealed class UnrealGameUdkFunctionTests
{
    private FakeUdkGame _fakeGame = null!;
    private UnrealClass _klass = null!;

    [SetUp]
    public void SetUp()
    {
        _fakeGame = new FakeUdkGame();
        _klass = _fakeGame.Attach().FindClass("FixtureGame").Unwrap();
    }

    // GameInfo declares Reset, so the lookup on FixtureGame finds it, but the functions of FixtureGame don't have it.
    [Test]
    public void FindFunction_FunctionOfTheSuperClass_ReturnsItsEntry()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_klass.FindFunction("Reset").Unwrap().Entry.Unwrap(), Is.EqualTo(_fakeGame.ResetEntry));
            Assert.That(_klass.Functions.Unwrap().Select(static function => function.Name), Is.EqualTo(["Timer", "PostBeginPlay"]));
        }
    }

    // PostBeginPlay is an UnrealScript event on the same chain as the property FixtureData.
    [Test]
    public void Entry_ScriptEvent_FailsAsShared()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _klass.FindFunction("PostBeginPlay").Unwrap().Entry.UnwrapErr().Message,
                Is.EqualTo(
                    "Function PostBeginPlay isn't native, so it runs through the shared UObject::ProcessInternal "
                    + "and doesn't have an entry of its own."));
            Assert.That(_klass.FindProperty("FixtureData").IsOk, Is.True);
        }
    }

    // Reset of GameInfo gets the name Timer, so the lookup on each class returns the function of its own.
    [Test]
    public void FindFunction_OverrideInDerivedClass_ReturnsTheMostDerived()
    {
        var super = _fakeGame.Attach().FindClass("GameInfo").Unwrap();
        var reset = _fakeGame.FunctionAddress("Reset");
        var timer = _fakeGame.FunctionAddress("Timer");
        int timerName = _fakeGame.Memory.Read<int>(timer + FakeUdkGame.ObjectLayout.Name).Unwrap();
        _fakeGame.Memory.WriteInt32(reset + FakeUdkGame.ObjectLayout.Name, timerName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_klass.FindFunction("Timer").Unwrap().Address, Is.EqualTo(timer));
            Assert.That(super.FindFunction("Timer").Unwrap().Address, Is.EqualTo(reset));
        }
    }

    // Function names are case-sensitive, so timer fails like a function that no class declares.
    [Test]
    public void FindFunction_NameInOtherCase_FailsWithClassAndName()
    {
        Assert.That(_klass.FindFunction("timer").UnwrapErr().Message, Is.EqualTo("Class FixtureGame doesn't have a function timer."));
    }

    // The message has the function, the address of the failed read and the layout field with its offset.
    [TestCase(FakeUdkGame.FunctionFlagsOffset, "flags", "FunctionFlags")]
    [TestCase(FakeUdkGame.FuncOffset, "entry", "Func")]
    public void FindFunction_MemberUnreadable_FailsWithTheFunctionAndOffset(int offset, string part, string field)
    {
        var function = _fakeGame.FunctionAddress("Timer");
        _fakeGame.Memory.Fail(function + offset);

        Assert.That(
            _klass.FindFunction("Timer").UnwrapErr().Message,
            Does.StartWith($"Can't read the {part} of the function at {function}: reading {function + offset} failed. ")
                .And.EndsWith($" Check FunctionLayout.{field} (0x{offset:X})."));
    }

    // A class pointer of 0 fails both lookups. They read again once the pointer is back.
    [Test]
    public void FindFunction_ClassPointerOfZeroThenGood_ReadsAgain()
    {
        var function = _fakeGame.FunctionAddress("PostBeginPlay");
        var functionClass = _fakeGame.Memory.ReadPointer(function + FakeUdkGame.ObjectLayout.Class).Unwrap();

        _fakeGame.Memory.WritePointer(function + FakeUdkGame.ObjectLayout.Class, Address.Zero);
        string findMessage = _klass.FindFunction("Timer").UnwrapErr().Message;
        string listMessage = _klass.Functions.UnwrapErr().Message;
        _fakeGame.Memory.WritePointer(function + FakeUdkGame.ObjectLayout.Class, functionClass);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                findMessage,
                Is.EqualTo($"The class pointer of field 2 of the struct at {_klass.Address} is 0. Check ObjectLayout.Class (0x34)."));
            Assert.That(listMessage, Is.EqualTo(findMessage));
            Assert.That(_klass.FindFunction("PostBeginPlay").Unwrap().Address, Is.EqualTo(function));
            Assert.That(_klass.Functions.Unwrap(), Has.Count.EqualTo(2));
        }
    }

    // A document of an older measure run doesn't have UFunction, so only the functions fail, with each offset that the document needs.
    [Test]
    public void FindFunction_ProfileWithoutFunctionMembers_FailsNamingThem()
    {
        const string Missing = "Can't read functions: the profile doesn't have offsets.UFunction.FunctionFlags, offsets.UFunction.Func.";

        string document = JsonEdits.Remove(FakeUdkGame.Document, "offsets", "UFunction");
        var game = UnrealGame.Attach(_fakeGame.Memory, _fakeGame.Module, SingleDocument.Read(document).Unwrap()).Unwrap();
        var klass = game.FindClass("FixtureGame").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.FindFunction("Timer").UnwrapErr().Message, Is.EqualTo(Missing));
            Assert.That(klass.Functions.UnwrapErr().Message, Is.EqualTo(Missing));
            Assert.That(klass.FindProperty("FixtureData").IsOk, Is.True);
        }
    }

    // World declares only a property, so its list is empty instead of a failure.
    [Test]
    public void Functions_ClassWithoutFunctions_IsEmpty()
    {
        Assert.That(_fakeGame.Attach().FindClass("World").Unwrap().Functions.Unwrap(), Is.Empty);
    }

    // Func is right behind the 4-byte flags, so an 8-byte read of the flags takes the code pointer in too.
    [TestCase(0u, 0xFFFF_FFFFu, false)]
    [TestCase(0x400u, 0xFFFF_FFFFu, true)]
    [TestCase(0xFFFF_FBFFu, 0xFFFF_FFFFu, false)]
    [TestCase(0xFFFF_FFFFu, 0xFFFF_FBFFu, true)]
    public void IsNative_FlagsNextToFunc_ReadsOnlyTheNativeBit(uint flags, uint func, bool isNative)
    {
        var timer = _fakeGame.FunctionAddress("Timer");
        _fakeGame.Memory.Write(timer + FakeUdkGame.FunctionFlagsOffset, flags);
        _fakeGame.Memory.Write(timer + FakeUdkGame.FuncOffset, func);
        var function = _klass.FindFunction("Timer").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.IsNative, Is.EqualTo(isNative));
            Assert.That(function.Entry.IsOk, Is.EqualTo(isNative));
            Assert.That(function.Entry.UnwrapOr(Address.Zero), Is.EqualTo(new Address(isNative ? func : 0)));
        }
    }
}
