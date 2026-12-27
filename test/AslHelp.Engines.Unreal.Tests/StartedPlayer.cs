using AslHelp.Memory;
using AslHelp.Memory.Remote;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;

namespace AslHelp.Engines.Unreal.Tests;

/// <summary>
///     Runs 1 player process of the live tests with the memory of its executable module.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class StartedPlayer : IDisposable
{
    private const int MaxStarts = 3;
    private const string ReadyFileName = "FixtureReady.txt";

    private static readonly TimeSpan _readyPollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan _readyTimeout = TimeSpan.FromMinutes(2);

    private readonly Action? _beforeStart;
    private readonly Func<DateTime, bool> _isReady;
    private readonly string _moduleName;
    private readonly string _readyName;
    private readonly ProcessStartInfo _startInfo;

    private RemoteProcessMemory _memory;
    private MemoryModule _module;
    private Process _process;
    private bool _stopped;

    /// <summary>
    ///     Starts the player and waits for its ready file.
    /// </summary>
    /// <param name="executablePath">The path of the executable of the player.</param>
    public StartedPlayer(string executablePath)
        : this(
            new ProcessStartInfo(executablePath, "-nullrhi -nosound") { UseShellExecute = false },
            beforeStart: null,
            started => HasReadyFile(Path.Combine(Path.GetDirectoryName(executablePath)!, ReadyFileName), started),
            ReadyFileName)
    {
    }

    /// <summary>
    ///     Starts the player with <paramref name="startInfo"/> and waits until <paramref name="isReady"/> returns <see langword="true"/>.
    /// </summary>
    /// <param name="startInfo">The start info of the player.</param>
    /// <param name="beforeStart">The step before each start, like the delete of the log of an earlier run, or <see langword="null"/>.</param>
    /// <param name="isReady">The check of whether the player that started at the given time is ready.</param>
    /// <param name="readyName">The name of what shows that the player is ready, for the message of a failed start.</param>
    public StartedPlayer(ProcessStartInfo startInfo, Action? beforeStart, Func<DateTime, bool> isReady, string readyName)
    {
        _startInfo = startInfo;
        _beforeStart = beforeStart;
        _isReady = isReady;
        _readyName = readyName;
        _moduleName = Path.GetFileName(startInfo.FileName);
        (_process, _memory, _module) = Open();
    }

    /// <summary>
    ///     Runs a test on the memory and the module of the player, after a new start when an earlier test left the player exited.
    /// </summary>
    /// <remarks>
    ///     Warns about the new start, because the exit can hide a crash in that earlier test.
    /// </remarks>
    /// <param name="test">The test.</param>
    public void Run(Action<RemoteProcessMemory, MemoryModule> test)
    {
        // Start again after a start that failed too, because that start left the player stopped.
        if (_stopped || _process.HasExited)
        {
            Assert.Warn("The player exited after an earlier test, so this test starts it again.");
            Dispose();
            (_process, _memory, _module) = Open();
            _stopped = false;
        }

        test(_memory, _module);
    }

    /// <summary>
    ///     Kills the player.
    /// </summary>
    public void Dispose()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _memory.Dispose();
        Stop(_process);
    }

    // Skip the kill of a player that already exited, because Kill throws for it on .NET Framework.
    private static void Stop(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill();
        }

        process.WaitForExit();
        process.Dispose();
    }

    // Check for a ready file written after the start, because the file of an earlier run stays next to the executable.
    private static bool HasReadyFile(string readyPath, DateTime started)
    {
        return File.Exists(readyPath) && File.GetLastWriteTimeUtc(readyPath) >= started;
    }

    // Kill the player when its memory or its module doesn't open, because nothing else has the process then.
    private (Process Process, RemoteProcessMemory Memory, MemoryModule Module) Open()
    {
        var process = Start();
        RemoteProcessMemory? memory = null;

        try
        {
            memory = RemoteProcessMemory.Open(process).Unwrap();

            return (process, memory, memory.GetModule(_moduleName).Unwrap());
        }
        catch
        {
            memory?.Dispose();
            Stop(process);

            throw;
        }
    }

    // Start again up to 3 times, because another test run can use the same player.
    private Process Start()
    {
        for (int attempt = 1; ; attempt++)
        {
            _beforeStart?.Invoke();

            var started = DateTime.UtcNow;
            var process = Process.Start(_startInfo)!;

            if (WaitUntilReady(process, started))
            {
                return process;
            }

            string message = process.HasExited
                ? $"The player exited before {_readyName} showed up, {MaxStarts} starts."
                : $"{_readyName} didn't show up within {_readyTimeout}, {MaxStarts} starts.";

            Stop(process);
            Assert.That(attempt, Is.LessThan(MaxStarts), message);
        }
    }

    // Return false when the player exits before it's ready or isn't ready in time.
    private bool WaitUntilReady(Process process, DateTime started)
    {
        var clock = Stopwatch.StartNew();

        while (!_isReady(started))
        {
            if (process.HasExited || clock.Elapsed > _readyTimeout)
            {
                return false;
            }

            Thread.Sleep(_readyPollInterval);
        }

        return true;
    }
}
