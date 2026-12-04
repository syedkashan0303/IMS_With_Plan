namespace IMS.Service.Configuration;

/// <summary>
/// Initial administrator account, bound from the "SeedAdmin" configuration section
/// (appsettings or, preferably, user-secrets/environment variables).
/// </summary>
public class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string Email { get; set; } = string.Empty;

    public string? UserName { get; set; }

    public string Password { get; set; } = string.Empty;

    public string FirstName { get; set; } = "System";

    public string LastName { get; set; } = "Administrator";
}
