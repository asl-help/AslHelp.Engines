using AslHelp.Engines.Fixtures.Cli.Formats;
using AslHelp.Engines.Fixtures.Cli.Hosting;
using AslHelp.Engines.Fixtures.Cli.Transfer;
using AslHelp.Engines.Fixtures.Unreal3;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Fixtures.Cli.Unreal3;

/// <summary>
///     Installs a UDK release, the free Unreal Engine 3 builds from 2009-11 to 2015-02, from the <c>udkinstaller</c> item on archive.org
///     and compiles the fixture package in it.
/// </summary>
/// <remarks>
///     Each version is pinned to the sha1 of its installer in <c>releases.json</c>, so every machine installs the
///     same bytes and the archive.org listing is never read. The installer is a zip after an UnSetup stub.
///     The zip is extracted directly, so UnSetup never runs and nothing is written to the registry.
/// </remarks>
/// <param name="downloader">The downloader for the installers.</param>
/// <param name="host">The host that the compiler and the server run in.</param>
internal sealed class Udk(
    Downloader downloader,
    IPlayerHost host) : IToolchain
{
    /// <summary>
    ///     Numbers the revision of the build steps that the other key inputs don't show. Bump it when a step changes that way, so
    ///     every player is built again. Bump the value in <c>AddKeyInputs_PinnedVersion_AddsEveryBuildInput</c> too.
    /// </summary>
    private const int BuildVersion = 2;

    /// <summary>
    ///     Represents the size of the largest pinned installer with its extracted install, 1.9 GB and 3.6 GiB, rounded up: 6 GiB.
    /// </summary>
    private const long InstallBytes = 6L << 30;

    private const string InstallPrefix = "udk-";

    /// <summary>
    ///     Gets how long <see cref="CheckAsync"/> waits for the ready line once the server runs. The default is 2 minutes.
    /// </summary>
    public TimeSpan CheckTimeout { get; init; } = UdkServer.DefaultCheckTimeout;

    /// <inheritdoc/>
    public string Name => "unreal3";

    /// <inheritdoc/>
    public IReadOnlyList<Option> Options => [];

    /// <inheritdoc/>
    /// <remarks>
    ///     A UDK version has 1 player, so the list has only the version as in <see cref="EmbeddedReleases{UdkRelease}.All"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="EmbeddedReleases{UdkRelease}.All"/> doesn't have a row of <paramref name="version"/>.
    /// </exception>
    public IReadOnlyList<string> ListPlayers(string version, ParseResult parseResult)
    {
        return [EmbeddedReleases<UdkRelease>.Find(version).Version];
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     The inputs are the version as in <see cref="EmbeddedReleases{UdkRelease}.All"/>, every file of the project folder as it is on disk,
    ///     the installer sha1, the make and server command lines, the line edit of <c>UDKGame/Config/DefaultEngineUDK.ini</c>,
    ///     the delete of <c>UDKGame/Config/UDKEngine.ini</c> and the build version. The runtime DLLs are no input, because
    ///     the key is built before the install exists. The installer sha1 pins the import tables they are read from and the
    ///     redist they come from. <c>BuildVersion</c> pins the code that reads them.
    /// </remarks>
    /// <exception cref="DirectoryNotFoundException">
    ///     <paramref name="projectDirectory"/> does not exist. Nothing is added.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="EmbeddedReleases{UdkRelease}.All"/> doesn't have a row of <paramref name="player"/>.
    /// </exception>
    public string AddKeyInputs(CacheKeyBuilder builder, string player, string projectDirectory)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Look the version up first, so an unpinned version adds nothing and every spelling of a version shares 1 key.
        var release = EmbeddedReleases<UdkRelease>.Find(player);

        // Add the project first, so a missing folder throws before any other input is added.
        _ = builder
            .AddDirectory("project", projectDirectory)
            .Add("version", release.Version)
            .Add("installer-sha1", release.Sha1)
            .Add("make-command", UdkProject.MakeCommand)
            .Add("server-command", UdkInstall.ServerCommand)
            .Add("config-edit", UdkProject.ConfigEdit)
            .Add("config-delete", UdkProject.EngineConfigPath)
            .Add("build-version", BuildVersion.ToString(CultureInfo.InvariantCulture));

        return release.Version;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     A missing install needs <see cref="InstallBytes"/> for its installer and its extraction, because a release doesn't
    ///     have its size before the download. An existing install needs nothing more, because the build only adds a few files to it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="EmbeddedReleases{UdkRelease}.All"/> doesn't have a row of <paramref name="player"/>.
    /// </exception>
    public long NeededBytes(string player, string outputDirectory)
    {
        var release = EmbeddedReleases<UdkRelease>.Find(player);
        string installDirectory = InstallDirectoryOf(Path.GetFullPath(outputDirectory), release);

        return Directory.Exists(installDirectory) ? 0 : InstallBytes;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     The install goes to <c>udk-&lt;version&gt;</c> under <paramref name="outputDirectory"/> and the installer to
    ///     <c>downloads</c> next to it. The folder spells the version as in <see cref="EmbeddedReleases{UdkRelease}.All"/>. An existing
    ///     install folder sends no request, so a cached install works offline. A missing one sends 1 request, the pinned
    ///     download. The installer and its partial download stay. Only a failed build leaves an install folder, because a built install
    ///     becomes the player folder. An install whose redist has the PhysX installer, UDK 2009-11, is refused once it is extracted.
    ///     An install without a redist passes. The runtime step reports a missing redist if it needs one.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="EmbeddedReleases{UdkRelease}.All"/> doesn't have a row of <paramref name="player"/> or the install needs the PhysX installer.
    /// </exception>
    public async Task<string> InstallAsync(
        string player,
        string outputDirectory,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(outputDirectory);

        // Look the version up first, so an unpinned version touches neither the network nor the disk
        // and every spelling of a version shares 1 install folder.
        var release = EmbeddedReleases<UdkRelease>.Find(player);
        string output = Path.GetFullPath(outputDirectory);
        string installDirectory = InstallDirectoryOf(output, release);

        // Check the install before the download, so a cached install needs no network
        // and no hash of an installer of up to 2 GB.
        if (Directory.Exists(installDirectory))
        {
            UdkRedist.ThrowIfNeedsPhysXInstaller(installDirectory, release.Version);

            return installDirectory;
        }

        var file = release.File;
        string installerPath = InstallerPathOf(output, release);
        await downloader.DownloadAsync(file.Url, installerPath, file.Hash, progress, cancellationToken).ConfigureAwait(false);

        // Extract the zip after the UnSetup stub directly, so UnSetup never runs and nothing goes into the registry.
        SelfExtractingZip.Extract(installerPath, installDirectory);

        // Check right after the extraction, so a version this tool cannot build fails before the build starts.
        UdkRedist.ThrowIfNeedsPhysXInstaller(installDirectory, release.Version);

        return installDirectory;
    }

    /// <summary>
    ///     Adds the runtimes with <see cref="UdkRuntimes.AddAsync"/>, the CLR setting with <see cref="UdkClrConfig.Add"/> and the
    ///     fixture package with <see cref="UdkProject.AddFixturePackage"/> and compiles it with <see cref="UdkProject.MakeAsync"/>.
    /// </summary>
    /// <remarks>
    ///     A missing <c>UDK.com</c> throws before anything in the install changes.
    /// </remarks>
    /// <param name="installDirectory">The extracted install from <see cref="InstallAsync"/>.</param>
    /// <param name="projectDirectory">The player project, with the <c>.uc</c> files of the package in <c>Classes</c>, outside the install.</param>
    /// <param name="players">The 1 player id from <see cref="ListPlayers"/>.</param>
    /// <param name="cancellationToken">The token that stops the compile.</param>
    /// <returns>
    ///     <paramref name="installDirectory"/> as the 1 player folder, once <c>UDKGame/Script/Fixture.u</c> is written.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="installDirectory"/>, <paramref name="projectDirectory"/> or <paramref name="players"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="DirectoryNotFoundException">
    ///     <paramref name="projectDirectory"/> doesn't have a <c>Classes</c> folder.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     The install doesn't have a config file, <c>UDK.com</c>, <c>UDK.exe</c> or a redist for a missing DLL.
    /// </exception>
    /// <exception cref="IOException">
    ///     A copy or the write fails.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The config file doesn't have a <c>ModEditPackages</c> line to change, a file that <c>UDK.exe</c> or a DLL it
    ///     loads imports is not a PE file or the redist does not give every DLL.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A DLL imports a Visual C++ runtime that Windows does not ship and the tool does not extract, no x86 cabinet of the
    ///     redist lists a missing DirectX DLL, the host cannot run anything or a runtime tool or <c>UDK.com</c> exits with a
    ///     code other than 0. <c>UDK.com</c> exits with 0 but does not write <c>UDKGame/Script/Fixture.u</c>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    /// <exception cref="TimeoutException">
    ///     The compile runs longer than <see cref="UdkProject.DefaultMakeTimeout"/>.
    /// </exception>
    public async Task<IReadOnlyList<string>> BuildAsync(
        string installDirectory,
        string projectDirectory,
        IReadOnlyList<string> players,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(installDirectory);
        ArgumentNullException.ThrowIfNull(projectDirectory);
        ArgumentNullException.ThrowIfNull(players);

        // Check the compiler before any write, so an install without it keeps its earlier package.
        UdkProject.ThrowIfNoCompiler(installDirectory);

        await UdkRuntimes.AddAsync(installDirectory, cancellationToken).ConfigureAwait(false);
        UdkClrConfig.Add(installDirectory);
        UdkProject.AddFixturePackage(installDirectory, Path.Combine(projectDirectory, UdkProject.ProjectClassesPath));
        await UdkProject.MakeAsync(host, installDirectory, UdkProject.DefaultMakeTimeout, cancellationToken).ConfigureAwait(false);

        return [installDirectory];
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     <see cref="UdkServer.CheckAsync"/> runs the server and waits up to <see cref="CheckTimeout"/> for the ready line.
    /// </remarks>
    /// <exception cref="FileNotFoundException">
    ///     The install doesn't have <c>UDK.exe</c> or a map.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The host cannot run anything or the server exits before the check finds the ready line.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    /// <exception cref="TimeoutException">
    ///     The ready line is not in the log within <see cref="CheckTimeout"/>.
    /// </exception>
    public Task CheckAsync(string playerDirectory, CancellationToken cancellationToken)
    {
        return UdkServer.CheckAsync(host, playerDirectory, CheckTimeout, cancellationToken);
    }

    /// <summary>
    ///     Gets the install folder <c>udk-&lt;version&gt;</c> of <paramref name="release"/>.
    /// </summary>
    /// <param name="outputDirectory">The full path of the output folder.</param>
    /// <param name="release">The release.</param>
    /// <returns>
    ///     The full path of the install folder.
    /// </returns>
    private static string InstallDirectoryOf(string outputDirectory, UdkRelease release)
    {
        return Path.Combine(outputDirectory, $"{InstallPrefix}{release.Version}");
    }

    /// <summary>
    ///     Gets the path of the installer of <paramref name="release"/> in the downloads folder.
    /// </summary>
    /// <param name="outputDirectory">The full path of the output folder.</param>
    /// <param name="release">The release.</param>
    /// <returns>
    ///     The full path of the installer.
    /// </returns>
    private static string InstallerPathOf(string outputDirectory, UdkRelease release)
    {
        return Path.Combine(outputDirectory, DiskSpace.DownloadsFolder, release.File.Name);
    }
}
