using AslHelp.Memory;
using AslHelp.Memory.Patching;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Threading;

namespace AslHelp.Engines.Unreal.Tests;

/// <summary>
///     Counts the calls of the function that the fixture calls each time it lowers <c>Hp</c>, for the live tests that patch a player.
/// </summary>
internal static class PatchedCalls
{
    private const int HpPerCall = 5;
    private const int JumpLength = 5;
    private const int MaxTries = 10;

    private static readonly TimeSpan _settleTime = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan _waitTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     Checks that 2 counted calls take more than 1.5 seconds and that <c>Hp</c> drops by 5 for each counted call. Then takes the patch
    ///     out and checks that the original code is back and that the player still runs.
    /// </summary>
    /// <param name="memory">The memory of the player.</param>
    /// <param name="entry">The entry of the function.</param>
    /// <param name="hp">The path of <c>Hp</c>.</param>
    public static void AssertCountsCalls(IMemoryPatcher memory, Address entry, IMemberPath hp)
    {
        byte[] original = ReadCode(memory, entry);

        using (PatchSession session = new(memory))
        {
            var counter = session.CountCalls(entry).Unwrap();
            var first = ReadCountAndHp(counter, hp);

            WaitForCount(counter, first.Count + 1);
            var clock = Stopwatch.StartNew();
            WaitForCount(counter, first.Count + 3);
            var twoCalls = clock.Elapsed;

            var last = ReadCountAndHp(counter, hp);

            // Check only that the calls don't come too fast, because the game time of a player runs slower than the clock on a busy machine.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(twoCalls.TotalSeconds, Is.GreaterThan(1.5));
                Assert.That(first.Hp - last.Hp, Is.EqualTo(HpPerCall * (int)(last.Count - first.Count)));
            }
        }

        // Compare the code too, because the player also keeps running with the patch still in.
        Assert.That(ReadCode(memory, entry), Is.EqualTo(original), "The patch is still at the entry.");
        AssertStillRuns(hp);
    }

    // Wait until Hp drops twice, because UDK lowers it before the call and only the 2nd drop shows that the restored function returned.
    // Each read of Hp fails when the process has exited.
    private static void AssertStillRuns(IMemberPath hp)
    {
        int restoredHp = hp.Read<int>().Unwrap();
        bool droppedTwice = SpinWait.SpinUntil(() => hp.Read<int>().Unwrap() <= restoredHp - (2 * HpPerCall), _waitTimeout);

        Assert.That(droppedTwice, Is.True, $"Hp didn't drop twice within {_waitTimeout} after the patch was taken out.");
    }

    // Read the bytes that the jump of a patch overwrites.
    private static byte[] ReadCode(IMemoryPatcher memory, Address entry)
    {
        byte[] code = new byte[JumpLength];
        memory.Read(entry, code).Unwrap();

        return code;
    }

    // Read Hp between 2 equal counts with a wait on both sides, because Unreal Engine 4 and 5 lower Hp a moment after the counted call
    // and UDK lowers it a moment before. The calls are at least 1 second apart, so a try right after a call has time for both waits.
    private static (ulong Count, int Hp) ReadCountAndHp(CallCounter counter, IMemberPath hp)
    {
        for (int attempt = 1; ; attempt++)
        {
            ulong count = counter.ReadCount().Unwrap();
            Thread.Sleep(_settleTime);
            int value = hp.Read<int>().Unwrap();
            Thread.Sleep(_settleTime);

            if (counter.ReadCount().Unwrap() == count)
            {
                return (count, value);
            }

            Assert.That(attempt, Is.LessThan(MaxTries), $"The count changed during each of {MaxTries} reads of Hp.");
        }
    }

    private static void WaitForCount(CallCounter counter, ulong count)
    {
        bool reached = SpinWait.SpinUntil(() => counter.ReadCount().Unwrap() >= count, _waitTimeout);

        Assert.That(reached, Is.True, $"The function wasn't called {count} times within {_waitTimeout}.");
    }
}
