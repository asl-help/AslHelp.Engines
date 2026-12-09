using System;
using System.IO;

namespace AslHelp.Engines.Measuring.Cli.Tests;

/// <summary>
///     Gets the paths of the targets files that the test project copies to its output folder.
/// </summary>
internal static class TestTargets
{
    /// <summary>
    ///     Gets the full path of the copy of <c>eng/fixtures/unreal3/targets.json</c>.
    /// </summary>
    public static string Unreal3 { get; } = Path.Combine(AppContext.BaseDirectory, "targets", "unreal3", "targets.json");

    /// <summary>
    ///     Gets the full path of the copy of <c>eng/fixtures/unreal4/targets.json</c>.
    /// </summary>
    public static string Unreal4 { get; } = Path.Combine(AppContext.BaseDirectory, "targets", "unreal4", "targets.json");
}
