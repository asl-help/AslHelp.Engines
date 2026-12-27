using AslHelp.Engines.Unreal.Properties;

namespace AslHelp.Engines.Unreal.Structs;

/// <summary>
///     Represents the offsets inside a function.
/// </summary>
/// <param name="FunctionFlags">The offset of the flags.</param>
/// <param name="Func">The offset of the pointer to the code.</param>
internal sealed record FunctionLayout(
    int FunctionFlags,
    int Func)
{
    /// <summary>
    ///     Reads the offsets from a profile document.
    /// </summary>
    /// <param name="profile">The offsets of the document.</param>
    /// <returns>
    ///     The layout or a failure with the path of each offset that the document doesn't have.
    /// </returns>
    public static Result<FunctionLayout> Read(KindProfile profile)
    {
        var offsets = profile.For("functions");

        return offsets.Finish(new FunctionLayout(offsets.Read("UFunction", "FunctionFlags"), offsets.Read("UFunction", "Func")));
    }
}
