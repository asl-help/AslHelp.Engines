# AslHelp.Engines

This repo contains the .NET libraries that read game engines from memory and the tools we use to test them. Each library is its own package:

| Package | What it has | Depends on |
|---|---|---|
| [![AslHelp.Engines on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Engines?label=AslHelp.Engines)](https://www.nuget.org/packages/AslHelp.Engines) | [member paths and profile catalogs](src/AslHelp.Engines/readme.md) that every engine library shares | AslHelp.Memory, AslHelp.Options, AslHelp.Results, System.Memory, System.Text.Json |
| [![AslHelp.Engines.Unreal on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Engines.Unreal?label=AslHelp.Engines.Unreal)](https://www.nuget.org/packages/AslHelp.Engines.Unreal) | [reads of Unreal Engine 3, 4 and 5 games](src/AslHelp.Engines.Unreal/readme.md) with the profile documents of 4.0 to 5.8 and UDK | AslHelp.Engines, AslHelp.Logging, AslHelp.Memory, AslHelp.Results, System.Memory, System.Text.Json |

## Tools

`fixtures` builds a small game on a real engine version with known values in its memory, which we call a fixture player. `measure` reads those players and writes the profile documents that the libraries ship. [eng/tools/readme.md](eng/tools/readme.md) shows how to run both.

## Contributing

You need the .NET SDK version from `global.json` and [just](https://github.com/casey/just). `just check` runs the checks CI runs: the encoding check, the format check, the build and the tests.

```
just check
```

The tools, the `net4.8.1` tests and the live tests only run on Windows. The other library tests also run on Linux.

## License

[0BSD](license.md)
