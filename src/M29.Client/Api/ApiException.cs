using System.Net;

namespace M29.Client.Api;

public sealed class ApiException(HttpStatusCode status, string? message = null) : Exception(message ?? status.ToString())
{
    public HttpStatusCode Status { get; } = status;
}
