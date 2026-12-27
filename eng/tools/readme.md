# Tools

The tools in this folder test the libraries against real engines and don't ship. `fixtures` builds a small game on a real engine version with known values in its memory. We call that a fixture player. `measure` reads those players and writes a report and the profile documents that the libraries ship.

## Fixture players

### Usage

```
just fixtures --help
just fixtures build <toolchain> --help
just fixtures build <toolchain> <version> --output <folder>
```

| Argument | Value |
|---|---|
| `<toolchain>` | The toolchain that builds the players, `unreal3` or `unreal4`. |
| `<version>` | The toolchain version, written the way its release lists it. |
| `--output`, `-o` | The folder for the downloads, the install and the players. Required. |

`just fixtures` runs from your current folder, so a relative `--output` path starts there. If you don't use `just`, run `dotnet run --project eng/tools/AslHelp.Engines.Fixtures.Cli -- <arguments>` from the repo root.

1 version can have several players. The `build` command installs the toolchain once, builds all the players in 1 pass and checks that each one starts. Each player ends up in `<output>/<toolchain>-<version>-<hash>` and the command prints those folders at the end, 1 per line. A download that stops picks up where it left off on the next run.

Before the install, the `build` command checks that the drive has room for the install, the build and 20 GiB on top. A release doesn't have its size before its download, so an install that isn't there yet counts with the largest pinned install of its toolchain. When the drive is short, the command fails with the free and the needed space and doesn't remove anything.

### Cache

The `build` command can keep each player in a WebDAV folder. That way each player only gets built once and other machines just download it. Set these environment variables to turn the cache on:

| Variable | Value |
|---|---|
| `FIXTURES_DAV_URL` | The https URL of the WebDAV folder, without a query or fragment. Plain http only works for `localhost`. |
| `FIXTURES_DAV_USER` | The WebDAV user |
| `FIXTURES_DAV_TOKEN` | The app password for that user. The tool never prints it. |

A player's key comes from the toolchain name and the toolchain's inputs, like the player project and the build scripts. `<hash>` is the first 16 hex characters of the key. Each toolchain also declares a `BuildVersion`. Bump it when you change a build step in a way the other inputs don't show and every player gets built again.

A build uses the player folder if it exists and the store copy if it doesn't. It only builds what's missing from both. The store keeps each player as `players/<toolchain>/<version>/<hash>.tar.zst` with a `<hash>.json` manifest next to it. The manifest lists every input of the key, so you can see why 2 keys are different. It's also in the player folder as `manifest.json`.

### Unreal Engine 3

We build Unreal Engine 3 players with UDK, which is the free Unreal Engine 3 release.

```
just fixtures build unreal3 2015-02 --output ../fixtures
just fixtures-all unreal3 ../fixtures
```

`just fixtures-all` builds every pinned version of the toolchain, 1 at a time. Its exit code is the number of versions that failed to build or to delete their engine.

You need a Docker engine with Windows containers that your user can reach. The 1st build pulls `mcr.microsoft.com/windows/server:ltsc2025`, which is about 16 GB.

Pass the version the way the installer file name writes it, like `2015-02` or `2010-08-BETA`. `eng/fixtures/unreal3/releases.json` lists every pinned version. The build downloads the installer from the [`udkinstaller`](https://archive.org/details/udkinstaller) item into `<output>/downloads` and extracts it into `<output>/udk-<version>`, so nothing gets installed for the whole system. The compiler and the game server run in a container with that folder mounted. If a step finds that the extracted install is damaged, delete `<output>/udk-<version>` and build again.

Every pinned version from 2010-06-BETA on builds. The build refuses 2009-11-BETA because that engine needs PhysX installed on the machine.

#### Adding a UDK version

1. Copy the sha1 of `UDKInstall-<version>.exe` from https://archive.org/metadata/udkinstaller into `eng/fixtures/unreal3/releases.json`, keeping the versions in order.
2. Run the build command for it.

### Unreal Engine 4 and 5

```
just fixtures build unreal4 <version> --output <folder> [--arch x64|x86] [--config shipping|development]
```

Pass the version as `4.19`, `4.19.2` or `UE_4.19`. If you leave out `--arch` and `--config`, it builds every player of the version (see the table below). Their short forms are `-a` and `-c`.

We get the engines from Epic with [legendary](https://github.com/legendary-gl/legendary), pinned to 1 hotfix per minor version from 4.0 to 5.9. `eng/fixtures/unreal4/releases.json` lists them.

Before your 1st build:

1. Run `winget install astral-sh.uv`. uv gets Python 3.14 and legendary 0.21.1 on its own.
2. Run `just legendary auth` once. It opens the Epic login in your browser and legendary saves the login in `~/.config/legendary`.
3. Build the image. The players get built in a Windows image from `eng/fixtures/unreal4/image/Dockerfile` and the tool never builds it itself. Run a build and it fails with the command to run, like this:

```
docker build -t asl-help/unreal4-build:<tag> "<repo>\artifacts\bin\AslHelp.Engines.Fixtures.Cli\debug\build\unreal4\image"
```

The image needs Docker with Windows containers and about 40 GiB free under the Docker data root. Its tag is a hash of the image folder, so you need a new image whenever a file there changes.

Engines get installed to `<output>/engines/UE_<minor>`. All 38 engines take about 592 GiB together and the biggest one is 5.3 at 35 GiB, so the drive check counts 36 GiB for an engine that isn't installed yet, minus the files that a stopped install left for its resume. A build also needs 20 GiB of cook scratch, on top of the 20 GiB every build keeps free. `just fixtures-all unreal4` deletes each engine once the store has the players of its version, so it only needs room for 1 engine at a time. Without a store it keeps every engine. If long paths are off in Windows, keep `--output` at 28 characters or less.

The build runs the scripts in `eng/fixtures/unreal4/build` in containers of the image and writes each step's log to `<output>/unreal4-<version>-build/logs`. When a build fails it keeps that folder. The top of each script shows the `docker run` line for running the step by hand.

Each version's row in `releases.json` declares what's different for that version. "All 4" in the table means win-x64-shipping, win-x64-development, win-x86-shipping and win-x86-development. The 1st player in the list is the one that cooks.

| Versions | `players` | `editorFlags` | `packageFlags` | `pathPrepend` | `runtimes` | Toolset |
|---|---|---|---|---|---|---|
| 4.0 to 4.7 | win-x64-development, win-x86-shipping | `-rocket` | `-rocket -nobootstrapexe` | | image | VS2013 12.0 |
| 4.8 to 4.9 | all 4 | `-rocket` | `-rocket` | | image | VS2013 12.0 |
| 4.10 | all 4 | `-rocket` | `-rocket` | | image | VS2015 14.0 |
| 4.11 to 4.13 | all 4 | `-waitmutex` | | | image | VS2015 14.0 |
| 4.14 | all 4 | `-waitmutex` | | | image | VS2015 14.0 |
| 4.15 to 4.18 | all 4 | `-waitmutex` | | VS2017 14.16 `HostX64\x64` | image | VS2017 14.16 |
| 4.19 | all 4 | `-waitmutex` | | VS2017 14.16 `HostX64\x64` | engine | VS2017 14.16 |
| 4.20 to 4.21 | all 4 | `-waitmutex` | | | engine | VS2022 14.29 |
| 4.22 to 4.23 | all 4 | `-waitmutex` | | VS2017 14.16 `HostX64\x64` | engine | VS2017 14.16 |
| 4.24 | all 4 | `-waitmutex` | | | engine | VS2017 14.16 |
| 4.25 | all 4 | `-waitmutex` | | | image | VS2022 14.44 |
| 4.26 to 4.27 | all 4 | `-waitmutex` | | | image | VS2022 14.44 |
| 5.0 to 5.2 | win-x64-shipping, win-x64-development | `-waitmutex` | | | engine | VS2022 14.29 |
| 5.3 | win-x64-shipping, win-x64-development | `-waitmutex -CompilerVersion=14.38.33130` | `-skipbuildeditor -ubtargs=-CompilerVersion=14.38.33130` | | engine | VS2022 14.38 |
| 5.4 to 5.6 | win-x64-shipping, win-x64-development | `-waitmutex` | | | engine | VS2022 14.38 |
| 5.7 to 5.9 | win-x64-shipping, win-x64-development | `-waitmutex` | | | engine | VS2022 14.44 |

- `image`: the VC 2013 CRT, the newest VS2022 CRT and the DirectX June 2010 DLLs from the image.
- `engine`: `Engine/Binaries/ThirdParty/AppLocalDependencies/<Win64|Win32>`.
- Toolset: the VS and MSVC version that UBT picks from the image. It's also the linker version of the shipping exe.
- 5.3 sets its toolset on the command line because UBT 5.3 refuses the 14.29 toolset it would pick otherwise.

#### Adding an Unreal Engine version

1. Add a row to `eng/fixtures/unreal4/releases.json` with `version`, `app` (like `UE_4.19`), `build`, the `sha1` of the manifest, `installTags`, `players`, `editorFlags`, `packageFlags`, `pathPrepend` (or `null`) and `runtimes`. Add it to the table above too.
2. If the new engine is bigger than `UnrealEngine.EngineBytes`, raise that constant and the size in the text above, so the drive check still counts the biggest engine.
3. Run the build command for it.

## Measuring

```
just measure <engine> <players> --targets <file> --output <file> [--profiles <folder>]
```

| Argument | Value |
|---|---|
| `<engine>` | The engine's subcommand, `unreal3` or `unreal4`. `just measure <engine> --help` lists its options. |
| `<players>` | The folder with the players from `just fixtures build`. |
| `--targets`, `-t` | The file with the values to find. Each engine's own file is `eng/fixtures/<engine>/targets.json`. |
| `--output`, `-o` | The file to write the JSON report to. |
| `--profiles`, `-p` | The folder to write 1 profile document per group to. Leave it out to skip them. |

```
# The engine's own targets, run from the repo folder
just measure unreal4 <players> --targets eng/fixtures/unreal4/targets.json --output report.json

# A one-off lookup with your own file, like one-off.json
just measure unreal4 <players> --targets one-off.json --output report.json
```

```jsonc
// one-off.json
{
  "UGameEngine": { "$type": "layout", "members": { "GameInstance": {} } }
}
```

The command measures the players 1 at a time in version order. `unreal3` starts each player on your machine and reads its memory. `unreal4` only reads the PDB and the executable of each player, so it takes a few seconds per player.

If a player fails, its row gets the error and the run keeps going, but the command exits with 1 at the end.

### Report

The report lists 1 row per player under `players`:

```json
{
  "version": "2015-02",
  "engineVersion": "3.12791",
  "globals": {
    "GWorld": [
      "0x29D6984",
      "0x29E6244",
      "0x2A658D0"
    ]
  },
  "offsets": {
    "UObject": {
      "Outer": "0x28",
      "Name": "0x2C"
    }
  },
  "unmeasured": {}
}
```

- `engineVersion` is the version that the profile documents list for the player when it isn't `version`. A UDK player gets 3 and the engine build that its `UDK.exe` stamps, like `3.12791` for 2015-02, because the library reads that version from a game.
- `globals` lists RVAs in the executable for each global. It's a list because several statics can point at the same object.
- `offsets` lists the offset of each member under its type, using the engine's real names.
- `unmeasured` lists why each global or member wasn't found.

A failed row has `error` instead of the maps.

After `players` comes `groups`. 2 versions are in the same group when the offsets the libraries in `src/` read are the same in both. `unreal4` groups also have a `key` like `win-x64-shipping` because groups don't mix architectures or configurations. Their `shapes` map shows the layout of the types that changed across versions.

```json
"groups": [
  {
    "versions": [
      "2010-09",
      "2013-07",
      "2015-02"
    ],
    "offsets": {
      "UObject": {
        "Outer": "0x28",
        "Name": "0x2C"
      }
    },
    "routes": {
      "GWorld": {
        "routes": [
          {
            "forward": "8B 3D ???????? 45",
            "offset": 2,
            "tier": "strict",
            "versions": [
              "2010-09",
              "2015-02"
            ],
            "reached": {
              "2010-09": "0x29D6984",
              "2015-02": "0x2A658D0"
            }
          }
        ],
        "uncovered": {
          "2013-07": "No signature of the group reaches 1 RVA of the global."
        }
      }
    }
  }
]
```

Each group lists `routes` for the globals of its versions. A route finds a global with a signature search through the code of the executable and then reads the global from the operand at `offset`. Every route keeps at least 6 bytes unmasked, because a search at run time also reads the writable memory of the game, where a shorter pattern can match random data. `forward` uses the same format as the `forward` step of a `MemoryLocator` route in AslHelp.Memory, with `?` for the bytes of address operands and branch targets. When no such route covers a version, the search also masks the register of the load, 1 nibble at a time: first the low nibble of the REX prefix, as in `4? 8B 0D`, then the high nibble of the ModRM byte, as in `4? 8B ?D`, and last the whole ModRM byte. `tier` shows which of these masks a route uses: `strict` when the register stays unmasked, then `prefix`, `nibble` and `register` for the 3 steps. The log also lists the tier of each route and counts the routes and the versions of each tier after the groups. A route only counts for a version when every match in that version's image reaches the same RVA, which `reached` lists. An image with `DYNAMIC_BASE` and relocations gets a random base at run time, a multiple of 64 KiB, so the search counts the bytes of each relocated address that change with the base as any value: bytes 2 and 3 of a 32-bit address and bytes 2 to 5 of a 64-bit one. A route whose fixed bytes can overlap such a byte conflicts, because at some base it would match a second place or miss the global. A match that doesn't load an address at `offset`, like `8B 4D 08` for `8B ?D ????????`, makes the route conflict, because the library reads the bytes at `offset` of every match as an address without decoding the instruction. `uncovered` lists the reason for each version that no route covers.

### Profiles

The run also writes 1 JSON file per group when you pass `--profiles`. Each file has what an engine library needs to attach to a game of that group. The file name is `<engine>-<1st version>-<key>.json`, like `unreal4-4.18.3-win-x64-shipping.json`. A group without a key gets `<engine>-<1st version>.json`, like `unreal3-2010-09.json`. Use an empty folder because the run doesn't delete the files of an older run. `globals` has a locator per global in the JSON form that `MemoryLocator` in AslHelp.Memory reads. Each route of the report becomes 1 locator route, listed under the 1st version it covers. When the players of a group have an `engineVersion`, the document lists those under `versions`, each once, and the versions of the report under `releases`, like `3.7977` for both `2011-03-BETA` and `2011-03-BETA2`. The file name and the routes keep the versions of the report. The run fails when 2 documents of 1 key would list 1 version, because the library would pick 1 of them for the games of both. The library ships the documents of the measured players from `src/AslHelp.Engines.Unreal/Profiles`. A shipped document keeps its `globals` as long as they find the right address in every player of the document, so its patterns can differ from the ones of the last run.

```json
{
  "engine": "unreal4",
  "key": "win-x64-shipping",
  "versions": ["4.18.3", "4.19.2"],
  "shapes": { "FNameEntry": "indirect" },
  "offsets": { "UObjectBase": { "ClassPrivate": "0x10" } },
  "globals": {
    "GWorld": {
      "4.18.3": [{ "forward": "48 89 05 ???????? 0F 28 D6", "offset": 3 }, { "read": "global" }]
    }
  }
}
```

### Unreal Engine 3 targets

`eng/fixtures/unreal3/targets.json` lists the globals. The members aren't in the file because the search for each member is written in code.

```json
{
  "GWorld": {
    "$type": "objectSlot",
    "class": "World",
    "object": "TheWorld"
  }
}
```

| `$type` | Keys | Finds |
|---|---|---|
| `nameArray` | `firstNames` | The array that starts with these names. The file needs exactly 1 of these. |
| `objectArray` | | The array whose objects store their own position in it. The file needs exactly 1 of these. |
| `objectSlot` | `class`, `object` | Every static that points at an object of `class` or of a class that derives from it. `object` is optional and is the object's name in the name array. |

### Unreal Engine 4 and 5 targets

`eng/fixtures/unreal4/targets.json` lists what to report. Every target can have `from` and `until`. They're minor versions like `4.25` and include both ends.

| `$type` | Keys | Finds |
|---|---|---|
| `global` | `constructedType`, `constructedFrom`, `constructedUntil` | The public symbol with the target's name. Versions from `constructedFrom` to `constructedUntil` don't have that public, so for those the measurer takes the static that calls to the `constructedType` constructor pass as `this`. |
| `functionStatic` | `function` | The 1st address outside the code that the function reads and that doesn't have a public symbol. |
| `constant` | | The value of the compile-time constant whose C++ name is the target, like `Scope::Value`. The report lists it as `Value` under `Scope` next to the offsets. |
| `layout` | `members` | The size as `sizeof` and each member of the type with the target's name. A member can have its own `from` and `until`. `oldName` with `oldNameUntil` is the member's name in the PDBs up to that minor. A member decides the groups unless it has `"needed": false`. The size only decides them with `"sizeNeeded": true` on the type. |

If a type or member is inside its range but the PDB doesn't have it, the row fails. A type only shows up in a PDB when a fixture compile unit includes the full type and uses it, so add it to `eng/fixtures/unreal4/Source/Fixture/FixtureTypes.cpp`.
