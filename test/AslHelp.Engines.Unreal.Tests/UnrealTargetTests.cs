using AslHelp.Engines.Profiles;
using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Tests;

public sealed class UnrealTargetTests
{
    private const string ShippingName = "Player-Win64-Shipping.exe";

    // The fixture players stamp the engine version only in the numbers, with an empty text.
    [Test]
    public void FromFileVersion_NumbersOfUnreal4_ReadsMajorMinorPatch()
    {
        var target = FromFileVersion(null, new Version(4, 24, 3, 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.Engine, Is.EqualTo(UnrealTarget.Unreal4));
            Assert.That(target.Version.Text, Is.EqualTo("4.24.3"));
            Assert.That(target.Key, Is.EqualTo("win-x64-shipping"));
        }
    }

    // A release version that matches the numbers keeps the patch of the numbers.
    [Test]
    public void FromFileVersion_ReleaseVersionAndMatchingNumbers_AddsThePatch()
    {
        Assert.That(FromFileVersion("++UE5+Release-5.8-CL-58902052", new Version(5, 8, 4, 0)).Version.Text, Is.EqualTo("5.8.4"));
    }

    // A game can stamp its own numbers, so a release version that doesn't match them wins and the patch stays unknown.
    [Test]
    public void FromFileVersion_ReleaseVersionAndOtherNumbers_KeepsTheReleaseVersion()
    {
        var target = FromFileVersion("++UE4+Release-4.27-CL-1", new Version(1, 3, 0, 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.Engine, Is.EqualTo(UnrealTarget.Unreal4));
            Assert.That(target.Version.Text, Is.EqualTo("4.27"));
        }
    }

    // UDK and the games on a licensed Unreal Engine 3 stamp 1.0, the engine build and 0, which reads as 3 and the build.
    [TestCase(7258, "UDK.exe")]
    [TestCase(12791, "UDK.exe")]
    [TestCase(8225, "Game.exe")]
    public void FromFileVersion_Unreal3Numbers_ReadsAs3AndTheBuild(int build, string moduleName)
    {
        var target = FromFileVersion($"1, 0, {build}, 0", new Version(1, 0, build, 0), moduleName, MemoryLayouts.X86);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.Engine, Is.EqualTo(UnrealTarget.Unreal3));
            Assert.That(target.Version.Text, Is.EqualTo($"3.{build}"));
            Assert.That(target.Version.Parts, Is.EqualTo([3, build]));
            Assert.That(target.Key, Is.EqualTo("win-x86-shipping"));
        }
    }

    // Before 4.8 the players don't stamp anything, so detection fails with the module and the hint to pass the version.
    [Test]
    public void FromFileVersion_NoStamp_FailsWithTheModuleAndTheOverrideHint()
    {
        Assert.That(
            UnrealTarget.FromFileVersion(FileVersion(null, new Version(0, 0, 0, 0)), ShippingName, MemoryLayouts.X64, null, null).UnwrapErr().Message,
            Is.EqualTo($"{ShippingName} doesn't have an engine version stamp. Pass the version, like 4.27.2."));
    }

    // A passed version wins over the stamp and picks the engine by its form, also for a file without a stamp.
    [TestCase("4.27.2", UnrealTarget.Unreal4)]
    [TestCase("3.8225", UnrealTarget.Unreal3)]
    public void FromFileVersion_VersionOverride_WinsOverTheStamp(string version, string engine)
    {
        var stamped = UnrealTarget.FromFileVersion(
            FileVersion("5.8.4", new Version(5, 8, 4, 0)),
            ShippingName,
            MemoryLayouts.X64,
            version,
            null).Unwrap();
        var unstamped = UnrealTarget.FromFileVersion(null, ShippingName, MemoryLayouts.X64, version, null).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((stamped.Engine, stamped.Version.Text), Is.EqualTo((engine, version)));
            Assert.That((unstamped.Engine, unstamped.Version.Text), Is.EqualTo((engine, version)));
        }
    }

    // A passed version that isn't an Unreal Engine version fails with the text. A version needs a minor, because the pick compares minors.
    // A UDK release isn't a version, because Unreal Engine 3 versions are 3 and the engine build.
    [TestCase("beta")]
    [TestCase("3")]
    [TestCase("4")]
    [TestCase("2010")]
    [TestCase("2.5")]
    [TestCase("2010-09")]
    [TestCase("2013-02-BETA2")]
    public void FromFileVersion_VersionOverrideThatIsNotAnEngineVersion_FailsWithTheText(string version)
    {
        Assert.That(
            UnrealTarget.FromFileVersion(null, ShippingName, MemoryLayouts.X64, version, null).UnwrapErr().Message,
            Is.EqualTo($"'{version}' isn't an Unreal Engine version, like 4.27.2 or 3.8225."));
    }

    // A name that ends with -Debug or -DebugGame is development and any other name is shipping unless the caller passes a configuration.
    [TestCaseSource(nameof(KeyCases))]
    public void FromFileVersion_LayoutAndName_BuildsTheKey(MemoryLayout memoryLayout, string moduleName, string key)
    {
        var target = UnrealTarget.FromFileVersion(FileVersion(null, new Version(4, 19, 2, 0)), moduleName, memoryLayout, null, null).Unwrap();

        Assert.That(target.Key, Is.EqualTo(key));
    }

    // FromFileVersion looks up the layout too, so a layout without documents fails there even with a stamp of Unreal Engine 4.
    [TestCaseSource(nameof(UnknownLayouts))]
    public void FromFileVersion_LayoutWithoutDocuments_FailsWithoutAKey(MemoryLayout memoryLayout)
    {
        Assert.That(
            UnrealTarget.FromFileVersion(FileVersion(null, new Version(4, 19, 2, 0)), ShippingName, memoryLayout, null, null).UnwrapErr().Message,
            Is.EqualTo("The memory layout doesn't have a built-in profile. Pass a profile to UnrealGame.Attach."));
    }

    // A passed configuration wins over the name.
    [Test]
    public void FromFileVersion_ConfigurationOverride_WinsOverTheName()
    {
        var target = UnrealTarget.FromFileVersion(
            FileVersion(null, new Version(4, 19, 2, 0)),
            ShippingName,
            MemoryLayouts.X64,
            null,
            UnrealConfiguration.Development).Unwrap();

        Assert.That(target.Key, Is.EqualTo("win-x64-development"));
    }

    // Detect reads the file version of the module, so a module without a path fails with the module name.
    [Test]
    public void Detect_ModuleWithoutAPath_FailsWithTheModuleName()
    {
        MemoryModule module = new(ShippingName, null, new MemoryRange(new Address(0x1000), 0x1000));

        Assert.That(
            UnrealTarget.Detect(new FakeMemory { Layout = MemoryLayouts.X64 }, module).UnwrapErr().Message,
            Is.EqualTo($"The path of module '{ShippingName}' isn't known, so its file can't be read."));
    }

    // A passed version doesn't need the stamp, so a module without a path still gets a target with the layout of the memory.
    [TestCaseSource(nameof(DetectKeyCases))]
    public void Detect_VersionOverride_SkipsTheStamp(MemoryLayout memoryLayout, string key)
    {
        MemoryModule module = new(ShippingName, null, new MemoryRange(new Address(0x1000), 0x1000));

        var target = UnrealTarget.Detect(new FakeMemory { Layout = memoryLayout }, module, "4.19.2").Unwrap();

        Assert.That(target, Is.EqualTo(new ProfileTarget(UnrealTarget.Unreal4, UnrealTarget.ParseVersion("4.19.2")!, key)));
    }

    // The shipped documents only cover the x64 and x86 entries of MemoryLayouts, so any other layout fails, even with the same pointer size.
    [TestCaseSource(nameof(UnknownLayouts))]
    public void Detect_LayoutWithoutDocuments_FailsWithoutAKey(MemoryLayout memoryLayout)
    {
        MemoryModule module = new(ShippingName, null, new MemoryRange(new Address(0x1000), 0x1000));

        Assert.That(
            UnrealTarget.Detect(new FakeMemory { Layout = memoryLayout }, module, "4.19.2").UnwrapErr().Message,
            Is.EqualTo("The memory layout doesn't have a built-in profile. Pass a profile to UnrealGame.Attach."));
    }

    // Detect checks the layout before it reads the file, so a game without a built-in profile doesn't fail first on a missing stamp.
    [Test]
    public void Detect_LayoutWithoutDocumentsAndModuleWithoutAPath_FailsOnTheLayout()
    {
        MemoryModule module = new(ShippingName, null, new MemoryRange(new Address(0x1000), 0x1000));

        Assert.That(
            UnrealTarget.Detect(new FakeMemory { Layout = MemoryLayouts.Arm64 }, module).UnwrapErr().Message,
            Is.EqualTo("The memory layout doesn't have a built-in profile. Pass a profile to UnrealGame.Attach."));
    }

    // Every run of digits is 1 part, so dots and dashes both split and the text stays as written.
    [TestCase("4.19.2", new[] { 4, 19, 2 })]
    [TestCase("3.8225", new[] { 3, 8225 })]
    [TestCase("5.8", new[] { 5, 8 })]
    public void ParseVersion_DottedAndDashedText_ReadsTheParts(string text, int[] parts)
    {
        var version = UnrealTarget.ParseVersion(text)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(version.Parts, Is.EqualTo(parts));
            Assert.That(version.Text, Is.EqualTo(text));
        }
    }

    private static IEnumerable<TestCaseData> DetectKeyCases()
    {
        yield return new TestCaseData(MemoryLayouts.X64, "win-x64-shipping").SetArgDisplayNames("X64");
        yield return new TestCaseData(MemoryLayouts.X86, "win-x86-shipping").SetArgDisplayNames("X86");
    }

    private static ModuleFileVersion FileVersion(string? text, Version numbers)
    {
        return new ModuleFileVersion(text, numbers);
    }

    private static ProfileTarget FromFileVersion(string? text, Version numbers, string moduleName = ShippingName, MemoryLayout? memoryLayout = null)
    {
        return UnrealTarget.FromFileVersion(FileVersion(text, numbers), moduleName, memoryLayout ?? MemoryLayouts.X64, null, null).Unwrap();
    }

    private static IEnumerable<TestCaseData> KeyCases()
    {
        yield return new TestCaseData(MemoryLayouts.X64, "Player-Win64-Shipping.exe", "win-x64-shipping");
        yield return new TestCaseData(MemoryLayouts.X86, "Player.exe", "win-x86-shipping");
        yield return new TestCaseData(MemoryLayouts.X64, "Player-Win64-DebugGame.exe", "win-x64-development");
        yield return new TestCaseData(MemoryLayouts.X64, "Player-Win64-Debug.exe", "win-x64-development");
        yield return new TestCaseData(MemoryLayouts.X64, "Player-Win64-Test.exe", "win-x64-shipping");
        yield return new TestCaseData(MemoryLayouts.X86, "PLAYER-WIN32-SHIPPING.EXE", "win-x86-shipping");
    }

    private static IEnumerable<TestCaseData> UnknownLayouts()
    {
        yield return new TestCaseData(new MemoryLayout<ulong>(ByteOrder.LittleEndian)).SetArgDisplayNames("Custom8");
        yield return new TestCaseData(new MemoryLayout<uint>(ByteOrder.LittleEndian)).SetArgDisplayNames("Custom4");
        yield return new TestCaseData(MemoryLayouts.Arm).SetArgDisplayNames("Arm");
        yield return new TestCaseData(MemoryLayouts.Arm64).SetArgDisplayNames("Arm64");
    }
}
