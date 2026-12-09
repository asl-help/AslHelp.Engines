using AslHelp.Engines.Profiles;
using AslHelp.Memory;
using NUnit.Framework;
using System;

namespace AslHelp.Engines.Unreal.Tests;

public sealed class UnrealTargetEdgeTests
{
    private const string ShippingName = "Player-Win64-Shipping.exe";

    // A release version with its own patch still takes the patch of matching numbers.
    [Test]
    public void FromFileVersion_ReleaseVersionWithAPatch_TakesThePatchOfTheNumbers()
    {
        Assert.That(FromFileVersion("++UE4+Release-4.27.2-CL-1", new Version(4, 27, 2, 0)).Version.Text, Is.EqualTo("4.27.2"));
    }

    // Release- without a version of major 4 or 5 after it falls back to the numbers.
    [TestCase("++UE4+Release-")]
    [TestCase("++UE4+Release-CL-1")]
    [TestCase("++UE3+Release-3.5-CL-1")]
    public void FromFileVersion_ReleaseMarkerWithoutAnEngineVersion_ReadsTheNumbers(string text)
    {
        Assert.That(FromFileVersion(text, new Version(4, 19, 2, 0)).Version.Text, Is.EqualTo("4.19.2"));
    }

    // Numbers outside major 4 or 5 that aren't 1.0.<build>.0 are the game's own version, so the file doesn't have an engine stamp.
    [TestCase(1, 0, 0, 0)]
    [TestCase(1, 0, 5, 1)]
    [TestCase(2, 1, 0, 0)]
    [TestCase(3, 9, 9, 9)]
    [TestCase(6, 0, 0, 0)]
    [TestCase(2023, 1, 0, 0)]
    public void FromFileVersion_GameNumbersOfAnotherMajor_FailsWithTheOverrideHint(int major, int minor, int build, int revision)
    {
        var fileVersion = new ModuleFileVersion("1.0", new Version(major, minor, build, revision));

        Assert.That(
            UnrealTarget.FromFileVersion(fileVersion, ShippingName, MemoryLayouts.X64, null, null).UnwrapErr().Message,
            Is.EqualTo($"{ShippingName} doesn't have an engine version stamp. Pass the version, like 4.27.2."));
    }

    // An empty passed version isn't a version and fails with the text.
    [Test]
    public void FromFileVersion_EmptyVersionOverride_FailsWithTheText()
    {
        Assert.That(
            UnrealTarget.FromFileVersion(null, ShippingName, MemoryLayouts.X64, "", null).UnwrapErr().Message,
            Is.EqualTo("'' isn't an Unreal Engine version, like 4.27.2 or 3.8225."));
    }

    // A full path as the module name still builds the key from the file name.
    [Test]
    public void FromFileVersion_ModuleNameWithFolders_BuildsTheKeyFromTheFileName()
    {
        string moduleName = @"C:\Games\Shipping-Win64\Player-Win64-DebugGame.exe";

        var target = UnrealTarget.FromFileVersion(
            new ModuleFileVersion(null, new Version(4, 19, 2, 0)),
            moduleName,
            MemoryLayouts.X64,
            null,
            null).Unwrap();

        Assert.That(target.Key, Is.EqualTo("win-x64-development"));
    }

    // A configuration in the middle of the name isn't the configuration of the build.
    [TestCase("Debug-Win64-Shipping.exe")]
    [TestCase("Player-Debug.dll.exe")]
    public void FromFileVersion_DebugNotAtTheEnd_IsShipping(string moduleName)
    {
        var target = UnrealTarget.FromFileVersion(
            new ModuleFileVersion(null, new Version(4, 19, 2, 0)),
            moduleName,
            MemoryLayouts.X64,
            null,
            null).Unwrap();

        Assert.That(target.Key, Is.EqualTo("win-x64-shipping"));
    }

    // A passed shipping configuration wins over a development name.
    [Test]
    public void FromFileVersion_ShippingOverrideOnDevelopmentName_IsShipping()
    {
        var target = UnrealTarget.FromFileVersion(
            new ModuleFileVersion(null, new Version(4, 19, 2, 0)),
            "Player-Win64-DebugGame.exe",
            MemoryLayouts.X64,
            null,
            UnrealConfiguration.Shipping).Unwrap();

        Assert.That(target.Key, Is.EqualTo("win-x64-shipping"));
    }

    // Detection of the 4.19.2 player's stamp picks the 4.18.3 group of the shipped documents, which lists 4.19.2.
    [Test]
    public void FromFileVersion_Version4192ThroughShippedCatalog_PicksAListedDocument()
    {
        var target = FromFileVersion(null, new Version(4, 19, 2, 0));

        var selection = UnrealProfile.CreateCatalog().Select(target).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Source, Is.EqualTo("Profiles/unreal4-4.18.3-win-x64-shipping.json"));
        }
    }

    // Text without an ASCII digit (Arabic-Indic and fullwidth digits aren't ASCII) or with a number past int.MaxValue doesn't read.
    [TestCase("")]
    [TestCase("BETA")]
    [TestCase("4.2147483648")]
    [TestCase("٤.٢٧")]
    [TestCase("４.２")]
    public void ParseVersion_TextWithoutAUsableNumber_ReturnsNull(string text)
    {
        Assert.That(UnrealTarget.ParseVersion(text), Is.Null);
    }

    // int.MaxValue is the largest number that reads.
    [Test]
    public void ParseVersion_NumberAtIntMax_Reads()
    {
        Assert.That(UnrealTarget.ParseVersion("2147483647")!.Parts, Is.EqualTo([int.MaxValue]));
    }

    // Leading zeros, other separators and text around the numbers don't change the version, so UE-4.27-2-hotfix equals 4.27.2.
    [TestCase("4-27-2")]
    [TestCase("UE-4.27-2-hotfix")]
    [TestCase("4.027.002")]
    public void ParseVersion_LeadingZerosAndOtherSeparators_AreEqual(string text)
    {
        var version = UnrealTarget.ParseVersion(text)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(version, Is.EqualTo(UnrealTarget.ParseVersion("4.27.2")));
            Assert.That(version.Text, Is.EqualTo(text));
        }
    }

    private static ProfileTarget FromFileVersion(string? text, Version numbers)
    {
        return UnrealTarget.FromFileVersion(new ModuleFileVersion(text, numbers), ShippingName, MemoryLayouts.X64, null, null).Unwrap();
    }
}
