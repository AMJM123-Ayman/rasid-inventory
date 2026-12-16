using System.Buffers;
using Serilog.Context;

namespace Mizan.Web.Infrastructure;

/// <summary>
/// Gives every request an id that shows up in the response header and in every log line, so a
/// user's error report can be matched to the logs. A caller's id is reused only if it is short and
/// plain, so it cannot be used to forge log lines.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    private static readonly SearchValues<char> Allowed =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_.");

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var id = IsAcceptable(incoming) ? incoming : context.TraceIdentifier;

        context.TraceIdentifier = id;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = id;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", id))
        {
            await next(context);
        }
    }

    private static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= 64 && !value.AsSpan().ContainsAnyExcept(Allowed);
}
