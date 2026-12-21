using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MediQueue.Notification.Service;

public sealed class NotificationAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    BackendAuthorizationClient backend) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || header.Length > 8192)
            return AuthenticateResult.NoResult();
        string token = header[7..].Trim();
        if (token.Length == 0) return AuthenticateResult.NoResult();
        try
        {
            var profile = await backend.ProfileAsync(token, Context.RequestAborted);
            if (profile is null) return AuthenticateResult.Fail("Session is not current.");
            Claim[] claims = [new(ClaimTypes.NameIdentifier, profile.UserId.ToString("D")),
                new(ClaimTypes.Role, profile.Role)];
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
        }
        catch (HttpRequestException) { return AuthenticateResult.Fail("Authentication backend unavailable."); }
    }
}
