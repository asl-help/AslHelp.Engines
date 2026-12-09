using AslHelp.Engines.Measuring.Cli.Targets;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Unreal3;

/// <summary>
///     Reads the UDK targets from <c>targets.json</c>.
/// </summary>
internal static class UdkTargets
{
    private const int LeastFirstNames = 2;

    /// <summary>
    ///     Reads the file <paramref name="path"/> in the format of <c>targets.json</c>.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    ///     The targets by global or a failure with <paramref name="path"/> when the file doesn't read
    ///     or breaks a rule that <see cref="Read(Stream, string)"/> checks.
    /// </returns>
    public static Result<IReadOnlyDictionary<string, UdkTarget>> ReadFile(string path)
    {
        return TargetsFile.ReadFile(path, UdkTargetContext.Default.DictionaryStringUdkTarget, Validate);
    }

    /// <summary>
    ///     Reads targets in the format of <c>targets.json</c>.
    /// </summary>
    /// <param name="json">The UTF-8 JSON object of targets by global, each with <c>$type</c>.</param>
    /// <param name="path">The path of the file for the messages.</param>
    /// <returns>
    ///     The targets by global or a failure with <paramref name="path"/> when the file is not an object of targets or does not have any targets,
    ///     a target is null, has a blank name, lacks a key, has an unknown key, an unknown type or a blank value, a global appears twice,
    ///     the name array has too few first names or the file does not have exactly 1 name array and 1 object array.
    /// </returns>
    public static Result<IReadOnlyDictionary<string, UdkTarget>> Read(Stream json, string path)
    {
        return TargetsFile.Read(json, path, UdkTargetContext.Default.DictionaryStringUdkTarget, Validate);
    }

    /// <summary>
    ///     Refuses what the parse cannot refuse, so a bad file fails before the 1st player starts.
    /// </summary>
    /// <param name="targets">The targets by global, none of them null.</param>
    /// <param name="path">The path of the file for the messages.</param>
    /// <returns>
    ///     A failure when a target breaks a rule of the file.
    /// </returns>
    private static Result Validate(IReadOnlyDictionary<string, UdkTarget> targets, string path)
    {
        foreach ((string global, var target) in targets)
        {
            if (HasBlankValue(target))
            {
                return new MeasureError(SR.FormatTargetsBlankValue(path, global));
            }

            if (target is UdkNameArrayTarget { FirstNames.Count: < LeastFirstNames })
            {
                return new MeasureError(UdkSR.FormatTargetsFewFirstNames(path, global, LeastFirstNames));
            }
        }

        if (targets.Values.OfType<UdkNameArrayTarget>().Count() != 1)
        {
            return new MeasureError(UdkSR.FormatTargetsNeedsOneNameArray(path));
        }

        // Require the object array too, because the search for every member and slot starts from it.
        if (targets.Values.OfType<UdkObjectArrayTarget>().Count() != 1)
        {
            return new MeasureError(UdkSR.FormatTargetsNeedsOneObjectArray(path));
        }

        return Result.Ok();
    }

    private static bool HasBlankValue(UdkTarget target)
    {
        return target switch
        {
            // Check for null too, because the nullable annotations of the parse do not reach the items of a list.
            UdkNameArrayTarget nameArray => nameArray.FirstNames.Any(string.IsNullOrWhiteSpace),
            UdkObjectSlotTarget slot => string.IsNullOrWhiteSpace(slot.Class) || (slot.Object is { } name && string.IsNullOrWhiteSpace(name)),
            _ => false,
        };
    }
}
