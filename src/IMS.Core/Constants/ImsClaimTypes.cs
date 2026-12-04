namespace IMS.Core.Constants;

/// <summary>Custom claim types used by the application.</summary>
public static class ImsClaimTypes
{
    /// <summary>Permission claim type. Kept for callers that inspect the principal claims.</summary>
    public const string Permission = "ims.permission";

    /// <summary>Display name of the signed-in user.</summary>
    public const string FullName = "ims.fullname";

    /// <summary>Set while the user has to change the password before continuing.</summary>
    public const string MustChangePassword = "ims.mustchangepassword";
}
