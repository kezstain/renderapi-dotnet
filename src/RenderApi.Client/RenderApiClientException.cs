namespace RenderApi.Client;

public class RenderApiClientException : Exception
{
    public int? StatusCode { get; }

    public RenderApiClientException(string message) : base(message) { }

    public RenderApiClientException(string message, int statusCode) : base(message)
    {
        StatusCode = statusCode;
    }

    public RenderApiClientException(string message, Exception innerException)
        : base(message, innerException) { }
}
