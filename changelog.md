# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/2.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Added `UnrealClass.FindFunction`, which returns a function by name, and `UnrealClass.Functions`, which returns the list of the functions the class declares itself. Each function is an `UnrealFunction` with its `Address`, `Name`, `IsNative` and `Entry`, the address of the code that runs when Blueprint or UnrealScript calls a native function. The shipped documents have `UFunction.FunctionFlags` and `UFunction.Func`, and a document of your own needs both for the lookups.
- Added 5.9.0 to the shipped documents of 5.8.4, so a 5.9 game picks them without a warning.

### Changed
- Changed AslHelp.Engines and AslHelp.Engines.Unreal to depend on AslHelp.Memory 1.0.0-preview.4.

## [1.0.0-preview.5] - 2026-12-22

### Changed
- **Breaking:** Changed the lookups of packages, classes, subsystems, properties and members to be case-sensitive, so `Member("hp")` doesn't find `Hp` and `Member("count")` doesn't read the number of elements of a collection.

## [1.0.0-preview.4] - 2026-12-20

### Changed
- Changed `IMemberPath.Item` to read the member of that name when the key is a string after an object or a struct, so you can write a member whose name has a space, like `path.Item("Is Dead?")`.

## [1.0.0-preview.3] - 2026-12-13

### Changed
- Changed AslHelp.Engines and AslHelp.Engines.Unreal to depend on System.Text.Json 10.0.16, the version LiveSplit ships.
- Changed AslHelp.Engines to depend on AslHelp.Memory 1.0.0-preview.3 and on AslHelp.Options and AslHelp.Results 1.0.0-preview.2.
- Changed AslHelp.Engines.Unreal to depend on AslHelp.Memory 1.0.0-preview.3 and on AslHelp.Logging and AslHelp.Results 1.0.0-preview.2.

## [1.0.0-preview.2] - 2026-12-10

### Added
- Added `UnrealTarget.Unreal3` and `UnrealTarget.Unreal4`, the engine values of the profile documents, for a `ProfileTarget` that isn't built by `Detect`.

### Changed
- Bumped AslHelp.Logging, AslHelp.Options and AslHelp.Results to 1.0.0-preview.1.
- Bumped AslHelp.Memory to 1.0.0-preview.2.
- Changed the offsets of a profile document to take a hex string with an uppercase prefix, such as `"0X10"`, as AslHelp.Options 1.0.0-preview.1 reads it.
- **Breaking:** Changed `UnrealGame.Attach`, `UnrealTarget.Detect` and the constructors of `ObjectReader`, `StructReader`, `FlatNameTable` and `PointerObjectArray` to take an `IMemory` instead of an `IMemoryReader`, because AslHelp.Memory renamed it.
- **Breaking:** Changed `UnrealTarget.Detect` to fail for a memory layout other than `MemoryLayouts.X64` and `MemoryLayouts.X86` instead of building the key from its pointer size.

## [1.0.0-preview.1] - 2026-12-02

### Added
- `AslHelp.Engines` with `IMemberPath`, the path contract an engine library implements. Its `Member`, `Item` and `Count` steps don't read the game, so `MemberPathError.IsShapeMismatch` is true on the first read that reaches a step that doesn't fit the classes of the game. A `Count` member after a collection reads the number of its items like `Count`. `CreateWatcher(ticks)` watches the value in the type the engine reads it as and `CreateWatcher<T>(ticks)` watches it as a `T`. `Read()` and `Read<T>()` read the value once without a watcher. `PathKey` is an index or key and `StructValue` is a struct by member name.
- `IWatcherSource` in `AslHelp.Engines` for an object that a host can create a watcher from.
- `AslHelp.Engines.Unreal` with `ObjectReader` and `StructReader` for reading names, objects and structs from Unreal Engine 3, 4 and 5 games. `FlatNameTable` reads a flat name table behind `INameTable` and `PointerObjectArray` reads a flat array of object pointers behind `IObjectArray`. They take the offsets as layout records. `UnrealGame.Attach` picks the reader of every other storage shape from the profile.
- The readers return `Result<T>`. A failed read has the address, the layout field to check and the cause in its message. `IObjectArray.Read` returns a failure in place of each pointer that doesn't read, so 1 unreadable block or chunk doesn't hide the objects behind it.
- `UnrealProfile` in `AslHelp.Engines.Unreal` is the profile of an `unreal3` or `unreal4` document of the `measure` tool. The catalog of `UnrealProfile.CreateCatalog` maps each document it adds and fails a document with missing offsets or globals with all of them in 1 message.
- `UnrealGame.Attach` finds the globals of a profile in a running game and builds the readers for its shapes. It fails when name 0 of the name table isn't `None`, because then the profile belongs to another build. A game that's still starting fails with an `AttachError` whose `IsNotReady` is true until its names read. `UnrealGame.GWorld` is the path that starts at the world. A `GWorld` or `GEngine` that isn't found doesn't fail attach. A read through it fails and searches the module again after 1 second. `Attach` takes an optional `Logger` of AslHelp.Logging for each global it finds and each route it tries. The globals that attach doesn't search, like `GWorld` and `GEngine`, log on the first read that needs them.
- `UnrealGame.ClassOf` returns the real class of an object and `UnrealGame.FindClass` finds a loaded class by name. `UnrealClass.FindProperty` finds a property on the class or one of its super classes. `FindClass` and `FindProperty` ignore case, but the exact name wins.
- `game.GWorld` is an `IMemberPath`. A read fails on a member the class doesn't have or on a wrong `T`. Each read looks the member up on the real class of the object and goes through an object pointer or into a struct by the kind of the property. The boxed `Watcher<object?>` of a path reads the value in the type of the property it finds at read time.
- Paths read the 9 number properties, `ByteProperty`, `BoolProperty` with bitfields, `EnumProperty`, `NameProperty`, `StrProperty` and the object properties. Paths also go into a `StructProperty`. A profile without the offsets of a kind still attaches and only reads of that kind fail.
- Paths read `ArrayProperty` as an array, `SetProperty` as a `HashSet<T>` and `MapProperty` as a `Dictionary<TKey, TValue>`. `Item(key)` goes into 1 element. `Count` and a `Count` member after a collection read the number of elements. A whole array fails above 1024 elements. A set or map fails above 1024 slots, used or free. A string fails above 512 characters.
- `WeakObjectProperty` reads as the `Address` of its object or 0 when the serial number of the item doesn't match. Before 4.11 it reads the serial numbers from the blocks of `GSerialNumberBlocksForDebugVisualizersRoot`, a global of the documents of those versions. `ProfileReader.ReadGlobalOrNull` reads a global that a document doesn't need to have.
- A `StructProperty` reads as a `StructValue` with its members by name, both from a boxed watcher and from `CreateWatcher<StructValue>(ticks)`. An array, a set or a map of structs reads each struct as a `StructValue` too. `LargeWorldCoordinatesRealProperty` reads as `double`.
- `UnrealGame.GEngine` is the path that starts at the engine object. A profile document needs `globals.GEngine`.
- `UnrealGame.FindPackage` and `GetPackages` find loaded packages. `UnrealPackage` has `FindClass` and `GetClasses`. `UnrealClass` gets `Properties`, `GetInstances` and `GetDerivedClasses`.
- `UnrealObject` is a live object from `GetInstances` with a `Path` that starts at it.
- `UnrealGame.FindSubsystem` returns the path that starts at the subsystem of a class in the subsystem map of the game instance on 4.22 or later.
- `ProfileCatalog<TProfile>` in `AslHelp.Engines` picks the profile document for a `ProfileTarget` of any engine. The engine passes its mapper and its version parser, which returns the numbers of a `ProfileVersion`. `Select` takes the newest listed minor at or below the major and the minor of the target, so every patch of a listed minor takes the document of that minor. Inside 1 minor, a listed version that matches the target in every part it lists wins, then the document added later, so a consumer document replaces a shipped document. `ProfileSelection.IsExact` is false for a lower minor, which comes with a `Warning`. `ProfileReader` reads the parts every document has for the mapper of an engine and fails a document with a root key that the reader and the mapper don't read or an unread offset in a type that misses an optional offset. A `releases` list next to `versions` is for people and has the release of each version. The reader only checks that it's a list of strings.
- `AslHelp.Engines.Unreal` ships the measured documents of 4.0 to 5.8 and UDK 2010-06 to 2015-02. `UnrealProfile.CreateCatalog` returns a catalog with them. The UDK documents list 3 and the engine build of each release under `versions`, like 3.7258, and the UDK releases under `releases`, like 2010-09. An `unreal3` document with a version that isn't 3 and a build fails.
- `UnrealTarget.Detect` reads the engine version from the executable and builds the key like `win-x64-shipping`. A caller can pass the version and the configuration instead. `UnrealTarget.ParseVersion` reads a version like 4.27.2 or 3.8225. An Unreal Engine 3 executable stamps its engine build, which reads as 3 and the build, so `Select` takes the nearest lower UDK document for a build that no document lists.
- `TickMemo<T>` in `AslHelp.Engines` keeps 1 value for 1 tick of 1 tick counter, so an engine can read the shared steps of paths once per tick.
- Path watchers with the same tick counter read the steps their paths share and the class of the object each step reaches once per tick, so 30 watchers under `GWorld.GameMode.Data` cost 39 reads per tick instead of 300. Paths built apart from the same root share them too. `FindSubsystem` returns the same path for the same class name. Each path keeps the paths its steps returned, so build paths once.

[Unreleased]: https://github.com/asl-help/AslHelp.Engines/compare/1.0.0-preview.5...HEAD
[1.0.0-preview.5]: https://github.com/asl-help/AslHelp.Engines/compare/1.0.0-preview.4...1.0.0-preview.5
[1.0.0-preview.4]: https://github.com/asl-help/AslHelp.Engines/compare/1.0.0-preview.3...1.0.0-preview.4
[1.0.0-preview.3]: https://github.com/asl-help/AslHelp.Engines/compare/1.0.0-preview.2...1.0.0-preview.3
[1.0.0-preview.2]: https://github.com/asl-help/AslHelp.Engines/compare/1.0.0-preview.1...1.0.0-preview.2
[1.0.0-preview.1]: https://github.com/asl-help/AslHelp.Engines/releases/tag/1.0.0-preview.1
