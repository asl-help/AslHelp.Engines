using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Tests;

// Returns 1 value of each kind and fails for the player folders the test lists, because a real measurer needs a running engine.
internal sealed class FakeMeasurer(params string[] failing) : IEngineMeasurer
{
    public int Measured { get; private set; }

    public string Name => "engine";

    public IReadOnlyList<Option> Options => [];

    public string? TargetsError { get; init; }

    public string? TargetsPath { get; private set; }

    public Result LoadTargets(string targetsPath)
    {
        TargetsPath = targetsPath;

        return TargetsError is null ? Result.Ok() : new MeasureError(TargetsError);
    }

    public IReadOnlyList<PlayerFolder> SelectPlayers(IReadOnlyList<PlayerFolder> players, ParseResult parseResult, ILogger logger)
    {
        return players;
    }

    public string? GroupOf(string version)
    {
        return null;
    }

    public bool IsNeeded(string type, string member)
    {
        return true;
    }

    public Task<Result<PlayerMeasurement>> MeasureAsync(PlayerFolder player, ILogger logger, CancellationToken cancellationToken)
    {
        Measured++;

        if (Array.Exists(failing, player.Directory.EndsWith))
        {
            return Task.FromResult<Result<PlayerMeasurement>>(new MeasureError("The player did not start."));
        }

        return Task.FromResult<Result<PlayerMeasurement>>(new PlayerMeasurement(
            new Dictionary<string, IReadOnlyList<uint>> { ["Global"] = [0x100, 0x200] },
            new Dictionary<string, int> { ["Type.Member"] = 40 },
            new Dictionary<string, string> { ["Type.Other"] = "Not found." },
            Path.Combine(player.Directory, "missing.exe")));
    }
}
