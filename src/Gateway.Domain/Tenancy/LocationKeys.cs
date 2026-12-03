using System.Security.Cryptography;

namespace Gateway.Domain.Tenancy;

/// <summary>Bearer location keys we issue to Order Harmony. Stored and matched as plaintext.</summary>
public static class LocationKeys
{
    public static string New()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
