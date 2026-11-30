using AslHelp.Engines.Fixtures.Cli.Unreal4;
using NUnit.Framework;
using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AslHelp.Engines.Fixtures.Cli.Tests.Unreal4;

public sealed class UnrealFixtureManifestTests
{
    private const string Player = "win-x64-shipping";

    private TestFolder _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TestFolder();
    }

    [TearDown]
    public void TearDown()
    {
        _folder.Delete();
    }

    // The file has camelCase keys and no BOM, so any JSON reader takes it.
    [Test]
    public void Write_Manifest_WritesCamelCaseKeysWithoutBom()
    {
        string folder = _folder.NewFolder();
        UnrealFixtureManifest manifest = new("4.19.2", Player);

        manifest.Write(folder);

        byte[] bytes = File.ReadAllBytes(Path.Combine(folder, UnrealFixtureManifest.FileName));
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), Is.False);
            Assert.That(root.GetProperty("engineVersion").GetString(), Is.EqualTo("4.19.2"));
            Assert.That(root.GetProperty("player").GetString(), Is.EqualTo(Player));
        }
    }

    // A written manifest reads back with the same values.
    [Test]
    public void Read_WrittenManifest_ReturnsTheSameValues()
    {
        string folder = _folder.NewFolder();
        UnrealFixtureManifest manifest = new("4.19.2", Player);
        manifest.Write(folder);

        Assert.That(UnrealFixtureManifest.Read(folder), Is.EqualTo(manifest));
    }

    // A file with the JSON null throws with the path of the file.
    [Test]
    public void Read_NullJson_ThrowsInvalidDataException()
    {
        string folder = _folder.NewFolder();
        TestFolder.WriteBytes(folder, UnrealFixtureManifest.FileName, "null"u8.ToArray());

        Assert.That(
            () => UnrealFixtureManifest.Read(folder),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains(Path.Combine(folder, UnrealFixtureManifest.FileName)));
    }
}
