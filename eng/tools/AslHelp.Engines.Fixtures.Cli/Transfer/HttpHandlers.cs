using System.Net.Http;
using System.Security.Cryptography.X509Certificates;

namespace AslHelp.Engines.Fixtures.Cli.Transfer;

/// <summary>
///     Provides the HTTP handler that file transfers send their requests through.
/// </summary>
internal static class HttpHandlers
{
    /// <summary>
    ///     Creates a handler that checks the certificate of the server for revocation online.
    /// </summary>
    /// <param name="followRedirects">Whether the handler follows redirects.</param>
    /// <returns>
    ///     The handler. The caller disposes it.
    /// </returns>
    public static SocketsHttpHandler Create(bool followRedirects)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = followRedirects,
            SslOptions = new() { CertificateRevocationCheckMode = X509RevocationMode.Online },
        };
    }
}
