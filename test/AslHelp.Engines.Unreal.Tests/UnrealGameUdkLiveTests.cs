using AslHelp.Engines.Errors;
using AslHelp.Engines.Profiles;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;

namespace AslHelp.Engines.Unreal.Tests;

// Starts the server once for all the tests, because a start takes up to a minute. The test that patches the server takes its patch out again.
[Platform("Win")]
[SupportedOSPlatform("windows")]
public sealed class UnrealGameUdkLiveTests
{
    private const string BinariesPath = @"Binaries\Win32";
    private const string ExecutableName = "UDK.exe";
    private const string LogPath = @"UDKGame\Logs\Launch.log";
    private const string MapsPath = @"UDKGame\Content\Maps";

    // Set FIXTURES_UNREAL3_PLAYER to the folder of a UDK player to attach to it.
    private const string PlayerVariable = "FIXTURES_UNREAL3_PLAYER";

    // Set FIXTURES_UNREAL3_PROFILE to the profile document of that player.
    private const string ProfileVariable = "FIXTURES_UNREAL3_PROFILE";

    private const string ReadyLine = "ScriptLog: Fixture ready";

    private StartedPlayer? _started;

    [OneTimeSetUp]
    public void StartPlayer()
    {
        string? player = Environment.GetEnvironmentVariable(PlayerVariable);

        Assume.That(player is not null && Directory.Exists(player), $"Set {PlayerVariable} to a UDK player folder to run this test.");

        string directory = Path.Combine(player!, BinariesPath);
        string logPath = Path.Combine(player!, LogPath);
        string arguments = $"server {FirstMap(player!)}?game=Fixture.FixtureGame -unattended -nullrhi -FORCELOGFLUSH";
        ProcessStartInfo startInfo = new(Path.Combine(directory, ExecutableName), arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = directory,
        };

        // Delete the log of an earlier run before each start, because its ready line would count as this run's.
        _started = new StartedPlayer(startInfo, () => File.Delete(logPath), _ => HasReadyLine(logPath), $"'{ReadyLine}'");
    }

    [OneTimeTearDown]
    public void StopPlayer()
    {
        _started?.Dispose();
    }

    // The real player's GWorld points at an object of the class World once the fixture logs its ready line.
    [Test]
    public void Attach_RealPlayer_ReadsWorldAsTheClassOfGWorld()
    {
        WithAttachedPlayer(game =>
        {
            var world = game.GWorld.Read<Address>().Unwrap();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(world, Is.Not.EqualTo(Address.Zero));
                Assert.That(game.ClassOf(world).Unwrap().Name, Is.EqualTo("World"));
                Assert.That(game.ObjectArray.ReadCount().Unwrap(), Is.GreaterThan(0));
            }
        });
    }

    // World in UDK doesn't have a property that reaches the game, so the live object of FixtureData is the root of the paths.
    [Test]
    public void GetInstances_RealPlayer_ReachesIntValueAndHpOfFixtureData()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(game.FindClass("World").Unwrap().Properties.Unwrap(), Is.Empty);
                Assert.That(data.Path.Member("IntValue").Read<int>().Unwrap(), Is.EqualTo(1337));
                Assert.That(data.Path.Member("Hp").Read<int>().Unwrap(), Is.InRange(1, 1000));
            }
        });
    }

    // A direct read returns the value of a watcher. Names are case-sensitive, so intvalue fails like a member that doesn't exist.
    [Test]
    public void Read_RealPlayerIntValue_EqualsTheWatcherValueOnlyWithTheExactName()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;
            var watcher = data.Member("IntValue").CreateWatcher<int>(new ManualTicks());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(data.Member("IntValue").Read().Unwrap(), Is.EqualTo(watcher.Current));
                Assert.That(
                    data.Member("intvalue").Read().UnwrapErr(),
                    Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True);
            }
        });
    }

    // FixtureData doesn't have Hpp, so a read of the typo fails as a shape mismatch.
    [Test]
    public void Read_RealPlayerTypo_FailsWithAShapeMismatch()
    {
        WithAttachedPlayer(game => Assert.That(
            game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path.Member("Hpp").Read().UnwrapErr(),
            Is.InstanceOf<MemberPathError>().With.Property(nameof(MemberPathError.IsShapeMismatch)).True));
    }

    // The value kinds that Unreal Engine 3 stores in its own way read the values PostBeginPlay sets, bools through their 4-byte masks.
    [Test]
    public void Read_RealPlayer_ReadsEveryValueKindOfFixtureData()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;

            T read<T>(string name)
            {
                return data.Member(name).Read<T>().Unwrap();
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read<float>("FloatValue"), Is.EqualTo(3.5f));
                Assert.That(
                    (read<bool>("BoolValue"), read<bool>("bFirst"), read<bool>("bSecond"), read<bool>("bThird")),
                    Is.EqualTo((true, true, false, true)));
                Assert.That(read<byte>("Kind"), Is.EqualTo(1));
                Assert.That(read<string>("StringValue"), Is.EqualTo("hello-fixture"));
                Assert.That(read<string>("NameValue"), Is.EqualTo("fixture-name"));
            }
        });
    }

    // On 2 ticks, 30 watchers of 1 counter that share the root at FixtureData read the same values as a watcher of its own counter.
    [Test]
    public void CreateWatcher_RealPlayer_WatchersWithSharedStepsReadTheValuesOfSingleReads()
    {
        WithAttachedPlayer(game =>
        {
            string[] names = ["IntValue", "FloatValue", "BoolValue", "bFirst", "bSecond", "Kind", "StringValue", "NameValue"];
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;
            ManualTicks ticks = new();
            var watchers = Enumerable.Range(0, 30).Select(index => data.Member(names[index % names.Length]).CreateWatcher(ticks)).ToArray();

            object?[] first = [.. watchers.Select(static watcher => watcher.Current)];
            ticks.Value++;
            object?[] single = [.. Enumerable.Range(0, 30).Select(index =>
                data.Member(names[index % names.Length]).CreateWatcher(new ManualTicks()).Current)];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.EqualTo(single));
                Assert.That(watchers.Select(static watcher => watcher.Current), Is.EqualTo(single));
                Assert.That(first[0], Is.EqualTo(1337));
            }
        });
    }

    // Coord steps into the struct by its offset with the measured UStructProperty.Struct, so X reads the 7 PostBeginPlay sets.
    [Test]
    public void Read_RealPlayer_StepsIntoCoordOfFixtureData()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;

            Assert.That(data.Member("Coord").Member("X").Read<int>().Unwrap(), Is.EqualTo(7));
        });
    }

    // The arrays read through FScriptArray with the measured UArrayProperty.Inner. Position reads as a struct value of 3 floats.
    [Test]
    public void Read_RealPlayer_ReadsArraysAndPositionOfFixtureData()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;
            int[] intArray = [100, 200, 300];
            string[] stringArray = ["a", "b", "c"];
            object[][] coordArray = [[1, 2], [3, 4]];

            T read<T>(string name)
            {
                return data.Member(name).Read<T>().Unwrap();
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read<int[]>("IntArray"), Is.EqualTo(intArray));
                Assert.That(read<string[]>("StringArray"), Is.EqualTo(stringArray));
                Assert.That(read<StructValue[]>("CoordArray").Select(static coord => coord.Values), Is.EqualTo(coordArray));
                Assert.That(read<Address[]>("Items"), Has.Length.EqualTo(2).And.None.EqualTo(Address.Zero));
                Assert.That(read<StructValue>("Position").Values, Is.EqualTo([1f, 2f, 3f]));
            }
        });
    }

    // Position steps into X, Y and Z by name and reads as a struct value with member names. The UDK fixture doesn't have a rotator.
    [Test]
    public void Read_RealPlayer_StepsIntoVectorByName()
    {
        WithAttachedPlayer(game =>
        {
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single().Path;
            var position = data.Member("Position").CreateWatcher(new ManualTicks()).Current as StructValue;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(data.Member("Position").Member("X").Read<float>().Unwrap(), Is.EqualTo(1f));
                Assert.That(data.Member("Position").Member("Y").Read<float>().Unwrap(), Is.EqualTo(2f));
                Assert.That(data.Member("Position").Member("Z").Read<float>().Unwrap(), Is.EqualTo(3f));
                Assert.That(position?.Names, Is.EqualTo(["X", "Y", "Z"]));
                Assert.That(position?.Values, Is.EqualTo([1f, 2f, 3f]));
            }
        });
    }

    // Unreal Engine 3 packages have bare names, so the fixture script package is Fixture and its classes are the fixture classes.
    [Test]
    public void FindPackage_RealPlayer_FindsTheFixturePackageByBareName()
    {
        WithAttachedPlayer(game =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(
                    game.FindPackage("Fixture").Unwrap().FindClass("FixtureData").Unwrap(),
                    Is.SameAs(game.FindClass("FixtureData").Unwrap()));
                Assert.That(game.FindPackage("Engine").Unwrap().FindClass("Engine").Unwrap().Name, Is.EqualTo("Engine"));
            }
        });
    }

    // The GEngine route of the document reaches the GameEngine of the server, whose config strings read through a path.
    [Test]
    public void GEngine_RealPlayer_ReadsAMemberOfTheEngine()
    {
        WithAttachedPlayer(game =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(game.ClassOf(game.GEngine.Read<Address>().Unwrap()).Unwrap().Name, Is.EqualTo("GameEngine"));
                Assert.That(game.GEngine.Member("TinyFontName").Read<string>().Unwrap(), Is.EqualTo("EngineFonts.TinyFont"));
            }
        });
    }

    // Timer of FixtureData calls the native GetSystemTime of Object once a second, so a call counter at its entry counts each call.
    [Test]
    public void Entry_RealPlayerGetSystemTime_CountsTheCallsWhenPatched()
    {
        WithAttachedPlayer((game, memory) =>
        {
            var dataClass = game.FindClass("FixtureData").Unwrap();
            var entry = dataClass.FindFunction("GetSystemTime").Unwrap().Entry.Unwrap();
            var hp = dataClass.GetInstances().Unwrap().Single().Path.Member("Hp");

            PatchedCalls.AssertCountsCalls(memory, entry, hp);
        });
    }

    // UDK.exe stamps its engine build, so detection reads 3 and the build, which the document that lists the release of the player lists too.
    [Test]
    public void Attach_RealPlayerWithTheDetectedTarget_PicksTheDocumentOfItsRelease()
    {
        WithPlayer((memory, module) =>
        {
            var target = UnrealTarget.Detect(memory, module).Unwrap();
            var selection = UnrealProfile.CreateCatalog().Select(target).Unwrap();
            var game = UnrealGame.Attach(memory, module, selection.Profile).Unwrap();
            var data = game.FindClass("FixtureData").Unwrap().GetInstances().Unwrap().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(target.Engine, Is.EqualTo(UnrealTarget.Unreal3));
                Assert.That(target.Version.Parts[0], Is.EqualTo(3));
                Assert.That(selection.Version, Is.EqualTo(target.Version));
                Assert.That(selection.IsExact, Is.True);
                Assert.That(ReleasesOf(selection.Source), Does.Contain(PlayerVersion()));
                Assert.That(data.Path.Member("IntValue").Read<int>().Unwrap(), Is.EqualTo(1337));
            }
        });
    }

    // Read the version from the manifest that the fixtures command line writes into each player folder.
    private static string PlayerVersion()
    {
        string manifest = File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable(PlayerVariable)!, "manifest.json"));

        return JsonNode.Parse(manifest)!["version"]!.GetValue<string>();
    }

    // Read the releases of a shipped document by its resource name, because a profile doesn't keep them.
    private static string[] ReleasesOf(string source)
    {
        using var stream = typeof(UnrealProfile).Assembly.GetManifestResourceStream(source)!;

        return [.. JsonNode.Parse(stream)!["releases"]!.AsArray().Select(static release => release!.GetValue<string>())];
    }

    // Parse the profile of FIXTURES_UNREAL3_PROFILE and attach with it to the started server.
    private void WithAttachedPlayer(Action<UnrealGame> test)
    {
        WithAttachedPlayer((game, _) => test(game));
    }

    // Attach to the started server and pass its memory too, because a patch writes to it.
    private void WithAttachedPlayer(Action<UnrealGame, RemoteProcessMemory> test)
    {
        string? profilePath = Environment.GetEnvironmentVariable(ProfileVariable);

        Assume.That(
            profilePath is not null && File.Exists(profilePath),
            $"Set {ProfileVariable} to the profile document of that player to run this test.");

        var profile = SingleDocument.Read(File.ReadAllText(profilePath!)).Unwrap();

        WithPlayer((memory, module) => test(UnrealGame.Attach(memory, module, profile).Unwrap(), memory));
    }

    private void WithPlayer(Action<RemoteProcessMemory, MemoryModule> test)
    {
        Assert.That(_started, Is.Not.Null, "The player didn't start.");
        _started!.Run(test);
    }

    // Take the first map in ordinal order of its path, like the fixtures tool does.
    private static string FirstMap(string player)
    {
        string first = Directory.GetFiles(Path.Combine(player, MapsPath), "*.udk", SearchOption.AllDirectories)
            .OrderBy(static map => map, StringComparer.Ordinal)
            .First();

        return Path.GetFileNameWithoutExtension(first);
    }

    // Read the log with every share flag, because the server keeps it open for writing.
    private static bool HasReadyLine(string logPath)
    {
        if (!File.Exists(logPath))
        {
            return false;
        }

        using FileStream stream = new(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        while (reader.ReadLine() is { } line)
        {
            if (line.EndsWith(ReadyLine, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
