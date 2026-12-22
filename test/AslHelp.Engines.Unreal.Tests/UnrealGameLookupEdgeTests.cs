using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Linq;
using static AslHelp.Engines.Unreal.Tests.JsonEdits;

namespace AslHelp.Engines.Unreal.Tests;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UnrealGameLookupEdgeTests(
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

    // A count of 6 ends the array after /Script/Engine, so the list leaves out /Script/Fixture in slot 6.
    [Test]
    public void GetPackages_ArrayShrankPastAPackage_LeavesItOut()
    {
        _ = _game.GetPackages().Unwrap();
        _fakeGame.WriteObjectCount(6);

        var packages = _game.GetPackages().Unwrap();

        Assert.That(packages.Select(static package => (package.Name, package.Address != Address.Zero)), Is.EqualTo([
            ("/Script/CoreUObject", true),
            ("/Script/Engine", true),
        ]));
    }

    // A count of 9 ends the array after FixtureGameMode, so the list leaves out the classes after it.
    [Test]
    public void GetClasses_ArrayShrankPastClasses_LeavesThemOut()
    {
        var package = _game.FindPackage("/Script/Fixture").Unwrap();
        _ = package.GetClasses().Unwrap();
        _fakeGame.WriteObjectCount(9);

        Assert.That(package.GetClasses().Unwrap().Select(static klass => klass.Name), Is.EqualTo(["FixtureGameMode"]));
    }

    // A package with an outer object is a group inside another package, so neither the list nor the lookup has it.
    [Test]
    public void GetPackages_PackageWithAnOuter_LeavesItOut()
    {
        var fixture = _game.FindPackage("/Script/Fixture").Unwrap();
        var group = _fakeGame.CreateObject("/Script/Late", _fakeGame.PackageClass);
        _fakeGame.Memory.WritePointer(group + FakeGame.ObjectLayout.Outer, fixture.Address);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_game.GetPackages().Unwrap().Select(static package => package.Name), Has.None.EqualTo("/Script/Late"));
            Assert.That(_game.FindPackage("/Script/Late").UnwrapErr().Message, Is.EqualTo("Package /Script/Late isn't loaded."));
        }
    }

    // An empty name doesn't match any package and fails like any other miss.
    [Test]
    public void FindPackage_EmptyName_FailsAsNotLoaded()
    {
        Assert.That(_game.FindPackage("").UnwrapErr().Message, Is.EqualTo("Package  isn't loaded."));
    }

    // /SCRIPT/FIXTURE loads after /Script/Fixture, so each path finds its own package and a third spelling finds neither.
    [Test]
    public void FindPackage_TwoPackagesThatDifferByCase_ReturnsTheExactOne()
    {
        var kept = _game.FindPackage("/Script/Fixture").Unwrap();
        var upper = _fakeGame.CreateObject("/SCRIPT/FIXTURE", _fakeGame.PackageClass);

        var found = _game.FindPackage("/SCRIPT/FIXTURE").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((found.Address, found.Name), Is.EqualTo((upper, "/SCRIPT/FIXTURE")));
            Assert.That(_game.FindPackage("/Script/Fixture").Unwrap(), Is.SameAs(kept));
            Assert.That(_game.FindPackage("/script/fixture").UnwrapErr().Message, Is.EqualTo("Package /script/fixture isn't loaded."));
        }
    }

    // The old path fails once a package whose path only differs in case takes the address of /Script/Fixture.
    [Test]
    public void FindPackage_KeptPackageReplacedByOneInOtherCase_FindsOnlyTheNewPath()
    {
        var package = _game.FindPackage("/Script/Fixture").Unwrap().Address;

        _fakeGame.WriteName(package, "/SCRIPT/FIXTURE");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_game.FindPackage("/Script/Fixture").UnwrapErr().Message, Is.EqualTo("Package /Script/Fixture isn't loaded."));
            Assert.That(_game.FindPackage("/SCRIPT/FIXTURE").Unwrap().Address, Is.EqualTo(package));
        }
    }

    // Looks up /SCRIPT/FIXTURE before the old path, after a package with that path took the address of /Script/Fixture.
    [Test]
    public void FindPackage_KeptPackageReplacedAndTheNewPathLookedUpFirst_FindsOnlyTheNewPath()
    {
        var package = _game.FindPackage("/Script/Fixture").Unwrap().Address;

        _fakeGame.WriteName(package, "/SCRIPT/FIXTURE");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_game.FindPackage("/SCRIPT/FIXTURE").Unwrap().Address, Is.EqualTo(package));
            Assert.That(_game.FindPackage("/Script/Fixture").UnwrapErr().Message, Is.EqualTo("Package /Script/Fixture isn't loaded."));
        }
    }

    // The game frees the first of 2 packages called /Script/Fixture, so the path finds the second and not /SCRIPT/FIXTURE in front of it.
    [Test]
    public void FindPackage_FirstOfTwoWithThePathFreed_ReturnsTheExactSecond()
    {
        _ = _fakeGame.CreateObject("/SCRIPT/FIXTURE", _fakeGame.PackageClass);
        var first = _game.FindPackage("/Script/Fixture").Unwrap().Address;
        var second = _fakeGame.CreateObject("/Script/Fixture", _fakeGame.PackageClass);
        _ = _game.GetPackages().Unwrap();

        _fakeGame.FreeObject(first);
        _ = _game.GetPackages().Unwrap();

        Assert.That(_game.FindPackage("/Script/Fixture").Unwrap().Address, Is.EqualTo(second));
    }

    // The game frees FixtureData and keeps FIXTUREDATA, so the freed name fails and doesn't find the class in another case.
    [Test]
    public void FindClass_OneOfTwoClassesThatDifferByCaseFreed_FindsOnlyTheOther()
    {
        var upper = _fakeGame.CreateClass("FIXTUREDATA", Address.Zero);
        _ = _game.FindClass("FixtureData").Unwrap();

        _fakeGame.FreeObject(_fakeGame.FixtureDataClass);
        _ = _game.FindClass("Missing");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_game.FindClass("FixtureData").UnwrapErr().Message, Is.EqualTo("Can't find a loaded class called FixtureData."));
            Assert.That(_game.FindClass("FIXTUREDATA").Unwrap().Address, Is.EqualTo(upper));
        }
    }

    // A lookup of FixtureData finds the first of 2 classes with that name and then the second, although FIXTUREDATA is in front of both.
    [Test]
    public void FindClass_OtherCaseInFrontOfTwoExactClasses_ReturnsTheExactOnes()
    {
        _fakeGame.WriteName(_fakeGame.FixtureDataClass, "FIXTUREDATA");
        var first = _fakeGame.CreateClass("FixtureData", Address.Zero);
        var second = _fakeGame.CreateClass("FixtureData", Address.Zero);
        var before = _game.FindClass("FixtureData").Unwrap().Address;

        _fakeGame.FreeObject(first);
        _ = _game.FindClass("Missing");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo(first));
            Assert.That(_game.FindClass("FixtureData").Unwrap().Address, Is.EqualTo(second));
        }
    }

    // A package can have 2 classes whose names only differ in case, so it lists both and each name finds its own class.
    [Test]
    public void FindClassOfPackage_TwoClassesThatDifferByCase_ReturnsTheExactOne()
    {
        var upper = _fakeGame.CreateClass("FIXTUREDATA", Address.Zero);
        var package = _game.FindPackage("/Script/Fixture").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                package.GetClasses().Unwrap().Select(static klass => klass.Name),
                Does.Contain("FixtureData").And.Contain("FIXTUREDATA"));
            Assert.That(package.FindClass("FIXTUREDATA").Unwrap().Address, Is.EqualTo(upper));
            Assert.That(package.FindClass("FixtureData").Unwrap().Address, Is.EqualTo(_fakeGame.FixtureDataClass));
        }
    }

    // A derived class declares both HP and Hp, so its Hp hides Hp of FixtureData and its HP doesn't.
    [Test]
    public void FindProperty_DerivedClassDeclaresBothSpellings_ReturnsTheMostDerivedExactOne()
    {
        _fakeGame.CreateClass("FIXTUREDATA", _fakeGame.FixtureDataClass, "HP", "Hp");
        var klass = _game.FindClass("FIXTUREDATA").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(klass.FindProperty("HP").Unwrap().Offset, Is.EqualTo(0x80));
            Assert.That(klass.FindProperty("Hp").Unwrap().Offset, Is.EqualTo(0x84));
        }
    }

    // An object pointer that doesn't read only hides its own slot, so the class in a later slot still shows up.
    [Test]
    public void FindClass_EarlierObjectSlotUnreadable_StillFindsTheClass()
    {
        _fakeGame.FailObjectSlot(0);

        Assert.That(_game.FindClass("FixtureData").Unwrap().Address, Is.EqualTo(_fakeGame.FixtureDataClass));
    }

    // A search drops the class of a slot that stopped reading, so a later lookup fails with the search and doesn't return the kept class.
    [Test]
    public void FindClass_SlotOfKeptClassUnreadable_FailsWithTheSearch()
    {
        _ = _game.FindClass("FixtureData").Unwrap();
        _fakeGame.FailObjectSlotOf(_fakeGame.FixtureDataClass);
        _ = _game.FindClass("Missing");

        Assert.That(
            _game.FindClass("FixtureData").UnwrapErr().Message,
            Does.StartWith("Can't search the object array for the class FixtureData."));
    }

    // A failed lookup in another case doesn't replace the kept class, so the exact name still returns the same instance.
    [Test]
    public void FindClass_NameInOtherCaseBetweenExactLookups_KeepsTheInstance()
    {
        var first = _game.FindClass("FixtureData").Unwrap();
        var other = _game.FindClass("FIXTUREDATA");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(other.UnwrapErr().Message, Is.EqualTo("Can't find a loaded class called FIXTUREDATA."));
            Assert.That(_game.FindClass("FixtureData").Unwrap(), Is.SameAs(first));
        }
    }

    // The class of a subsystem is case-sensitive like FindClass, so a lowercase name fails the read with the class lookup.
    [Test]
    public void FindSubsystem_NameInOtherCase_FailsWithTheClassLookup()
    {
        _fakeGame.WriteSubsystemMap((_fakeGame.SubsystemClass, _fakeGame.Subsystem));

        var value = SubsystemGame().FindSubsystem("fixturesubsystem").Unwrap().Member("SubsystemValue");

        Assert.That(value.Read<int>().UnwrapErr().Message, Does.EndWith("Can't find a loaded class called fixturesubsystem."));
    }

    // Each name finds the object of its own class in the map, because FixtureData and FIXTUREDATA are 2 classes.
    [Test]
    public void FindSubsystem_TwoClassesThatDifferByCase_ReadsTheExactOne()
    {
        _fakeGame.WriteName(_fakeGame.SubsystemClass, "FIXTUREDATA");
        _fakeGame.WriteSubsystemMap(
            (_fakeGame.SubsystemClass, _fakeGame.Subsystem),
            (_fakeGame.FixtureDataClass, _fakeGame.Data));
        var game = SubsystemGame();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(game.FindSubsystem("FixtureData").Unwrap().Read<Address>().Unwrap(), Is.EqualTo(_fakeGame.Data));
            Assert.That(game.FindSubsystem("FIXTUREDATA").Unwrap().Read<Address>().Unwrap(), Is.EqualTo(_fakeGame.Subsystem));
        }
    }

    // The first FixtureData class got another name, so the name finds the second class with that name.
    [Test]
    public void FindClass_FirstOfTwoClassesWithOneNameRenamed_ReturnsTheSecond()
    {
        var metaclass = _game.FindClass("Class").Unwrap().Address;
        var second = _fakeGame.CreateObject("FixtureData", metaclass);
        var first = _game.FindClass("FixtureData").Unwrap().Address;

        _fakeGame.WriteName(_fakeGame.FixtureDataClass, "/Script/Late");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(_fakeGame.FixtureDataClass));
            Assert.That(_game.FindClass("FixtureData").Unwrap().Address, Is.EqualTo(second));
        }
    }

    // A class that loads after a listing derives from GameModeBase, so the next listing has it.
    [Test]
    public void GetDerivedClasses_ClassLoadedAfterACall_ShowsUpInTheNextCall()
    {
        var gameModeBase = _game.FindClass("GameModeBase").Unwrap();
        _ = gameModeBase.GetDerivedClasses().Unwrap();

        var late = _fakeGame.CreateObject("GameMode", _game.FindClass("Class").Unwrap().Address);
        _fakeGame.Memory.WritePointer(late + FakeGame.SuperStructOffset, _fakeGame.GameModeBaseClass);

        Assert.That(
            gameModeBase.GetDerivedClasses().Unwrap().Select(static klass => klass.Name),
            Is.EqualTo(["FixtureGameMode", "OtherGameMode", "GameMode"]));
    }

    // An array whose items don't read fails with the read, so a broken array doesn't look like a class without objects.
    [Test]
    public void GetInstances_ArrayThatDoesNotRead_FailsWithTheRead()
    {
        var klass = _game.FindClass("FixtureSubsystem").Unwrap();
        _fakeGame.WriteObjectCount(1000);

        Assert.That(klass.GetInstances().UnwrapErr().Message, Does.StartWith("Can't read "));
    }

    // Of 2 live subsystems of 1 class, the lookup finds the one in the map of the game instance, not the first in array order.
    [Test]
    public void FindSubsystem_TwoLiveObjects_ReadsTheOneInTheMap()
    {
        _fakeGame.AddObject(_fakeGame.Subsystem);
        var other = _fakeGame.CreateObject("FixtureSubsystem", _fakeGame.SubsystemClass);
        _fakeGame.Memory.WriteInt32(other + FakeGame.SubsystemValueOffset, 17);
        _fakeGame.WriteSubsystemMap((_fakeGame.SubsystemClass, other));

        var value = SubsystemGame().FindSubsystem("FixtureSubsystem").Unwrap().Member("SubsystemValue");

        Assert.That(value.Read<int>().Unwrap(), Is.EqualTo(17));
    }

    // The pairs of the map don't read, so the read fails with that read and not with a missing subsystem.
    [Test]
    public void FindSubsystem_PairsUnreadable_FailsWithTheRead()
    {
        _fakeGame.WriteSubsystemMap((_fakeGame.SubsystemClass, _fakeGame.Subsystem));
        _fakeGame.FailSubsystemPairs();

        var value = SubsystemGame().FindSubsystem("FixtureSubsystem").Unwrap().Member("SubsystemValue");

        Assert.That(value.Read<int>().UnwrapErr().Message, Does.Contain("Can't read SubsystemMap of the object at"));
    }

    // A class that isn't loaded fails the read with the class lookup and not with a missing object.
    [Test]
    public void FindSubsystem_ClassNotLoaded_FailsWithTheClassLookup()
    {
        var value = SubsystemGame().FindSubsystem("Missing").Unwrap().Member("SubsystemValue");

        Assert.That(value.Read<int>().UnwrapErr().Message, Does.EndWith("Can't find a loaded class called Missing."));
    }

    // A null class name is a programmer error and throws on every profile.
    [Test]
    public void FindSubsystem_NullName_Throws()
    {
        Assert.That(() => SubsystemGame().FindSubsystem(null!), Throws.TypeOf<ArgumentNullException>());
    }

    // Attaches with a document of 4.22 or later, which has the subsystem map.
    private UnrealGame SubsystemGame()
    {
        return _fakeGame.Attach(FakeGame.SubsystemDocument(shape));
    }
}
