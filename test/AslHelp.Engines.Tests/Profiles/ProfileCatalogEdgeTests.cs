using AslHelp.Engines.Profiles;
using NUnit.Framework;
using System.IO;
using System.Linq;
using System.Text;
using static AslHelp.Engines.Tests.Profiles.FakeProfile;

namespace AslHelp.Engines.Tests.Profiles;

public sealed class ProfileCatalogEdgeTests
{
    private ProfileCatalog<FakeProfile> _catalog = null!;
    private DocumentFiles _files = null!;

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

    // A file that isn't JSON fails with its path and the reason of the JSON reader and leaves the catalog as it was.
    [Test]
    public void AddFile_InvalidJson_FailsAndKeepsTheCatalog()
    {
        string[] paths = _files.Add(_catalog, Document("x64", "1.0.0"));
        string path = _files.Write("{ \"engine\": ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. The profile isn't valid. "));
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Disallow).Unwrap().Source, Is.EqualTo(paths[0]));
        }
    }

    // A mapper that doesn't check the reader still can't add a document with missing parts.
    [Test]
    public void AddFile_MapperSkipsFailure_FailsWithTheMissingParts()
    {
        ProfileCatalog<FakeProfile> catalog = new(static reader => new FakeProfile(0, null!), FakeVersion.Parse);
        string path = _files.Write("""{ "engine": "fake" }""");

        Assert.That(catalog.AddFile(path).UnwrapErr().Message, Is.EqualTo($"Can't read the profile {path}. The profile doesn't have versions."));
    }

    // A version that the parser of the engine rejects can't be selected, so the document fails with that version and the engine.
    [Test]
    public void AddFile_VersionTheParserRejects_FailsWithTheVersionAndTheEngine()
    {
        string path = _files.Write(Document("x64", "1.0.0", "beta"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _catalog.AddFile(path).UnwrapErr().Message,
                Is.EqualTo($"Can't read the profile {path}. The profile's version 'beta' isn't a version of fake."));
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Allow).IsErr, Is.True);
        }
    }

    // A target without a patch matches a listed patch 0 of its line, so 1.2 doesn't come with a warning for a listed 1.2.0.
    [Test]
    public void Select_TargetWithoutAPatchAndPatch0Listed_IsListed()
    {
        _ = _files.Add(_catalog, Document("x64", "1.2.0"));

        var selection = _catalog.Select(Target("1.2"), ProfileGuessHandling.Disallow).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Version.Text, Is.EqualTo("1.2.0"));
            Assert.That(selection.Match, Is.EqualTo(ProfileMatch.Listed));
        }
    }

    // The mapper's own error comes back after the path and nothing is added.
    [Test]
    public void AddFile_MapperFailure_ReturnsTheMapperError()
    {
        string path = _files.Write("""{ "engine": "other", "versions": ["1.0.0"] }""");

        Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Is.EqualTo($"Can't read the profile {path}. The fake mapper doesn't read 'other'."));
    }

    // A file that isn't there is a failure with its path and not an exception.
    [Test]
    public void AddFile_MissingFile_FailsWithThePath()
    {
        string path = Path.Combine(_files.Folder, "file.json");

        Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. "));
    }

    // A file document keeps its path as the source, so a message about the pick can show it.
    [Test]
    public void AddFile_Document_SetsSourceToThePath()
    {
        string path = _files.Write(Document("x64", "1.0.0", "1.1.0"));

        _catalog.AddFile(path).Unwrap();
        var first = _catalog.Select(Target("1.0.0"), ProfileGuessHandling.Disallow).Unwrap();
        var second = _catalog.Select(Target("1.1.0"), ProfileGuessHandling.Disallow).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Source, Is.EqualTo(path));
            Assert.That(first.Profile.SpeedOffset, Is.EqualTo(0x10));
            Assert.That(second.Source, Is.EqualTo(path));
            Assert.That(second.Version.Text, Is.EqualTo("1.1.0"));
        }
    }

    // A file that another handle keeps open without sharing fails with its path instead of throwing.
    [Test]
    public void AddFile_FileLockedByAnotherHandle_FailsWithThePath()
    {
        string path = _files.Write(Document("x64", "1.0.0"));

        using FileStream locked = new(path, FileMode.Open, FileAccess.Read, FileShare.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. "));
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Allow).IsErr, Is.True);
        }
    }

    // A file that ends in the middle of a document, like a partly written file, fails without adding anything.
    [Test]
    public void AddFile_FileCutOffInTheDocument_FailsAsInvalid()
    {
        string document = Document("x64", "1.0.0");
        string path = Path.Combine(_files.Folder, "cut.json");
        File.WriteAllBytes(path, [.. Encoding.UTF8.GetBytes(document).Take(document.Length / 2)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. The profile isn't valid. "));
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Allow).IsErr, Is.True);
        }
    }

    // A file whose document doesn't map fails with its path and the reason, so the file to fix is clear.
    [Test]
    public void AddFile_DocumentThatDoesNotMap_FailsWithThePathAndTheReason()
    {
        string path = _files.Write("{}");

        Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Is.EqualTo($"Can't read the profile {path}. The profile doesn't have engine, versions."));
    }

    // A file with a UTF-8 BOM reads like a file without a BOM.
    [Test]
    public void AddFile_FileWithUtf8Bom_ReadsTheDocument()
    {
        string path = Path.Combine(_files.Folder, "bom.json");
        File.WriteAllBytes(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Document("x64", "1.0"))]);

        _catalog.AddFile(path).Unwrap();

        Assert.That(_catalog.Select(Target("1.0"), ProfileGuessHandling.Disallow).Unwrap().Profile.SpeedOffset, Is.EqualTo(0x10));
    }

    // An empty file isn't a document and fails without adding anything.
    [Test]
    public void AddFile_EmptyFile_FailsAsInvalid()
    {
        string path = _files.Write("");

        Assert.That(_catalog.AddFile(path).UnwrapErr().Message, Does.StartWith($"Can't read the profile {path}. The profile isn't valid. "));
    }

    // An assembly other than AslHelp.Engines embeds its own documents, each with its resource name as the source.
    [Test]
    public void AddEmbedded_PrefixOfTheTestAssembly_AddsBothDocuments()
    {
        _catalog.AddEmbedded(typeof(FakeProfile).Assembly, "Documents/").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Disallow).Unwrap().Source, Is.EqualTo("Documents/fake-1.0.0.json"));
            Assert.That(_catalog.Select(Target("1.2.0"), ProfileGuessHandling.Disallow).Unwrap().Source, Is.EqualTo("Documents/fake-1.2.0.json"));
        }
    }

    // 2 resources that list the same version load in ordinal order of their names, so B.json loads before a.json and a.json wins.
    [Test]
    public void AddEmbedded_2ResourcesListTheSameVersion_TakesTheLastNameInOrdinalOrder()
    {
        _catalog.AddEmbedded(typeof(FakeProfile).Assembly, "Order/").Unwrap();

        Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Disallow).Unwrap().Source, Is.EqualTo("Order/a.json"));
    }

    // A prefix without resources adds nothing and doesn't fail.
    [Test]
    public void AddEmbedded_PrefixWithoutResources_AddsNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_catalog.AddEmbedded(typeof(FakeProfile).Assembly, "Missing/").IsOk, Is.True);
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Allow).IsErr, Is.True);
        }
    }

    // A resource that doesn't map fails with its name and the document in front of it doesn't get added either.
    [Test]
    public void AddEmbedded_ResourceThatDoesNotMap_FailsWithTheNameAndAddsNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _catalog.AddEmbedded(typeof(FakeProfile).Assembly, "Broken/").UnwrapErr().Message,
                Is.EqualTo("Can't read the profile Broken/file.json. The profile doesn't have versions, offsets, globals."));
            Assert.That(_catalog.Select(Target("1.0.0"), ProfileGuessHandling.Allow).IsErr, Is.True);
        }
    }

    private static ProfileTarget Target(string version)
    {
        return new ProfileTarget(Engine, FakeVersion.Parse(version)!, "x64");
    }
}
