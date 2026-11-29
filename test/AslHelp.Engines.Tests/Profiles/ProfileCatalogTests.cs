using AslHelp.Engines.Profiles;
using NUnit.Framework;
using static AslHelp.Engines.Tests.Profiles.FakeProfile;

namespace AslHelp.Engines.Tests.Profiles;

public sealed class ProfileCatalogTests
{
    private const string Key = "x64";

    private DocumentFiles _files = null!;
    private string[] _paths = [];

    [SetUp]
    public void SetUp()
    {
        _files = new DocumentFiles();
    }

    [TearDown]
    public void TearDown()
    {
        _files.Dispose();
    }

    // A version in the middle of a list picks that document without a warning.
    [Test]
    public void Select_ListedVersion_TakesTheDocumentExactly()
    {
        var catalog = Catalog(Document(Key, "1.0.0"), Document(Key, "2.0.0", "2.1.0", "2.2.0"));

        var selection = catalog.Select(Target("2.1.0")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[1]));
            Assert.That(selection.Version.Text, Is.EqualTo("2.1.0"));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // Every patch of a minor has the layouts of that minor, so another patch takes the newest listed patch without a warning.
    [Test]
    public void Select_UnlistedPatchOfAListedMinor_TakesTheNewestPatchExactly()
    {
        var catalog = Catalog(Document(Key, "4.27.0"), Document(Key, "4.27.4"));

        var selection = catalog.Select(Target("4.27.1")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("4.27.4"));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // The release type is a part after the minor, so a document that lists the alpha of a minor fits the final of that minor too.
    [Test]
    public void Select_AlphaListedAndFinalTarget_TakesTheAlphaExactly()
    {
        var catalog = Catalog(Document(Key, "2022.3.5a1"));

        var selection = catalog.Select(Target("2022.3.5f1")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("2022.3.5a1"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A document that lists only a line covers every release of that line, alphas too, without a warning.
    [Test]
    public void Select_EntryThatListsOnlyALine_CoversEveryReleaseOfIt()
    {
        var catalog = Catalog(Document(Key, "2021.3"), Document(Key, "2022.1"));

        var alpha = catalog.Select(Target("2022.1.0a1")).Unwrap();
        var final = catalog.Select(Target("2021.3.45f1")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(alpha.Version.Text, Is.EqualTo("2022.1"));
            Assert.That(alpha.IsExact, Is.True);
            Assert.That(final.Version.Text, Is.EqualTo("2021.3"));
            Assert.That(final.Warning, Is.Null);
        }
    }

    // A target with fewer parts takes the newest listed version of its minor, without a warning.
    [TestCase("2017.4", "2017.4.30f1")]
    [TestCase("2018.1.0", "2018.1.0f1")]
    public void Select_TargetWithFewerParts_TakesTheNewestListedVersionOfItsMinor(string target, string listed)
    {
        var catalog = Catalog(Document(Key, "2017.3.0f3", "2017.4.0f1", "2017.4.30f1"), Document(Key, "2018.1.0f1", "2018.2.0f1"));

        var selection = catalog.Select(Target(target)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo(listed));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // An unlisted minor takes the newest version below it and the warning shows both versions.
    [Test]
    public void Select_UnlistedMinor_TakesTheNewestLowerVersionWithAWarning()
    {
        var catalog = Catalog(Document(Key, "5.7.4"), Document(Key, "5.8.4"), Document(Key, "6.0.0"));

        var selection = catalog.Select(Target("5.9.0")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("5.8.4"));
            Assert.That(selection.IsExact, Is.False);
            Assert.That(selection.Warning, Is.EqualTo("No profile lists fake 5.9.0 x64. Using 5.8.4, the nearest lower version."));
        }
    }

    // A lower major counts like a lower minor, so the newest version of the major below the target fits too.
    [Test]
    public void Select_OnlyALowerMajorListed_TakesItWithAWarning()
    {
        var catalog = Catalog(Document(Key, "1.9.0"));

        var selection = catalog.Select(Target("2.0.0")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("1.9.0"));
            Assert.That(selection.IsExact, Is.False);
        }
    }

    // A version below every listed version fails, because Select never takes a version above the minor of the target.
    [Test]
    public void Select_VersionBelowEveryListedVersion_FailsWithEngineVersionAndKey()
    {
        var catalog = Catalog(Document(Key, "4.8.3"));

        Assert.That(catalog.Select(Target("4.7.6")).UnwrapErr().Message, Is.EqualTo("No profile fits fake 4.7.6 x64. Add a profile that lists 4.7.6."));
    }

    // Documents of another key or another engine don't count, even when they list the version.
    [TestCase("fake", "x86")]
    [TestCase("other", Key)]
    public void Select_OtherKeyOrOtherEngine_Fails(string engine, string key)
    {
        var catalog = Catalog(Document(Key, "1.0.0"));

        Assert.That(catalog.Select(new ProfileTarget(engine, FakeVersion.Parse("1.0.0")!, key)).IsErr, Is.True);
    }

    // A document without a key fits every key of its engine.
    [TestCase("x64")]
    [TestCase("x86")]
    public void Select_EntryWithoutAKey_FitsEveryKey(string key)
    {
        var catalog = Catalog(Document(null, "1.0.0"));

        var selection = catalog.Select(new ProfileTarget(Engine, FakeVersion.Parse("1.0.0")!, key)).Unwrap();

        Assert.That(selection.IsExact, Is.True);
    }

    // A document added after another document for the same version wins, so a consumer document replaces a shipped document.
    [Test]
    public void Select_VersionListedByALaterEntry_TakesTheLaterEntry()
    {
        var catalog = Catalog(Document(Key, "1.0.0", "1.1.0"), Document(Key, "1.1.0"));

        Assert.That(catalog.Select(Target("1.1.0")).Unwrap().Source, Is.EqualTo(_paths[1]));
    }

    private ProfileCatalog<FakeProfile> Catalog(params string[] documents)
    {
        ProfileCatalog<FakeProfile> catalog = new(Map, FakeVersion.Parse);
        _paths = _files.Add(catalog, documents);

        return catalog;
    }

    private static ProfileTarget Target(string version)
    {
        return new ProfileTarget(Engine, FakeVersion.Parse(version)!, Key);
    }
}
