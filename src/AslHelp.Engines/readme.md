# AslHelp.Engines

[![AslHelp.Engines on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Engines?label=AslHelp.Engines)](https://www.nuget.org/packages/AslHelp.Engines)

AslHelp.Engines is a small .NET library with the types that the asl-help engine libraries implement and share, like AslHelp.Engines.Unreal. Code that only uses these types doesn't depend on a specific engine.

## Install

```
dotnet add package AslHelp.Engines
```

## Usage

### Member paths

An engine library returns its paths as `IMemberPath`. A path starts at a root of the game and goes into a member with each step:

```cs
IMemberPath health = root.Member("Player").Member("Health");
Watcher<object?> watcher = health.CreateWatcher(ticks);
```

- `Member(name)`, `Item(key)` and `Count` don't read the game, so a typo fails the first read and not the step. A `Count` member after a collection reads the number of its items like `Count`. A string key after an object or a struct is the member of that name, like `Item("Max HP")`.
- `CreateWatcher(ticks)` creates a watcher of the value in the type the engine reads it as and `CreateWatcher<T>(ticks)` creates a watcher of `T`. `Read()` and `Read<T>()` read the value once without a watcher.
- A failed read is a `MemberPathError`. Its `IsShapeMismatch` is true for a path that doesn't fit the classes of the game, like a typo. It's false for a read that can work later, like one through a null object.
- `PathKey` is an index or key. `PathKey.TryCreate(object)` takes any integer, a `string` or a `bool`.
- `StructValue` is a struct with its members by name, with value equality so `Changed` works.
- A host creates watchers from any `IWatcherSource`, which every `IMemberPath` is.
- `TickMemo<T>` keeps 1 value for 1 tick of 1 counter, so the watchers of a counter read the shared steps of paths once per tick.

### Profile documents

`ProfileCatalog<TProfile>` picks the profile document of an engine for a `ProfileTarget`. You pass the mapper and the version parser of your engine:

```cs
var catalog = new ProfileCatalog<MyProfile>(MyProfile.Map, MyVersion.Parse);
catalog.AddEmbedded(typeof(MyProfile).Assembly, "Profiles/").Unwrap();

var fileVersion = FileVersionInfo.GetVersionInfo(module.Path!);
var target = new ProfileTarget("my-engine", MyVersion.Parse(fileVersion.FileVersion!)!, "x64");
var selection = catalog.Select(target).Unwrap();
```

- The version parser turns version text into the parts of a `ProfileVersion`, so your engine decides the order, like a rank for a release letter.
- `ProfileReader` reads the parts every document has for the mapper: `engine`, `key`, `versions`, `offsets` and `globals` as `MemoryLocator`s. A key at the root that the mapper doesn't read with `ReadObject` fails the document. A `releases` list next to `versions` is for people and has the release of each version. The reader only checks that it's a list of strings.
- `Select` takes the newest listed minor at or below the major and the minor of the target. `IsExact` is false when that's a lower minor, so your host can warn or refuse.
- Inside 1 minor, a listed version that matches the target in every part it lists wins, like 4.27 for 4.27.2, then the document added later, so your own document replaces a shipped document for the minors it lists.

## License

[0BSD](https://github.com/asl-help/AslHelp.Engines/blob/main/license.md)
