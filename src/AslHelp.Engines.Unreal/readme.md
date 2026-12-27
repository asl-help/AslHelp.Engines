# AslHelp.Engines.Unreal

[![AslHelp.Engines.Unreal on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Engines.Unreal?label=AslHelp.Engines.Unreal)](https://www.nuget.org/packages/AslHelp.Engines.Unreal)

AslHelp.Engines.Unreal is a .NET library that reads names, objects, structs, properties and functions from Unreal Engine 3, 4 and 5 games. It ships the profile documents of 4.0 to 5.9 and UDK 2010-06 to 2015-02, so it picks the offsets for a game and finds its globals on its own.

## Install

```
dotnet add package AslHelp.Engines.Unreal
```

## Usage

### Attaching

`UnrealTarget.Detect` reads the engine version from the file version of the executable. The catalog of `UnrealProfile.CreateCatalog` picks the shipped document for that version and `UnrealGame.Attach` finds the globals of the document in the game:

```cs
var target = UnrealTarget.Detect(memory, module).Unwrap();
var selection = UnrealProfile.CreateCatalog().Select(target).Unwrap();

if (selection.Warning is { } warning)
{
    log(warning);
}

var game = UnrealGame.Attach(memory, module, selection.Profile).Unwrap();
```

- Every patch of a listed minor takes the document of that minor. A minor that no document lists takes the newest listed minor below it. Then `selection.IsExact` is false and `selection.Warning` has both versions.
- An Unreal Engine 3 version is 3 and the engine build that the executable stamps, like `3.7258` for UDK 2010-09. Pass that form for the version of an Unreal Engine 3 game too.
- The executables of 4.0 to 4.7 don't have a version stamp, so pass the version as shown below.
- A development build doesn't have its configuration in the name of its executable, so pass `UnrealConfiguration.Development` for it as shown below.
- `Attach` reads name 0, which is `None` in every build, and fails when it isn't, because the document of another build can still find the globals. A game that's still starting fails with an `AttachError` whose `IsNotReady` is true until its names read, so attach again a little later then. A read through `GWorld` or `GEngine` fails until the game sets them.
- Pass a `Logger` of AslHelp.Logging as the last argument of `Attach` to log each global it finds and each route it tries. The globals that attach doesn't search, like `GWorld` and `GEngine`, log on the first read that needs them.

To pass the version or the configuration, or to add your own documents:

```cs
var catalog = UnrealProfile.CreateCatalog();
catalog.AddFile("my-game.json").Unwrap();

var target = UnrealTarget.Detect(memory, module, version: "4.27.2", configuration: UnrealConfiguration.Development).Unwrap();
var selection = catalog.Select(target).Unwrap();
var game = UnrealGame.Attach(memory, module, selection.Profile).Unwrap();
```

A document you add wins over a shipped document for the minors it lists, unless the shipped document lists the exact version of the game and yours lists another patch. A version without its patch, like 4.27, matches every patch of its minor.

### Watching values

A path starts at a global like `game.GWorld` and goes into a member with each step:

```cs
var data = game.GWorld.Member("AuthorityGameMode").Member("FixtureData");

var hp = data.Member("Hp").CreateWatcher<int>(ticks);
var x = data.Member("Coord").Member("X").CreateWatcher<int>(ticks);
var anyHp = data.Member("Hp").CreateWatcher(ticks);
```

- `ticks` is the `ITickCounter` of your host. Watchers with the same counter read the steps their paths share once per tick, so give all of them the same counter.
- A step doesn't read the game. A typo or a wrong `T` fails the first read, with a `MemberPathError` whose `IsShapeMismatch` is true.
- `Member(name)` goes through an object pointer or into a struct, picked by the kind of the property. It looks the member up on the real class of the object, so a member that only a derived class has works too.
- `Item("Is Dead?")` after an object or a struct reads the member of that name like `Member`, for a Blueprint member whose name has a space.
- `CreateWatcher<T>(ticks)` creates a watcher of `T` and `CreateWatcher(ticks)` creates a `Watcher<object?>` with the value in the type from the table below.
- `Read()` and `Read<T>()` read the value once without a watcher.
- Each path keeps the paths its steps returned, so build your paths once and not on each tick.

| Property | Type of the value |
|---|---|
| `Int8Property`, `Int16Property`, `IntProperty`, `Int64Property` | `sbyte`, `short`, `int`, `long` |
| `ByteProperty` (also `TEnumAsByte`), `UInt16Property`, `UInt32Property`, `UInt64Property` | `byte`, `ushort`, `uint`, `ulong` |
| `FloatProperty`, `DoubleProperty`, `LargeWorldCoordinatesRealProperty` | `float`, `double`, `double` |
| `BoolProperty` (also bitfields) | `bool` |
| `EnumProperty` | the type of its underlying property, like `byte` |
| `NameProperty`, `StrProperty` | `string`, a name with its number like `Actor_4` |
| `ObjectProperty`, `ClassProperty`, `ComponentProperty`, `ObjectPtrProperty`, `ClassPtrProperty` | `Address`, a path goes on through it |
| `WeakObjectProperty` | `Address` or 0 when the object is gone. A path goes on through it |
| `StructProperty` | `StructValue` with each member by name, like `pos["X"]`. A path also goes on into it, like `Member("X")`. For a value that changes every frame, `Member("X")` with `CreateWatcher<float>` reads 1 member without allocating |
| `ArrayProperty` | an array of the element type, like `int[]` or `StructValue[]` |
| `SetProperty` | `HashSet<T>` of the element type |
| `MapProperty` | `Dictionary<TKey, TValue>` |

After a collection, an index or key goes into 1 element and `Count` or `Member("Count")` reads the number of elements:

```cs
var second = data.Member("IntArray").Item(1).CreateWatcher<int>(ticks);
var two = data.Member("Dict").Item("two").CreateWatcher<int>(ticks);
var items = data.Member("Items").Count.CreateWatcher<int>(ticks);
```

A set of objects and a map keyed by objects only read whole, because a key can't be an address.

Any other kind fails with the property and its class, like `TextProperty`. A read fails on a string with more than 512 characters and on a whole collection with more than 1024 elements or slots.

### Roots and lookups

`GEngine`, an object and a subsystem start paths too:

```cs
var engineHp = game.GEngine.Member("GameViewport").Member("World").Member("AuthorityGameMode").Member("FixtureData").Member("Hp");

var item = game.FindPackage("/Script/Fixture").Unwrap().FindClass("FixtureItem").Unwrap().GetInstances().Unwrap()[0];
var itemName = item.Path.Member("ItemName").CreateWatcher<string>(ticks);

var subsystem = game.FindSubsystem("MySubsystem").Unwrap();
var score = subsystem.Member("Score").CreateWatcher<int>(ticks);

var entry = game.FindClass("Actor").Unwrap().FindFunction("K2_GetActorLocation").Unwrap().Entry.Unwrap();
```

- `GEngine` starts at the engine object like `GWorld` at the world.
- `FindPackage` takes a path like `/Script/Engine`, or a bare name like `Engine` on Unreal Engine 3. A package has `FindClass` and `GetClasses`. A class has `FindProperty`, `Properties`, `FindFunction`, `Functions`, `GetInstances` and `GetDerivedClasses`. Names are case-sensitive. A game keeps the first spelling the engine registers for a name, so a build can list `position` where another build or its source lists `Position`. `Properties` and `Functions` of a class list the spelling of the running game.
- `FindSubsystem` returns the path that starts at a subsystem of the game instance. It needs a document of 4.22 or later.
- `Entry` is the address of the code that runs when Blueprint or UnrealScript calls the function. A plain C++ call doesn't go through it.
- `Entry` fails for a script function, because all script functions share 1 entry in the engine. It also fails for a native function whose code pointer is 0.
- The linker can fold functions with the same code into 1, so a patch at `Entry` can change another function too.
- `FindFunction` and `Functions` need `UFunction.FunctionFlags` and `UFunction.Func` in the profile document and fail with the missing ones otherwise.
- `World` doesn't have any reflected properties on Unreal Engine 3, so start at `GEngine` or at an object from `GetInstances` on that engine.
- `UnrealGame` keeps each class and package after the first read, so use it from 1 thread at a time.

## License

[0BSD](https://github.com/asl-help/AslHelp.Engines/blob/main/license.md)
