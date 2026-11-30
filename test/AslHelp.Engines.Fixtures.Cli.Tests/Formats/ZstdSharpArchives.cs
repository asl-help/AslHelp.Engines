namespace AslHelp.Engines.Fixtures.Cli.Tests.Formats;

/// <summary>
///     Provides archives that ZstdSharp.Port 0.9.1 packed at level 3 with a checksum over a PAX tar, as base64, because the
///     store copies of the players that exist already were packed that way.
/// </summary>
internal static class ZstdSharpArchives
{
    /// <summary>
    ///     Represents the archive of a folder with an empty folder, a folder with a subfolder, 2 files, an empty file and a file
    ///     whose name is 124 chars long. Each entry has a PAX extended header. Every file and folder has the time
    ///     2020-01-02 03:04:05 UTC.
    /// </summary>
    public const string WithEveryEntryKind = """
        KLUv/QRYFQwAwo4qHmBH3AbV6PSjUb/WiBRIcGDwAhOyu7s3By4gSgSCBG0thrn9thbr69VnL6YOtFUpySF1Hy/b0whEtUYxychH
        /q84nOZwmmN+1WIwaYBZyhO6xcw7JjkI5nRP8Rr7fKy6Cf30d7TKvJjnPPTv9v8TVlEToHvPoJakLelIKJhClHVIBq1gUQaCZhQk
        xB8xozXOk9By94/7/1fl/0dEUeDCHtEwhRgq4DEECiJQqMGlU1Zhm3oMawADERERCuwSYDA4DMQwDAEMETAENMEzBBFD8BEDEWAk
        RvUD/8twH2DoWDk4wCngMuMR+2VocvvCV2MdHkHBsQGrVR5AZo3dr7OAOsfqs8muiVTUspv40LG2ARrwEozZZ20O8AaBHHA3xho/
        T3FoDTI9gGLIsacdwYC3I0sNgFsTmDAOsEEDMCGg91o0IEKcHjeJkmAEsmSu9fNUVpvu3/ubBhk7CBEMSAww5NQAsGhDxf4iiCBC
        4kmk47zrPmg3dNJFuOwY02fG/AO9ic5z
        """;

    /// <summary>
    ///     Represents the archive of an empty folder, which is only the 2 zero blocks that end a tar.
    /// </summary>
    public const string OfEmptyFolder = "KLUv/QRYTQAAEAAAAQD7K4AFzayF8A==";
}
