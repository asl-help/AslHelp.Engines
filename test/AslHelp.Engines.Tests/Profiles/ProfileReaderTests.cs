using AslHelp.Engines.Profiles;
using NUnit.Framework;
using static AslHelp.Engines.Tests.Profiles.FakeProfile;

namespace AslHelp.Engines.Tests.Profiles;

public sealed class ProfileReaderTests
{
    // The made-up engine maps its own offset and global through the public reader, the same way an engine library does.
    [Test]
    public void Read_FakeEngineDocument_MapsOffsetsAndGlobals()
    {
        var profile = SingleDocument.Read(Document("x64", "1.0"), Map).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.SpeedOffset, Is.EqualTo(0x10));
            Assert.That(
                RouteFailures(profile.ThingsLocator),
                Is.EqualTo("No route located the address. '1.0': Step 1 failed. 'A1 ?? ?? ?? ??' isn't in 'fake.exe'."));
        }
    }

    // The engine, the key and the versions read before the mapper runs.
    [Test]
    public void Read_FakeEngineDocument_ReadsEngineKeyAndVersionsForTheMapper()
    {
        ProfileReader? seen = null;

        _ = SingleDocument.Read(
            Document("x64", "1.0", "1.1"),
            reader =>
            {
                seen = reader;
                return Map(reader);
            });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(seen!.Engine, Is.EqualTo(Engine));
            Assert.That(seen.Key, Is.EqualTo("x64"));
            Assert.That(seen.Versions, Is.EqualTo([FakeVersion.Parse("1.0"), FakeVersion.Parse("1.1")]));
        }
    }

    // A missing offset and a missing global come back in 1 message with their paths.
    [Test]
    public void Read_MissingOffsetAndGlobal_ListsBothPaths()
    {
        string json = """{ "engine": "fake", "versions": ["1.0"], "offsets": { "Thing": {} }, "globals": {} }""";

        Assert.That(
            SingleDocument.Read(json, Map).UnwrapErr().Message,
            Is.EqualTo("The profile doesn't have offsets.Thing.Speed, globals.Things."));
    }

    // A negative offset fails with its path and value, because a member never sits in front of its object.
    [Test]
    public void Read_NegativeOffset_FailsWithPathAndValue()
    {
        string json = """{ "engine": "fake", "versions": ["1.0"], "offsets": { "Thing": { "Speed": -4 } }, "globals": {} }""";

        Assert.That(
            SingleDocument.Read(json, Map).UnwrapErr().Message,
            Is.EqualTo("The profile's offsets.Thing.Speed is -4, which is below 0."));
    }

    // A global that isn't a locator fails with the global and the reason of the locator converter.
    [Test]
    public void Read_GlobalThatIsNotALocator_FailsWithTheGlobal()
    {
        string json = """{ "engine": "fake", "versions": ["1.0"], "offsets": { "Thing": { "Speed": 4 } }, "globals": { "Things": 5 } }""";

        Assert.That(
            SingleDocument.Read(json, Map).UnwrapErr().Message,
            Does.StartWith("The profile's globals.Things isn't a locator. "));
    }

    // A typo in a key at the root fails the document, so it doesn't pass as a document without a key.
    [Test]
    public void Read_UnknownRootKey_FailsWithTheKey()
    {
        string json = DocumentWith("\"kee\": \"x64\",");

        Assert.That(SingleDocument.Read(json, Map).UnwrapErr().Message, Is.EqualTo("The profile has the unknown keys kee."));
    }

    // The release names of the versions are a part of every document that only people read, so a mapper doesn't read them either.
    [Test]
    public void Read_ReleasesNextToTheVersions_MapsTheDocument()
    {
        string json = DocumentWith("\"releases\": [\"First\"],");

        Assert.That(SingleDocument.Read(json, Map).Unwrap().SpeedOffset, Is.EqualTo(0x10));
    }

    // Releases that aren't a list of strings count as missing, like any other part with the wrong JSON type.
    [TestCase("7")]
    [TestCase("""["First", 2]""")]
    public void Read_ReleasesThatAreNotAListOfStrings_FailsAsMissing(string releases)
    {
        string json = DocumentWith($"\"releases\": {releases},");

        Assert.That(SingleDocument.Read(json, Map).UnwrapErr().Message, Is.EqualTo("The profile doesn't have releases."));
    }
}
