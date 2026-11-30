using AslHelp.Engines.Fixtures.Cli.Hosting;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Fixtures.Cli.Unreal4;

/// <summary>
///     Installs a pinned engine release from Epic through legendary, into a folder per app under <c>engines</c>.
/// </summary>
/// <remarks>
///     The embedded <c>install_engine.py</c> runs legendary through uv, so legendary and Python stay pinned and don't have to
///     be installed on the machine. The Epic login stays in the config folder of legendary and this class never reads it.
/// </remarks>
/// <param name="output">The writer of the step lines.</param>
internal sealed class UnrealEngine(
    TextWriter output)
{
    /// <summary>
    ///     Represents the cook scratch that a build writes next to the engine: 20 GiB.
    /// </summary>
    public const long CookBytes = 20L << 30;

    /// <summary>
    ///     Represents the size of the largest pinned engine, 5.3 at 35 GiB, rounded up: 36 GiB.
    /// </summary>
    public const long EngineBytes = 36L << 30;

    /// <summary>
    ///     Represents the pinned version of legendary. <c>justfile</c> and <c>eng/tools/readme.md</c> repeat it and a test keeps them equal.
    /// </summary>
    public const string LegendaryVersion = "0.21.1";

    /// <summary>
    ///     Represents the pinned version of Python. <c>justfile</c> and <c>eng/tools/readme.md</c> repeat it and a test keeps them equal.
    /// </summary>
    public const string PythonVersion = "3.14";

    private const int ExitFilesBad = 13;
    private const int ExitListedAsInstalled = 12;
    private const int ExitNotLoggedIn = 10;
    private const int ExitNotPinned = 11;
    private const int FileNotFoundError = 2;
    private const string LegendaryPackage = $"legendary-gl=={LegendaryVersion}";
    private const string ScriptFileName = "install_engine.py";
    private const string ScriptResource = "Unreal4/install_engine.py";

    /// <summary>
    ///     Gets the path of uv. The default is <c>uv</c> from PATH.
    /// </summary>
    public string UvPath { get; init; } = "uv";

    /// <summary>
    ///     Installs <paramref name="release"/> unless its folder has a marker with the pinned sha1.
    /// </summary>
    /// <remarks>
    ///     The engine goes to <c>engines/&lt;app&gt;</c> under <paramref name="outputDirectory"/> and its manifest to
    ///     <c>engines/&lt;app&gt;.manifest</c>. A marker with the pinned sha1 doesn't start the script. A marker with another sha1
    ///     deletes the folder first. A folder without a marker resumes.
    /// </remarks>
    /// <param name="release">The release to install.</param>
    /// <param name="outputDirectory">The folder with the <c>engines</c> folder.</param>
    /// <param name="cancellationToken">The token that stops the install.</param>
    /// <returns>
    ///     The full path of the engine folder.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="release"/> or <paramref name="outputDirectory"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     uv is not installed.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The manifest doesn't match its pin or a file fails the hash check.
    /// </exception>
    /// <exception cref="IOException">
    ///     The folder of another pin has a file in use.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Legendary isn't logged in, lists the app as installed or the script exits with another code.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    public async Task<string> InstallAsync(UnrealRelease release, string outputDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(outputDirectory);

        // Check the token before the delete, because a canceled call must leave the engine folder in place.
        cancellationToken.ThrowIfCancellationRequested();

        string engines = Path.Combine(Path.GetFullPath(outputDirectory), DiskSpace.EnginesFolder);
        string engine = Path.Combine(engines, release.App);
        _ = Directory.CreateDirectory(engines);

        string? marker = EngineMarker.Read(engine);

        if (marker == release.Sha1)
        {
            return engine;
        }

        // Delete an install of another pin, because a file only that build has would stay in the new install.
        if (marker is not null)
        {
            DiskSpace.Delete(engine);
        }

        string installTags = release.InstallTags ? "1" : "0";
        string[] arguments = [release.App, release.Build, release.Sha1, engines, installTags, ManifestOf(engines, release)];
        await RunScriptAsync(release, arguments, cancellationToken).ConfigureAwait(false);
        EngineMarker.Write(engine, release.Sha1);

        return engine;
    }

    /// <summary>
    ///     Gets the most bytes that the install of <paramref name="release"/> and a build with it still write under
    ///     <paramref name="outputDirectory"/>.
    /// </summary>
    /// <remarks>
    ///     An engine with the pinned sha1 in its marker only needs <see cref="CookBytes"/>. Any other engine also needs
    ///     <see cref="EngineBytes"/> less the files in its folder, because a release doesn't have its size before its download.
    ///     Those files are what a stopped install left for its resume or the files of another pin, which the install deletes first.
    /// </remarks>
    /// <param name="release">The release to install.</param>
    /// <param name="outputDirectory">The folder with the <c>engines</c> folder.</param>
    /// <returns>
    ///     The bytes, without <see cref="DiskSpace.MarginBytes"/>.
    /// </returns>
    public static long NeededBytes(UnrealRelease release, string outputDirectory)
    {
        string engine = Path.Combine(Path.GetFullPath(outputDirectory), DiskSpace.EnginesFolder, release.App);
        long installBytes = EngineMarker.Read(engine) == release.Sha1 ? 0 : Math.Max(EngineBytes - DiskSpace.SizeOf(engine), 0);

        return installBytes + CookBytes;
    }

    /// <summary>
    ///     Creates the uv arguments that run <paramref name="script"/> with the pinned legendary.
    /// </summary>
    /// <param name="script">The full path of the script.</param>
    /// <param name="arguments">The arguments of the script.</param>
    /// <returns>
    ///     The arguments, 1 per item and unquoted.
    /// </returns>
    public static string[] UvArguments(string script, params string[] arguments)
    {
        // Pass -I, so Python ignores the PYTHON* variables and the user site packages of the machine.
        return ["run", "--no-project", "--python", PythonVersion, "--with", LegendaryPackage, "python", "-I", script, .. arguments];
    }

    /// <summary>
    ///     Writes the embedded install script to <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The file to create.</param>
    /// <exception cref="FileNotFoundException">
    ///     The assembly doesn't have the script as a resource.
    /// </exception>
    public static void WriteScript(string path)
    {
        using var script = typeof(UnrealEngine).Assembly.GetManifestResourceStream(ScriptResource)
            ?? throw new FileNotFoundException(SR.FormatResourceNotEmbedded(ScriptResource), ScriptResource);
        using var file = File.Create(path);

        script.CopyTo(file);
    }

    /// <summary>
    ///     Gets the path of the manifest of the engine of <paramref name="release"/>.
    /// </summary>
    /// <param name="engines">The full path of the <c>engines</c> folder.</param>
    /// <param name="release">The release.</param>
    /// <returns>
    ///     The path of <c>engines/&lt;app&gt;.manifest</c>.
    /// </returns>
    private static string ManifestOf(string engines, UnrealRelease release)
    {
        return DiskSpace.ManifestPath(Path.Combine(engines, release.App));
    }

    /// <summary>
    ///     Runs the install script from a new temp folder and deletes that folder afterward.
    /// </summary>
    /// <param name="release">The release that the script installs.</param>
    /// <param name="scriptArguments">The arguments of the script.</param>
    /// <param name="cancellationToken">The token that stops the script and every process it started.</param>
    /// <returns>
    ///     A task that completes once the script exits with code 0.
    /// </returns>
    private async Task RunScriptAsync(UnrealRelease release, string[] scriptArguments, CancellationToken cancellationToken)
    {
        string folder = Directory.CreateTempSubdirectory("fixtures-engine-").FullName;

        try
        {
            string script = Path.Combine(folder, ScriptFileName);
            WriteScript(script);

            var info = ProcessRunner.NewStartInfo(UvPath, UvArguments(script, scriptArguments));

            // Decode UTF-8, because the script sets its streams to it and uv prints it.
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;

            // Run from the temp root, because killed children keep their working directory open for a moment and the delete below would fail.
            info.WorkingDirectory = Path.GetTempPath();

            Queue<string> tail = new(ProcessRunner.TailLineCount);

            int exitCode = await ProcessRunner.RunWithLinesAsync(
                info,
                line =>
                {
                    output.WriteLine(line);
                    ProcessRunner.AddToTail(tail, line);
                },
                cancellationToken).ConfigureAwait(false);

            if (exitCode != 0)
            {
                throw NewFailure(release, exitCode, string.Concat(tail.Select(line => Environment.NewLine + line)));
            }
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == FileNotFoundError)
        {
            throw new FileNotFoundException(UnrealSR.FormatUvNotFound(UvPath), UvPath, exception);
        }
        finally
        {
            TempPaths.DeleteFolderQuietly(folder);
        }
    }

    /// <summary>
    ///     Creates the exception of a script that exited with a code other than 0.
    /// </summary>
    /// <param name="release">The release that failed.</param>
    /// <param name="exitCode">The code the script exited with.</param>
    /// <param name="tail">The last lines of the script, each after a line break.</param>
    /// <returns>
    ///     The exception with the fix for that code.
    /// </returns>
    private static Exception NewFailure(UnrealRelease release, int exitCode, string tail)
    {
        return exitCode switch
        {
            ExitFilesBad => new InvalidDataException(UnrealSR.FormatEngineFilesMismatch(release.App, tail)),
            ExitListedAsInstalled => new InvalidOperationException(UnrealSR.FormatEngineManagedByLegendary(release.App)),
            ExitNotLoggedIn => new InvalidOperationException(UnrealSR.FormatNotLoggedIn(tail)),
            ExitNotPinned => new InvalidDataException(UnrealSR.FormatManifestNotPinned(release.App, UnrealRelease.ReleasesPath, tail)),
            _ => new InvalidOperationException(UnrealSR.FormatEngineInstallFailed(release.App, exitCode, tail)),
        };
    }
}
