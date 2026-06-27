using System.Net;

namespace PDX.Core.Results;

// An error on the Result railway. StatusCode is the HTTP status this error maps to when a controller
// sends the Result (defaults to 400); the app service that creates the error owns the semantics
// (e.g. "not found" -> 404), so controllers need no per-controller status mapping.
public sealed record Error(string Code, string Message, HttpStatusCode StatusCode = HttpStatusCode.BadRequest)
{
    public static readonly Error None = new(string.Empty, string.Empty);
}
