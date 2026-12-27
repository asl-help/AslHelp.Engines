using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal.Structs;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using static AslHelp.Engines.Unreal.Tests.JsonEdits;

namespace AslHelp.Engines.Unreal.Tests;

public sealed class UnrealProfileCatalogTests
{
    // Every shipped document maps, 57 for Unreal Engine 4 and 5 and 4 for UDK, each from the Profiles folder of the assembly.
    [Test]
    public void CreateCatalog_ShippedDocuments_LoadsAll61ThroughTheirMapper()
    {
        // Create the catalog, which maps every shipped document and throws when 1 of them doesn't map.
        var clock = Stopwatch.StartNew();
        _ = UnrealProfile.CreateCatalog();
        TestContext.Out.WriteLine($"catalog: {clock.ElapsedMilliseconds} ms");

        var engines = ShippedDocuments().Select(static document => HeaderOf(document.Text).Engine).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engines.Count(static engine => engine == UnrealTarget.Unreal4), Is.EqualTo(57));
            Assert.That(engines.Count(static engine => engine == UnrealTarget.Unreal3), Is.EqualTo(4));
            Assert.That(ShippedDocuments().Select(static document => document.Name), Has.All.EndWith(".json"));
        }
    }

    // A version listed by 2 documents of 1 key would make the pick depend on the order of the files.
    [Test]
    public void CreateCatalog_ShippedDocuments_ListEachEngineKeyAndVersionOnce()
    {
        var listings = ShippedDocuments()
            .Select(static document => HeaderOf(document.Text))
            .SelectMany(static header => header.Versions.Select(version => (header.Engine, header.Key, UnrealTarget.ParseVersion(version))));

        Assert.That(listings, Is.Unique);
    }

    // FindFunction and Functions fail on a game whose document doesn't have both function offsets.
    [Test]
    public void CreateCatalog_ShippedDocuments_HaveBothFunctionOffsets()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var (name, text) in ShippedDocuments())
            {
                var layout = SingleDocument.Read(text).Unwrap().FunctionLayout;

                Assert.That(layout.TryUnwrapErr(out var error), Is.False, $"{name}: {error?.Message}");
            }
        }
    }

    // The documents check out with CRLF on every machine, so every build ships the same bytes.
    [Test]
    public void CreateCatalog_ShippedDocuments_EmbedCrlfLineEndings()
    {
        foreach (var (name, text) in ShippedDocuments())
        {
            int pairs = text.Split(["\r\n"], StringSplitOptions.None).Length - 1;

            Assert.That((text.Count(static c => c == '\r'), text.Count(static c => c == '\n')), Is.EqualTo((pairs, pairs)), name);
        }
    }

    // The 4.19.2 x64 shipping player uses the group of 4.18.3, which lists 4.19.2.
    [Test]
    public void Select_Shipped4192X64Shipping_TakesTheGroupOf4183()
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("4.19.2", "win-x64-shipping")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo("Profiles/unreal4-4.18.3-win-x64-shipping.json"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // The development player of 5.0.3 has another Func offset than 4.26 and 4.27, but the offset of the shipping player is still the same.
    [TestCase("win-x64-development", "unreal4-5.0.3-win-x64-development", 0xE0)]
    [TestCase("win-x64-shipping", "unreal4-4.26.2-win-x64-shipping", 0xD8)]
    public void Select_Shipped503X64_TakesTheDocumentWithItsFunctionOffsets(string key, string document, int func)
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("5.0.3", key)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo($"Profiles/{document}.json"));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Profile.FunctionLayout.Unwrap(), Is.EqualTo(new FunctionLayout(0xB0, func)));
        }
    }

    // x86 players stop at 4.27, so 5.0.3 on x86 takes the newest x86 document below it.
    [Test]
    public void Select_Shipped503X86_TakesThe4272DocumentWithAWarning()
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("5.0.3", "win-x86-shipping")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("4.27.2"));
            Assert.That(selection.IsExact, Is.False);
        }
    }

    // The documents of 5.8.4 list 5.9.0 too, because both versions have the same offsets.
    [TestCase("win-x64-development")]
    [TestCase("win-x64-shipping")]
    public void Select_Shipped590X64_TakesThe584DocumentWithoutAWarning(string key)
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("5.9.0", key)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo($"Profiles/unreal4-5.8.4-{key}.json"));
            Assert.That(selection.Version.Text, Is.EqualTo("5.9.0"));
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // A version past the newest x64 document takes that document with a warning.
    [Test]
    public void Select_Shipped5100X64_FallsBackTo590WithAWarning()
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("5.10.0", "win-x64-shipping")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("5.9.0"));
            Assert.That(selection.IsExact, Is.False);
            Assert.That(selection.Warning, Is.EqualTo("No profile lists unreal4 5.10.0 win-x64-shipping. Using 5.9.0, the nearest lower version."));
        }
    }

    // A retail game on another patch of a measured minor takes the document of that minor without a warning.
    [Test]
    public void Select_Shipped4191X64Shipping_TakesThe4192DocumentWithoutAWarning()
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("4.19.1", "win-x64-shipping")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("4.19.2"));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // A file stamp of 5.8 without a patch takes the listed 5.8.4 of its minor, so it doesn't come with a warning.
    [Test]
    public void Select_Shipped58X64WithoutAPatch_TakesTheListedPatchWithoutAWarning()
    {
        var selection = UnrealProfile.CreateCatalog().Select(Target("5.8", "win-x64-shipping")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("5.8.4"));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // x64 from 4.0 to 4.7 only has development players, so a shipping key below 4.8 fails with the version and the key.
    [Test]
    public void Select_Shipped451X64Shipping_Fails()
    {
        Assert.That(
            UnrealProfile.CreateCatalog().Select(Target("4.5.1", "win-x64-shipping")).UnwrapErr().Message,
            Is.EqualTo("No profile fits unreal4 4.5.1 win-x64-shipping. Add a profile that lists 4.5.1."));
    }

    // The UDK documents don't have a key, so each fits the key that detection builds for the UDK players of its group.
    // Each lists the engine builds that its releases stamp, like 3.6890 for 2010-07-BETA and 3.7977 for 2011-03-BETA and 2011-03-BETA2.
    [TestCase("3.6890", "unreal3-2010-06-BETA")]
    [TestCase("3.7258", "unreal3-2010-08-BETA")]
    [TestCase("3.7977", "unreal3-2010-08-BETA")]
    [TestCase("3.8364", "unreal3-2011-05-BETA")]
    [TestCase("3.9375", "unreal3-2011-07-BETA")]
    [TestCase("3.12791", "unreal3-2011-07-BETA")]
    public void Select_ShippedUdkBuildX86Shipping_TakesItsDocument(string version, string document)
    {
        var selection = UnrealProfile.CreateCatalog()
            .Select(new ProfileTarget(UnrealTarget.Unreal3, UnrealTarget.ParseVersion(version)!, "win-x86-shipping"))
            .Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo($"Profiles/{document}.json"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A build that no document lists takes the nearest lower build with a warning, between 2 documents, above all of them and between
    // 2 builds of 1 document, where the nearest lower build wins over the newest build of the document.
    [TestCase("3.8225", "unreal3-2010-08-BETA", "3.7977")]
    [TestCase("3.13000", "unreal3-2011-07-BETA", "3.12791")]
    [TestCase("3.7300", "unreal3-2010-08-BETA", "3.7258")]
    public void Select_UnmeasuredUnreal3Build_TakesTheNearestLowerBuild(string version, string document, string listed)
    {
        var selection = UnrealProfile.CreateCatalog()
            .Select(new ProfileTarget(UnrealTarget.Unreal3, UnrealTarget.ParseVersion(version)!, "win-x86-shipping"))
            .Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo($"Profiles/{document}.json"));
            Assert.That(selection.Version.Text, Is.EqualTo(listed));
            Assert.That(selection.IsExact, Is.False);
        }
    }

    // A build below every listed build doesn't take a document, like a version below 4.0.
    [Test]
    public void Select_Unreal3BuildBelowEveryDocument_Fails()
    {
        Assert.That(
            UnrealProfile.CreateCatalog().Select(new ProfileTarget(UnrealTarget.Unreal3, UnrealTarget.ParseVersion("3.6000")!, "win-x86-shipping"))
                .UnwrapErr().Message,
            Is.EqualTo("No profile fits unreal3 3.6000 win-x86-shipping. Add a profile that lists 3.6000."));
    }

    // Every pinned UDK release with a player is in the releases of a shipped document, so a new pin needs a measure run.
    // The build refuses 2009-11-BETA, because that engine needs PhysX.
    [Test]
    public void CreateCatalog_ShippedUdkDocuments_ListEveryPinnedReleaseWithAPlayer()
    {
        using var stream = typeof(UnrealProfileCatalogTests).Assembly.GetManifestResourceStream("unreal3-releases.json")!;
        using var pins = JsonDocument.Parse(stream);

        var pinned = pins.RootElement.EnumerateArray().Select(static row => row.GetProperty("version").GetString()!).Where(static release => release != "2009-11-BETA");
        var listed = ShippedDocuments()
            .Where(static document => HeaderOf(document.Text).Engine == UnrealTarget.Unreal3)
            .SelectMany(static document => ReleasesOf(document.Text));

        Assert.That(listed, Is.EquivalentTo(pinned));
    }

    // A document a consumer adds after the shipped documents wins for the versions it lists.
    [Test]
    public void CreateCatalog_ConsumerDocumentFor4192_WinsOverTheShippedDocument()
    {
        var catalog = UnrealProfile.CreateCatalog();
        string json = Set(Set(FakeGame.Document("uproperty", "indirect", "flat"), "\"win-x64-shipping\"", "key"), """["4.19.2"]""", "versions");
        string path = Path.Combine(Path.GetTempPath(), $"unreal4-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);

        try
        {
            catalog.AddFile(path).Unwrap();
        }
        finally
        {
            File.Delete(path);
        }

        Assert.That(catalog.Select(Target("4.19.2", "win-x64-shipping")).Unwrap().Source, Is.EqualTo(path));
    }

    // A game with a layout outside the table of Detect gets its profile from a consumer document with a key of its own.
    [Test]
    public void Select_ConsumerDocumentWithAnotherKey_TakesTheDocument()
    {
        var catalog = UnrealProfile.CreateCatalog();
        string json = Set(Set(FakeGame.Document("uproperty", "indirect", "flat"), "\"win-arm64-shipping\"", "key"), """["4.19.2"]""", "versions");
        string path = Path.Combine(Path.GetTempPath(), $"unreal4-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);

        try
        {
            catalog.AddFile(path).Unwrap();
        }
        finally
        {
            File.Delete(path);
        }

        Assert.That(catalog.Select(Target("4.19.2", "win-arm64-shipping")).Unwrap().Source, Is.EqualTo(path));
    }

    // Read engine, key and versions from the text of a document, because a profile doesn't keep them.
    private static (string Engine, string? Key, string[] Versions) HeaderOf(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        string? key = root.TryGetProperty("key", out var value) ? value.GetString() : null;
        string[] versions = [.. root.GetProperty("versions").EnumerateArray().Select(static version => version.GetString()!)];

        return (root.GetProperty("engine").GetString()!, key, versions);
    }

    private static string[] ReleasesOf(string text)
    {
        using var document = JsonDocument.Parse(text);

        return [.. document.RootElement.GetProperty("releases").EnumerateArray().Select(static release => release.GetString()!)];
    }

    // Read the documents in the Profiles folder of the assembly with their resource names.
    private static IEnumerable<(string Name, string Text)> ShippedDocuments()
    {
        var assembly = typeof(UnrealProfile).Assembly;

        foreach (string name in assembly.GetManifestResourceNames().Where(static name => name.StartsWith("Profiles/", StringComparison.Ordinal)))
        {
            using StreamReader reader = new(assembly.GetManifestResourceStream(name)!);

            yield return (name, reader.ReadToEnd());
        }
    }

    private static ProfileTarget Target(string version, string key)
    {
        return new ProfileTarget(UnrealTarget.Unreal4, UnrealTarget.ParseVersion(version)!, key);
    }
}
