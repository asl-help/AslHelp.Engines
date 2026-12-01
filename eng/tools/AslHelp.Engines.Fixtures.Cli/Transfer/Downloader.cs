using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Engines.Fixtures.Cli.Transfer;

/// <summary>
///     Downloads a file over HTTP, resumes a partial download with a <c>Range</c> request and checks the result against a pinned hash.
/// </summary>
internal sealed class Downloader : IDisposable
{
    /// <summary>
    ///     Sizes the copy buffer at 80 KB, the default of <see cref="Stream.CopyToAsync(Stream)"/>.
    /// </summary>
    private const int CopyBufferSize = 81920;

    private readonly HttpClient _client;

    /// <summary>
    ///     Initializes a new instance of the <see cref="Downloader"/> class.
    /// </summary>
    /// <param name="handler">
    ///     The handler that sends the requests or <see langword="null"/> for the one from <see cref="CreateHandler"/>.
    ///     The downloader disposes it.
    /// </param>
    public Downloader(HttpMessageHandler? handler = null)
    {
        _client = new HttpClient(handler ?? CreateHandler(), disposeHandler: true)
        {
            // Turn the client timeout off, because Ctrl+C stops a request that hangs and the next run resumes the download.
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>
    ///     Downloads <paramref name="url"/> to <paramref name="destinationFile"/> unless the file is there with the pinned hash.
    /// </summary>
    /// <remarks>
    ///     The body is streamed to a sibling <c>.partial</c> file and hashed while it is written. A partial file from an earlier
    ///     run is resumed with <c>Range: bytes=N-</c>. A partial file with the pinned hash already is moved without a request.
    ///     The partial file is moved over <paramref name="destinationFile"/> only when the whole file has the pinned hash.
    /// </remarks>
    /// <param name="url">The absolute URL of the file.</param>
    /// <param name="destinationFile">The file to write. A missing folder is created.</param>
    /// <param name="hash">The hash the file must have.</param>
    /// <param name="progress">
    ///     The receiver of the bytes on disk (a resumed prefix included) and the length of the file after each chunk
    ///     or <see langword="null"/> for no reports.
    /// </param>
    /// <param name="cancellationToken">The token that stops the download. The partial file is kept for the next run.</param>
    /// <returns>
    ///     A task that completes once <paramref name="destinationFile"/> has the pinned hash.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="url"/> is relative or <paramref name="destinationFile"/> is empty.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="url"/>, <paramref name="destinationFile"/> or <paramref name="hash"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="HttpRequestException">
    ///     The server didn't return 200 to a fresh download or 206 with the rest of the file to a resume. The partial file is kept.
    /// </exception>
    /// <exception cref="IOException">
    ///     The connection dropped, the file cannot be written or the complete partial file cannot replace
    ///     <paramref name="destinationFile"/>. The partial file is kept for the next run.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The file does not have the pinned hash. The partial file is deleted.
    /// </exception>
    public async Task DownloadAsync(
        Uri url,
        string destinationFile,
        PinnedHash hash,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrEmpty(destinationFile);
        ArgumentNullException.ThrowIfNull(hash);

        if (!url.IsAbsoluteUri)
        {
            throw new ArgumentException(SR.FormatDownloadUrlRelative(url), nameof(url));
        }

        cancellationToken.ThrowIfCancellationRequested();

        byte[] buffer = new byte[CopyBufferSize];

        if (File.Exists(destinationFile)
            && await HashFileAsync(destinationFile, buffer, cancellationToken).ConfigureAwait(false) == hash.Hex)
        {
            return;
        }

        string partialFile = Path.GetFullPath(destinationFile + TempPaths.PartialSuffix);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(partialFile)!);

        using var hasher = IncrementalHash.CreateHash(PinnedHash.Algorithm);

        if (File.Exists(partialFile))
        {
            var partial = OpenPartial(partialFile, FileMode.Open);

            await using (partial.ConfigureAwait(false))
            {
                // Hash the partial before the request, because a server can close a connection that idles while GBs are read from disk.
                long offset = await HashToEndAsync(partial, hasher, buffer, cancellationToken).ConfigureAwait(false);

                // Send no request for a partial with the pinned hash, because a run can stop after the last write and before the move,
                // and a range from the end of the file only gets a 416.
                if (!string.Equals(Convert.ToHexStringLower(hasher.GetCurrentHash()), hash.Hex, StringComparison.Ordinal))
                {
                    using var response = await GetAsync(url, offset, partialFile, cancellationToken).ConfigureAwait(false);
                    await WriteBodyAsync(response, partial, offset, hasher, progress, buffer, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        else
        {
            using var response = await GetAsync(url, 0, partialFile, cancellationToken).ConfigureAwait(false);
            var created = OpenPartial(partialFile, FileMode.Create);

            await using (created.ConfigureAwait(false))
            {
                await WriteBodyAsync(response, created, 0, hasher, progress, buffer, cancellationToken).ConfigureAwait(false);
            }
        }

        string actualHex = Convert.ToHexStringLower(hasher.GetHashAndReset());

        if (!string.Equals(actualHex, hash.Hex, StringComparison.Ordinal))
        {
            TempPaths.DeleteFileQuietly(partialFile);

            throw new InvalidDataException(SR.FormatDownloadHashMismatch(url, PinnedHash.Algorithm, actualHex, hash.Hex));
        }

        TempPaths.MovePartial(partialFile, destinationFile);
    }

    /// <summary>
    ///     Disposes the <see cref="HttpClient"/> and the handler it uses.
    /// </summary>
    public void Dispose()
    {
        _client.Dispose();
    }

    /// <summary>
    ///     Creates the handler the downloader uses when the caller passes none.
    /// </summary>
    /// <remarks>
    ///     Redirects are followed, because no Authorization header is sent and file hosts often redirect to a mirror.
    /// </remarks>
    /// <returns>
    ///     The handler from <see cref="HttpHandlers.Create"/>. The caller disposes it.
    /// </returns>
    internal static SocketsHttpHandler CreateHandler()
    {
        return HttpHandlers.Create(followRedirects: true);
    }

    /// <summary>
    ///     Sends the GET for <paramref name="url"/> and checks the status of the response.
    /// </summary>
    /// <remarks>
    ///     A resume asks for the bytes from <paramref name="offset"/> on with a <c>Range</c> header.
    /// </remarks>
    /// <param name="url">The absolute URL of the file.</param>
    /// <param name="offset">The length of the partial file, 0 for a fresh download.</param>
    /// <param name="partialFile">The full path of the partial file, for the message.</param>
    /// <param name="cancellationToken">The token that stops the request.</param>
    /// <returns>
    ///     The response with status 200 to a fresh download or 206 with the rest of the file to a resume. The caller disposes it.
    /// </returns>
    /// <exception cref="HttpRequestException">
    ///     The server returned another status or a range that doesn't start at <paramref name="offset"/> or ends before the file does.
    /// </exception>
    private async Task<HttpResponseMessage> GetAsync(Uri url, long offset, string partialFile, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);

        if (offset > 0)
        {
            request.Headers.Range = new RangeHeaderValue(offset, null);
        }

        // Read only the headers, so the body is streamed to disk and not buffered in memory.
        var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var status = response.StatusCode;

        bool expected = offset == 0
            ? status == HttpStatusCode.OK
            : status == HttpStatusCode.PartialContent && IsRest(response.Content.Headers.ContentRange, offset);

        if (expected)
        {
            return response;
        }

        response.Dispose();

        // Point at the partial file when the server refuses the range or sends another one, because only a fresh start gets past
        // that and an appended wrong range would fail the hash and delete the partial.
        string message = offset > 0 && status is HttpStatusCode.OK or HttpStatusCode.RequestedRangeNotSatisfiable or HttpStatusCode.PartialContent
            ? SR.FormatDownloadRangeRefused(url, (int)status, status, offset, partialFile)
            : SR.FormatDownloadFailed(url, (int)status, status);

        throw new HttpRequestException(message, null, status);
    }

    /// <summary>
    ///     Checks that <paramref name="range"/> starts at <paramref name="offset"/> and, when it has the length of the file, ends with it.
    /// </summary>
    /// <param name="range">The <c>Content-Range</c> of a 206 or <see langword="null"/> for none.</param>
    /// <param name="offset">The length of the partial file.</param>
    /// <returns>
    ///     <see langword="true"/> if the range is the rest of the file.
    /// </returns>
    private static bool IsRest(ContentRangeHeaderValue? range, long offset)
    {
        return range is { From: { } from } && from == offset && (range is not { To: { } to, Length: { } length } || to == length - 1);
    }

    /// <summary>
    ///     Opens the partial file at <paramref name="path"/> for reading and writing, locked for other processes.
    /// </summary>
    /// <param name="path">The partial file.</param>
    /// <param name="mode"><see cref="FileMode.Open"/> to resume the file or <see cref="FileMode.Create"/> to start it.</param>
    /// <returns>
    ///     The open file, positioned at its start.
    /// </returns>
    private static FileStream OpenPartial(string path, FileMode mode)
    {
        return new FileStream(path, mode, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    /// <summary>
    ///     Hashes the file at <paramref name="path"/> with the pinned algorithm in chunks.
    /// </summary>
    /// <param name="path">The file to hash.</param>
    /// <param name="buffer">The buffer to read into.</param>
    /// <param name="cancellationToken">The token that stops the read.</param>
    /// <returns>
    ///     The hash as lowercase hex chars.
    /// </returns>
    private static async Task<string> HashFileAsync(string path, byte[] buffer, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(PinnedHash.Algorithm);
        FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);

        await using (file.ConfigureAwait(false))
        {
            _ = await HashToEndAsync(file, hasher, buffer, cancellationToken).ConfigureAwait(false);
        }

        return Convert.ToHexStringLower(hasher.GetHashAndReset());
    }

    /// <summary>
    ///     Hashes <paramref name="file"/> from its position to its end in chunks.
    /// </summary>
    /// <param name="file">The file to read.</param>
    /// <param name="hasher">The hash to add the bytes to.</param>
    /// <param name="buffer">The buffer to read into.</param>
    /// <param name="cancellationToken">The token that stops the read.</param>
    /// <returns>
    ///     The number of bytes hashed.
    /// </returns>
    private static async Task<long> HashToEndAsync(FileStream file, IncrementalHash hasher, byte[] buffer, CancellationToken cancellationToken)
    {
        long total = 0;
        int read;

        while ((read = await file.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            hasher.AppendData(buffer, 0, read);
            total += read;
        }

        return total;
    }

    /// <summary>
    ///     Appends the body of <paramref name="response"/> to <paramref name="file"/> and adds it to <paramref name="hasher"/>.
    /// </summary>
    /// <param name="response">The response with the body to write.</param>
    /// <param name="file">The partial file, positioned at its end.</param>
    /// <param name="total">The number of bytes already in <paramref name="file"/> and <paramref name="hasher"/>, 0 for a fresh file.</param>
    /// <param name="hasher">The hash of the whole file so far.</param>
    /// <param name="progress">
    ///     The receiver of the bytes on disk and the length of the file after each chunk or <see langword="null"/> for no reports.
    /// </param>
    /// <param name="buffer">The buffer to copy through.</param>
    /// <param name="cancellationToken">The token that stops the copy.</param>
    /// <returns>
    ///     A task that completes once the whole body is in <paramref name="file"/>.
    /// </returns>
    private static async Task WriteBodyAsync(
        HttpResponseMessage response,
        FileStream file,
        long total,
        IncrementalHash hasher,
        IProgress<TransferProgress>? progress,
        byte[] buffer,
        CancellationToken cancellationToken)
    {
        // Take the length of the whole file from Content-Range on a resume, because Content-Length then counts only the rest.
        long? length = response.Content.Headers.ContentRange?.Length ?? (response.Content.Headers.ContentLength + total);

        // Report the start total, so an empty body still reports the final total.
        progress?.Report(new TransferProgress(total, length));

        var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        await using (body.ConfigureAwait(false))
        {
            int read;

            while ((read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                hasher.AppendData(buffer, 0, read);

                total += read;
                progress?.Report(new TransferProgress(total, length));
            }
        }
    }
}
