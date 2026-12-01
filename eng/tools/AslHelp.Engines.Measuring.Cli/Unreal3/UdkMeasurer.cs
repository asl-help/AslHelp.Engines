using AslHelp.Engines.Fixtures.Unreal3;
using AslHelp.Engines.Unreal;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Measures the players that UDK built.
/// </summary>
internal sealed class UdkMeasurer : IEngineMeasurer
{
    // Keeps the globals that replace targets.json, because the tests measure their own lists.
    private readonly IReadOnlyDictionary<string, UdkTarget>? _replacementTargets;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UdkMeasurer"/> class that finds the globals of <c>targets.json</c>.
    /// </summary>
    public UdkMeasurer()
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="UdkMeasurer"/> class that finds <paramref name="targets"/> instead of the
    ///     globals of <c>targets.json</c>.
    /// </summary>
    /// <param name="targets">The globals to find by name.</param>
    public UdkMeasurer(IReadOnlyDictionary<string, UdkTarget> targets)
    {
        _replacementTargets = targets;
    }

    /// <inheritdoc/>
    public string Name => "unreal3";

    /// <inheritdoc/>
    public IReadOnlyList<Option> Options => [];

    /// <summary>
    ///     Gets the globals to find, which <see cref="LoadTargets"/> sets.
    /// </summary>
    public IReadOnlyDictionary<string, UdkTarget> Targets { get; private set; } = new Dictionary<string, UdkTarget>();

    /// <inheritdoc/>
    public Result LoadTargets()
    {
        var read = _replacementTargets is null ? UdkTargets.ReadEmbedded() : Result.Ok(_replacementTargets);

        if (!read.TryUnwrap(out var targets, out var error))
        {
            return error;
        }

        Targets = targets;

        return Result.Ok();
    }

    /// <inheritdoc/>
    public IReadOnlyList<PlayerFolder> SelectPlayers(IReadOnlyList<PlayerFolder> players, ParseResult parseResult, ILogger logger)
    {
        return players;
    }

    /// <inheritdoc/>
    public string? GroupOf(string version)
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsNeeded(string type, string member)
    {
        return true;
    }

    /// <inheritdoc/>
    public async Task<Result<PlayerMeasurement>> MeasureAsync(PlayerFolder player, ILogger logger, CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();

        using var server = await UdkPlayer.StartAsync(player.Directory, cancellationToken).ConfigureAwait(false);

        if (!RemoteProcessMemory.Open(server.Process).TryUnwrap(out var memory, out var openError))
        {
            return openError;
        }

        using (memory)
        {
            var startup = Stopwatch.GetElapsedTime(started);
            logger.ServerReady(startup.TotalSeconds);

            var measurement = Measure(memory, player.Directory, logger, cancellationToken);

            // Fail the row, because the members of a server that dies during the searches end up in unmeasured with the wrong reason.
            // Put the exit first, because a dead server does not have a module and its sections read as zeros, which fail the search.
            return server.Process.HasExited
                ? new MeasureError(UdkSR.FormatPlayerExitedDuringMeasurement(server.Process.ExitCode), measurement.Error)
                : measurement;
        }
    }

    private Result<PlayerMeasurement> Measure(RemoteProcessMemory memory, string playerDirectory, ILogger logger, CancellationToken cancellationToken)
    {
        if (!memory.GetModule(UdkInstall.ExecutableName).TryUnwrap(out var module, out var moduleError))
        {
            return new MeasureError(UdkSR.FormatModuleNotLoaded(UdkInstall.ExecutableName, moduleError.Message));
        }

        // Read the engine version from the stamp of the server through the library, so the documents list the version that the library
        // detects for a game of the same build.
        if (!UnrealTarget.Detect(memory, module).TryUnwrap(out var target, out var targetError))
        {
            return new MeasureError(UdkSR.FormatEngineBuildUnreadable(UdkInstall.ExecutableName, targetError.Message));
        }

        var moduleBase = module.Range.Start;
        string executablePath = Path.Combine(playerDirectory, UdkInstall.ServerPath);

        if (!UdkSections.Read(executablePath, memory, moduleBase).TryUnwrap(out var sections, out var error))
        {
            return error;
        }

        int sectionBytes = sections.Sum(static section => section.Bytes.Length);
        logger.SectionsRead(sections.Count, sectionBytes);

        return UdkMeasurement.Measure(memory, moduleBase, sections, Targets, executablePath, logger, cancellationToken)
            .Map(measurement => measurement with { EngineVersion = target.Version.Text });
    }
}
