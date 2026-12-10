namespace DressTrack.Api.Auth;

public static class TokenLifetime
{
    public static bool IsValid(DateTime? notBefore, DateTime? expires, DateTime utcNow) =>
        expires is { } expiresAt
        && utcNow < expiresAt
        && (notBefore is not { } validFrom || validFrom <= utcNow);
}
