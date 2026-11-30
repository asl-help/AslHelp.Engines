using AslHelp.Engines.Measuring.Cli.Unreal4;
using NUnit.Framework;
using System.IO;
using System.Text;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal4;

public sealed class UnrealTargetFileTests
{
    private const string TargetsPath = "targets.example";
    private const string ValidFile = """
        {
          "Global": { "$type": "global", "until": "4.10" },
          "Type": { "$type": "layout", "members": { "Member": {} } }
        }
        """;

    // A file cut off at any byte fails with the path, because a person or a copy can stop in the middle of a save.
    [Test]
    public void Read_FileCutAtAnyByte_FailsWithThePath()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(ValidFile);

        for (int length = 0; length < bytes.Length; length++)
        {
            using MemoryStream stream = new(bytes, 0, length);

            Assert.That(UnrealTargets.Read(stream, TargetsPath).UnwrapErr().Message, Does.Contain(TargetsPath), $"length: {length}");
        }
    }

    // Bytes that are not UTF-8 fail with the path in a key, in a value and in a file saved as UTF-16.
    [TestCase("{ \"ÿ\": { \"$type\": \"global\" } }")]
    [TestCase("{ \"A\": { \"$type\": \"functionStatic\", \"function\": \"ÿ\" } }")]
    [TestCase("{ \"A\": { \"$type\": \"ÿ\" } }")]
    [TestCase("ÿþ{\0}\0")]
    public void Read_BytesThatAreNotUtf8_FailsWithThePath(string latin1)
    {
        using MemoryStream stream = new(Encoding.Latin1.GetBytes(latin1));

        Assert.That(UnrealTargets.Read(stream, TargetsPath).UnwrapErr().Message, Does.Contain(TargetsPath));
    }

    // Metadata that the targets do not use and a type that is not a text fail the parse and do not throw another exception.
    [TestCase("""{ "A": { "$type": 1 } }""")]
    [TestCase("""{ "A": { "$type": null } }""")]
    [TestCase("""{ "A": { "$ref": "1" } }""")]
    [TestCase("""{ "A": { "$id": "1", "$type": "global" } }""")]
    [TestCase("""{ "A": { "$type": "global", "$type": "global" } }""")]
    public void Read_BadMetadata_FailsWithThePath(string json)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));

        Assert.That(UnrealTargets.Read(stream, TargetsPath).UnwrapErr().Message, Does.Contain(TargetsPath));
    }

    // A file nested past the depth limit of the parser fails like any other bad file.
    [Test]
    public void Read_NestedFarPastTheLimit_FailsWithThePath()
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(new string('[', 100_000)));

        Assert.That(UnrealTargets.Read(stream, TargetsPath).UnwrapErr().Message, Does.Contain(TargetsPath));
    }
}
