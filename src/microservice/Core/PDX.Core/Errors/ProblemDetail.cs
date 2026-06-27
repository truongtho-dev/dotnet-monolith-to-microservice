using System.Net;
using System.Text.Json.Serialization;

namespace PDX.Core.Errors;

public sealed class ProblemDetail
{
    public string? Title { get; set; }
    public HttpStatusCode StatusCode { get; set; }
    public string? TraceId { get; set; }
    public string? ErrorCode { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProblemResults? Errors { get; set; }
}

// Per-field error, e.g. { "email": { "errorCode": "EMAIL_INVALID", "errorMessage": "..." } }
public sealed class ProblemResult
{
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class ProblemResults : Dictionary<string, ProblemResult>
{
}
