using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Engines.Measuring.Cli.Targets;

/// <summary>
///     Reads the targets of any engine from its <c>targets.json</c>, an object of targets by name.
/// </summary>
/// <remarks>
///     Checks the rules that every engine has (an object with targets, no null target and no blank name) and leaves the rest to the engine.
/// </remarks>
internal static class TargetsFile
{
    /// <summary>
    ///     Reads the file <paramref name="path"/> in the format of <c>targets.json</c>.
    /// </summary>
    /// <typeparam name="TTarget">The type of a target.</typeparam>
    /// <param name="path">The path of the file.</param>
    /// <param name="typeInfo">The generated type info of the targets by name.</param>
    /// <param name="validate">Checks the rules of the engine on targets that passed the common checks, with the path for the messages.</param>
    /// <returns>
    ///     The targets by name or a failure with <paramref name="path"/> when the file doesn't read or is not a valid set of targets.
    /// </returns>
    public static Result<IReadOnlyDictionary<string, TTarget>> ReadFile<TTarget>(
        string path,
        JsonTypeInfo<Dictionary<string, TTarget>> typeInfo,
        Func<IReadOnlyDictionary<string, TTarget>, string, Result> validate)
    {
        try
        {
            using var json = File.OpenRead(path);

            return Read(json, path, typeInfo, validate);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new MeasureError(SR.FormatFileUnreadable(path, exception.Message));
        }
    }

    /// <summary>
    ///     Reads targets in the format of <c>targets.json</c>.
    /// </summary>
    /// <typeparam name="TTarget">The type of a target.</typeparam>
    /// <param name="json">The UTF-8 JSON object of targets by name.</param>
    /// <param name="path">The path of the file for the messages.</param>
    /// <param name="typeInfo">The generated type info of the targets by name.</param>
    /// <param name="validate">Checks the rules of the engine on targets that passed the common checks, with the path for the messages.</param>
    /// <returns>
    ///     The targets by name or a failure with <paramref name="path"/> when the file is not an object of targets, does not have any targets,
    ///     a target is null or has a blank name or <paramref name="validate"/> fails.
    /// </returns>
    public static Result<IReadOnlyDictionary<string, TTarget>> Read<TTarget>(
        Stream json,
        string path,
        JsonTypeInfo<Dictionary<string, TTarget>> typeInfo,
        Func<IReadOnlyDictionary<string, TTarget>, string, Result> validate)
    {
        Dictionary<string, TTarget>? targets;

        try
        {
            targets = JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            // Catch NotSupportedException too, because a target of an abstract type without a type key throws it.
            return new MeasureError(SR.FormatTargetsInvalid(path, exception.Message));
        }

        if (targets is null or { Count: 0 })
        {
            return new MeasureError(SR.FormatTargetsEmpty(path));
        }

        foreach ((string name, var target) in targets)
        {
            // Check for null, because the nullable annotations of the parse do not reach the values of a dictionary.
            if (target is null)
            {
                return new MeasureError(SR.FormatTargetsNull(path, name));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                return new MeasureError(SR.FormatTargetsBlankName(path));
            }
        }

        return validate(targets, path).And(Result.Ok<IReadOnlyDictionary<string, TTarget>>(targets));
    }
}
