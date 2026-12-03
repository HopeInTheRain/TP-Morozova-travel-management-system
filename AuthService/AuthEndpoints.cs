using System.Net.Http.Headers;
using System.Security.Cryptography;
using AuthService.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace AuthService;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/register", Register).RequireRateLimiting("credentials");
        auth.MapPost("/login", Login).RequireRateLimiting("credentials");
        auth.MapGet("/session", GetSession);
        auth.MapPost("/logout", Logout);
    }

    public static async Task<bool> CreateAdministrator(
        AuthDbContext db, IPasswordHasher<Account> hasher, IConfiguration configuration)
    {
        var credentials = new Credentials(configuration["Auth:AdminLogin"], configuration["Auth:AdminPassword"]);
        if (!TryGetLogin(credentials, out var login))
        {
            Console.Error.WriteLine("Set Auth:AdminLogin and Auth:AdminPassword (8 to 128 characters).");
            return false;
        }
        bool created = await AddAccount(db, hasher, login, credentials.Password!, Account.Administrator, default) is not null;
        if (created) Console.WriteLine("Administrator created.");
        else Console.Error.WriteLine("The login is already registered.");
        return created;
    }

    private static async Task<IResult> Register(
        Credentials input, AuthDbContext db, IPasswordHasher<Account> hasher, CancellationToken cancellationToken)
    {
        if (!TryGetLogin(input, out var login))
            return Results.BadRequest("Введите логин до 80 символов и пароль от 8 до 128 символов.");

        var account = await AddAccount(db, hasher, login, input.Password!, Account.Traveler, cancellationToken);
        return account is null
            ? Results.Conflict("Логин уже занят.")
            : Results.Json(ToView(account), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<Account?> AddAccount(AuthDbContext db, IPasswordHasher<Account> hasher,
        string login, string password, string role, CancellationToken cancellationToken)
    {
        var account = new Account { Login = login, NormalizedLogin = login.ToUpperInvariant(), Role = role };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.Add(account);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 })
        {
            return null;
        }
        return account;
    }

    private static async Task<IResult> Login(
        Credentials input, AuthDbContext db, IPasswordHasher<Account> hasher, CancellationToken cancellationToken)
    {
        if (!TryGetLogin(input, out var login)) return Results.Unauthorized();
        var normalized = login.ToUpperInvariant();
        var account = await db.Accounts.SingleOrDefaultAsync(item => item.NormalizedLogin == normalized, cancellationToken);
        if (account is null) return Results.Unauthorized();

        var verification = hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password!);
        if (verification == PasswordVerificationResult.Failed) return Results.Unauthorized();
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            account.PasswordHash = hasher.HashPassword(account, input.Password!);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = DateTime.UtcNow;
        var expiry = now.AddHours(8);
        await db.Sessions.Where(item => item.ExpiresUtc <= now).ExecuteDeleteAsync(cancellationToken);
        db.Sessions.Add(new Session { TokenHash = Hash(token), AccountId = account.Id, ExpiresUtc = expiry });
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { token, expiresUtc = expiry, account.Id, account.Login, account.Role });
    }

    private static async Task<IResult> GetSession(HttpRequest request, AuthDbContext db, CancellationToken cancellationToken)
    {
        var hash = ReadTokenHash(request);
        if (hash is null) return Results.Unauthorized();
        var now = DateTime.UtcNow;
        var session = await db.Sessions.AsNoTracking().Include(item => item.Account)
            .SingleOrDefaultAsync(item => item.TokenHash == hash && item.ExpiresUtc > now, cancellationToken);
        return session is null ? Results.Unauthorized() : Results.Ok(ToView(session.Account));
    }

    private static async Task<IResult> Logout(HttpRequest request, AuthDbContext db, CancellationToken cancellationToken)
    {
        var hash = ReadTokenHash(request);
        if (hash is null) return Results.Unauthorized();
        var now = DateTime.UtcNow;
        var removed = await db.Sessions.Where(item => item.TokenHash == hash && item.ExpiresUtc > now)
            .ExecuteDeleteAsync(cancellationToken);
        return removed == 0 ? Results.Unauthorized() : Results.NoContent();
    }

    private static bool TryGetLogin(Credentials input, out string login)
    {
        login = input.Login?.Trim() ?? "";
        return login.Length is >= 1 and <= 80 && !login.Any(char.IsControl) &&
            input.Password is { Length: >= 8 and <= 128 };
    }

    private static string? ReadTokenHash(HttpRequest request)
    {
        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is not { Length: 64 } token
            || !token.All(Uri.IsHexDigit)) return null;
        return Hash(token.ToUpperInvariant());
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token)));

    private static AccountView ToView(Account account) => new(account.Id, account.Login, account.Role);

    private sealed record Credentials(string? Login, string? Password);
    private sealed record AccountView(int Id, string Login, string Role);
}
