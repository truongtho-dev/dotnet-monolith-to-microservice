using System.Net;

namespace PDX.Core.Errors;

public class AppException : Exception
{
    public AppException(
        string title,
        HttpStatusCode statusCode,
        string? errorCode = null,
        ProblemResults? errors = null)
        : base(title)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        Errors = errors;
    }

    public HttpStatusCode StatusCode { get; }
    public string? ErrorCode { get; }
    public ProblemResults? Errors { get; }
}
