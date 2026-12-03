using System.ComponentModel.DataAnnotations;

namespace AuthService.Data;

public sealed class Account
{
    public const string Traveler = "Traveler";
    public const string Administrator = "Administrator";

    public int Id { get; set; }
    [MaxLength(80)] public string Login { get; set; } = "";
    [MaxLength(160)] public string NormalizedLogin { get; set; } = "";
    [MaxLength(256)] public string PasswordHash { get; set; } = "";
    [MaxLength(24)] public string Role { get; set; } = Traveler;
}

public sealed class Session
{
    [MaxLength(64)] public string TokenHash { get; set; } = "";
    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;
    public DateTime ExpiresUtc { get; set; }
}
