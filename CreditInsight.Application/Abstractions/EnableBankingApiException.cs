using System.Net;

namespace CreditInsight.Application.Abstractions;

/// <summary>Represents an unsuccessful response from Enable Banking without exposing its body.</summary>
public sealed class EnableBankingApiException(HttpStatusCode statusCode)
    : Exception("Enable Banking did not accept the request.")
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}
