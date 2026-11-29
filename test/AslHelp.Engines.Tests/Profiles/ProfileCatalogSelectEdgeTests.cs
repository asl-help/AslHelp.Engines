using AslHelp.Engines.Profiles;
using NUnit.Framework;
using System.Globalization;
using System.IO;
using System.Linq;
using static AslHelp.Engines.Tests.Profiles.FakeProfile;

namespace AslHelp.Engines.Tests.Profiles;

public sealed class ProfileCatalogSelectEdgeTests
{
    private const string Key = "x64";

    private ProfileCatalog<FakeProfile> _catalog = null!;
    private DocumentFiles _files = null!;
    private string[] _paths = [];

    [SetUp]
    public void SetUp()
    {
        _catalog = new ProfileCatalog<FakeProfile>(Map, FakeVersion.Parse);
        _files = new DocumentFiles();
    }

    [TearDown]
    public void TearDown()
    {
        _files.Dispose();
    }

    // A catalog without documents fails with the target and doesn't throw.
    [Test]
    public void Select_EmptyCatalog_FailsWithTheTarget()
    {
        Assert.That(_catalog.Select(Target("1.0.0")).UnwrapErr().Message, Is.EqualTo("No profile fits fake 1.0.0 x64. Add a profile that lists 1.0.0."));
    }

    // A later document wins a lower version too.
    [Test]
    public void Select_LowerVersionListedTwice_TakesTheLaterEntry()
    {
        Add(Document(Key, "1.0.0"), Document(Key, "1.0.0"));

        var selection = _catalog.Select(Target("1.1.0")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[1]));
            Assert.That(selection.IsExact, Is.False);
        }
    }

    // A later document wins another patch of the minor too.
    [Test]
    public void Select_PatchOfTheMinorListedTwice_TakesTheLaterEntry()
    {
        Add(Document(Key, "1.0.0"), Document(Key, "1.0.0"));

        var selection = _catalog.Select(Target("1.0.3")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[1]));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // Select never goes above the minor of the target, so a catalog with only a higher minor or major fails.
    [TestCase("1.2.0")]
    [TestCase("2.0.0")]
    public void Select_OnlyHigherMinorOrMajorListed_Fails(string listed)
    {
        Add(Document(Key, listed));

        Assert.That(_catalog.Select(Target("1.1.0")).IsErr, Is.True);
    }

    // Select compares numbers, so 1.9 is below 1.10 and 1.10 is the newest version below 1.11.
    [Test]
    public void Select_LowerMinorsOf2Digits_ComparesNumbersAndNotText()
    {
        Add(Document(Key, "1.10.0", "1.9.0"));

        Assert.That(_catalog.Select(Target("1.11.0")).Unwrap().Version.Text, Is.EqualTo("1.10.0"));
    }

    // A higher patch of the minor of the target wins over a lower minor, because the patch has the layouts of the minor.
    [Test]
    public void Select_HigherPatchOfTheMinorAndALowerMinorListed_TakesTheMinor()
    {
        Add(Document(Key, "1.0.9", "1.1.9"));

        var selection = _catalog.Select(Target("1.1.0")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("1.1.9"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A failed document doesn't count in the pick.
    [Test]
    public void Select_AfterAFailedAdd_IgnoresTheFailedDocument()
    {
        string failed = """{ "engine": "fake", "key": "x64", "versions": ["1.2.0"], "offsets": { "Thing": { "Speed": "0xZZ" } }, "globals": {} }""";
        Add(Document(Key, "1.0.0"));
        _ = _catalog.AddFile(_files.Write(failed));

        Assert.That(_catalog.Select(Target("1.2.0")).Unwrap().Version.Text, Is.EqualTo("1.0.0"));
    }

    // Inside 1 minor the later document wins over a newer patch of an earlier document, because every patch has the layouts of the minor.
    [Test]
    public void Select_MinorSplitOver2Entries_TakesTheLaterEntry()
    {
        Add(Document(Key, "5.8.4"), Document(Key, "5.8.0"));

        var selection = _catalog.Select(Target("5.8")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[1]));
            Assert.That(selection.Version.Text, Is.EqualTo("5.8.0"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A later document of another patch wins every patch of the minor except the one that the earlier document lists exactly.
    [TestCase("4.27.0", 1)]
    [TestCase("4.27.1", 1)]
    [TestCase("4.27.2", 0)]
    public void Select_LaterEntryListsAnotherPatchOfTheMinor_TakesItUnlessTheEarlierEntryListsTheTarget(string target, int entry)
    {
        Add(Document(Key, "4.27.2"), Document(Key, "4.27.0"));

        var selection = _catalog.Select(Target(target)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[entry]));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A later document that lists the minor without its patch matches every patch, so it ties with an earlier document that lists the target
    // and wins as the later document.
    [TestCase("4.27.2")]
    [TestCase("4.27.5")]
    public void Select_LaterEntryListsTheMinorWithoutAPatch_TakesItForEveryPatch(string target)
    {
        Add(Document(Key, "4.27.2"), Document(Key, "4.27"));

        var selection = _catalog.Select(Target(target)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(_paths[1]));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A version without a minor stands for every minor of its major, so it outranks a lower minor of a later document.
    [Test]
    public void Select_VersionWithoutAMinorAndALaterLowerMinor_TakesTheVersionWithoutAMinorExactly()
    {
        ProfileCatalog<FakeProfile> catalog = new(Map, NumbersOnly);
        string[] paths = _files.Add(catalog, Document(Key, "2017"), Document(Key, "2017.3.0"));

        var selection = catalog.Select(new ProfileTarget(Engine, NumbersOnly("2017.4.3"), Key)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Source, Is.EqualTo(paths[0]));
            Assert.That(selection.IsExact, Is.True);
            Assert.That(selection.Warning, Is.Null);
        }
    }

    // A release type after the minor only orders the versions of the minor, so every alpha of a listed minor takes its newest version.
    [TestCase("6000.7.0a1")]
    [TestCase("6000.7.0a4")]
    [TestCase("6000.7.0a6")]
    public void Select_AlphaOfAListedMinor_TakesTheNewestVersionOfTheMinor(string target)
    {
        Add(Document(Key, "6000.5.0f1", "6000.7.0a2", "6000.7.0a5"));

        var selection = _catalog.Select(Target(target)).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("6000.7.0a5"));
            Assert.That(selection.IsExact, Is.True);
        }
    }

    // A target between the lines of other majors takes the newest line below it.
    [Test]
    public void Select_TargetBetweenLinesOfOtherMajors_TakesTheNewestLowerLine()
    {
        Add(Document(Key, "2017.2", "2021.3", "2018.4"));

        var selection = _catalog.Select(Target("2020.1.18f1")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("2018.4"));
            Assert.That(selection.IsExact, Is.False);
        }
    }

    // A failed embedded batch leaves the documents added before it.
    [Test]
    public void AddEmbedded_BrokenResourceAfterEarlierAdds_KeepsTheEarlierEntries()
    {
        Add(Document(Key, "1.0.0"));

        _ = _catalog.AddEmbedded(typeof(FakeProfile).Assembly, "Broken/");

        Assert.That(_catalog.Select(Target("1.0.0")).Unwrap().Source, Is.EqualTo(_paths[0]));
    }

    // A path with letters outside ASCII reads and stays the source as given.
    [Test]
    public void AddFile_PathWithNonAsciiLetters_ReadsTheDocument()
    {
        string path = Path.Combine(_files.Folder, "pläyer プロ", "file.json");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Document(Key, "1.0.0"));

        _catalog.AddFile(path).Unwrap();

        Assert.That(_catalog.Select(Target("1.0.0")).Unwrap().Source, Is.EqualTo(path));
    }

    // A folder, an empty path or a path with a NUL fails with the path instead of throwing.
    [TestCase("")]
    [TestCase("folder")]
    [TestCase("file\0.json")]
    public void AddFile_PathThatIsNotAFile_FailsWithThePath(string name)
    {
        // Join the path by hand, because Path.Combine on .NET Framework throws for the NUL.
        string path = string.IsNullOrEmpty(name) ? "" : $"{_files.Folder}{Path.DirectorySeparatorChar}{name}";

        if (name == "folder")
        {
            _ = Directory.CreateDirectory(path);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. "));
            Assert.That(_catalog.Select(Target("1.0.0")).IsErr, Is.True);
        }
    }

    private void Add(params string[] documents)
    {
        _paths = _files.Add(_catalog, documents);
    }

    // Read a version as its numbers between dots, so a version can leave off the minor, which the made-up engine doesn't allow.
    private static ProfileVersion NumbersOnly(string text)
    {
        return new ProfileVersion(text, [.. text.Split('.').Select(static part => int.Parse(part, CultureInfo.InvariantCulture))]);
    }

    private static ProfileTarget Target(string version)
    {
        return new ProfileTarget(Engine, FakeVersion.Parse(version)!, Key);
    }
}
