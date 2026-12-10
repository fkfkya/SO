using System.Security.Cryptography;
using System.Text;

namespace DressTrack.Api.Auth;

public static class SecretKeyFactory
{
    private const int MinKeyBytes = 32;

    public static byte[] Create(string? configuredKey, string settingName, bool isDevelopment)
    {
        if (!string.IsNullOrEmpty(configuredKey))
        {
            var keyBytes = Encoding.UTF8.GetBytes(configuredKey);
            if (keyBytes.Length < MinKeyBytes)
            {
                throw new InvalidOperationException($"{settingName} must be at least {MinKeyBytes} bytes");
            }
            return keyBytes;
        }
        if (!isDevelopment)
        {
            throw new InvalidOperationException($"{settingName} must be configured outside Development");
        }
        return RandomNumberGenerator.GetBytes(MinKeyBytes);
    }
}
