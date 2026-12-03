using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace TravelManagement.Security;

public static class AuthServiceClient
{
    public static void AddRemoteAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient(AuthServiceAuthentication.SchemeName, client =>
        {
            client.BaseAddress = new Uri((builder.Configuration["Services:Auth"] ?? "http://localhost:5051").TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(5);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        builder.Services.AddAuthentication(AuthServiceAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, AuthServiceAuthentication>(AuthServiceAuthentication.SchemeName, null);
        builder.Services.AddAuthorization();
    }
}

public sealed class AuthServiceAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IHttpClientFactory clients) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AuthService";
    private bool authServiceUnavailable;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is not { Length: 64 } token
            || !token.All(Uri.IsHexDigit))
            return AuthenticateResult.NoResult();

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/auth/session");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await clients.CreateClient(SchemeName).SendAsync(request, Context.RequestAborted);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return AuthenticateResult.Fail("The session is invalid or expired.");
            if (!response.IsSuccessStatusCode) return ServiceUnavailable();

            var user = await response.Content.ReadFromJsonAsync<SessionUser>(Context.RequestAborted);
            if (user is not { Id: > 0, Role: "Traveler" or "Administrator" } || string.IsNullOrWhiteSpace(user.Login))
                return ServiceUnavailable();

            Claim[] claims =
            [
                new(ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new(ClaimTypes.Name, user.Login),
                new(ClaimTypes.Role, user.Role)
            ];
            return AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
        }
        catch (Exception error) when (!Context.RequestAborted.IsCancellationRequested &&
            (error is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException))
        {
            return ServiceUnavailable();
        }
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (!authServiceUnavailable) Response.Headers.WWWAuthenticate = "Bearer";
        Response.StatusCode = authServiceUnavailable ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    private AuthenticateResult ServiceUnavailable()
    {
        authServiceUnavailable = true;
        return AuthenticateResult.Fail("The authorization service is unavailable.");
    }

    private sealed record SessionUser(int Id, string Login, string Role);
}
