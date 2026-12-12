using Microsoft.AspNetCore.Http;

namespace backend.Middleware;

// Gives every HTTP request one tracking ID so related logs and responses can be matched during debugging.
public class CorrelationIdMiddleware
{
    private const string HeaderName = "X-Correlation-ID";
    private const string AltHeaderName = "X-Request-ID";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    // Reuses a valid incoming ID or creates one, returns it in the response, and continues the request pipeline.
    public async Task InvokeAsync(HttpContext context)
    {
        string? correlationId = null;

        if (context.Request.Headers.TryGetValue(HeaderName, out var headerVal) && !string.IsNullOrWhiteSpace(headerVal))
        {
            correlationId = headerVal.ToString().Trim();
        }
        else if (context.Request.Headers.TryGetValue(AltHeaderName, out var altVal) && !string.IsNullOrWhiteSpace(altVal))
        {
            correlationId = altVal.ToString().Trim();
        }

        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 100)
        {
            correlationId = $"REQ-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        }

        context.Items["CorrelationID"] = correlationId;
        context.TraceIdentifier = correlationId;

        context.Response.OnStarting(() =>
        {
            if (!context.Response.Headers.ContainsKey(HeaderName))
            {
                context.Response.Headers[HeaderName] = correlationId;
            }
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
