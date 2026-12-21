using System.Net.WebSockets;
using MediQueue.Web.Authentication;
using MediQueue.Web.Configuration;
using Microsoft.Extensions.Options;

namespace MediQueue.Web.Realtime;

public static class RealtimeWebSocketProxy
{
    public static async Task HandleAsync(HttpContext context)
    {
        context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("MediQueue.Web.RealtimeWebSocketProxy")
            .LogInformation("Realtime WebSocket route matched {Method} {Protocol}",
                context.Request.Method, context.Request.Protocol);
        string expectedOrigin = $"{context.Request.Scheme}://{context.Request.Host}";
        if (!context.Request.IsHttps || !context.WebSockets.IsWebSocketRequest ||
            context.Request.Headers.Origin.ToString() != expectedOrigin)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        var authentication = context.RequestServices.GetRequiredService<IMvcAuthenticationService>();
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(context, context.RequestAborted);
        if (session is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        var options = context.RequestServices.GetRequiredService<IOptions<RealtimeProxyOptions>>().Value;
        using var upstream = new ClientWebSocket();
        upstream.Options.SetRequestHeader("Authorization", "Bearer " + session.AccessToken);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        TimeSpan remaining = session.ExpiresAtUtc - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        lifetime.CancelAfter(remaining);
        try { await upstream.ConnectAsync(options.HubAddress, lifetime.Token); }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }
        using WebSocket browser = await context.WebSockets.AcceptWebSocketAsync();
        Task toUpstream = PumpAsync(browser, upstream, lifetime.Token);
        Task toBrowser = PumpAsync(upstream, browser, lifetime.Token);
        await Task.WhenAny(toUpstream, toBrowser);
        await lifetime.CancelAsync();
        try { await Task.WhenAll(toUpstream, toBrowser); }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException) { }
    }

    private static async Task PumpAsync(WebSocket source, WebSocket target, CancellationToken ct)
    {
        byte[] buffer = new byte[16384];
        int messageSize = 0;
        while (!ct.IsCancellationRequested && source.State == WebSocketState.Open && target.State == WebSocketState.Open)
        {
            ValueWebSocketReceiveResult result = await source.ReceiveAsync(buffer.AsMemory(), ct);
            if (result.MessageType == WebSocketMessageType.Close) return;
            messageSize += result.Count;
            if (messageSize > 16384) throw new WebSocketException("Realtime message exceeds the limit.");
            await target.SendAsync(buffer.AsMemory(0, result.Count), result.MessageType,
                result.EndOfMessage, ct);
            if (result.EndOfMessage) messageSize = 0;
        }
    }
}
