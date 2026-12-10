using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DressTrack.Api.Domain;

namespace DressTrack.Api.Auth;

public sealed class PickupCodes(byte[] key)
{
    public const int CodeLength = 6;
    private const uint CodeModulo = 1_000_000;

    public string? For(Parcel parcel)
    {
        if (parcel.Status != ParcelStatus.AwaitingPickup || parcel.ArrivedAt is not { } arrivedAt)
        {
            return null;
        }
        var payload = Encoding.UTF8.GetBytes($"{parcel.Id:N}:{arrivedAt.ToUnixTimeSeconds()}");
        var mac = HMACSHA256.HashData(key, payload);
        var value = BinaryPrimitives.ReadUInt32BigEndian(mac) % CodeModulo;
        return value.ToString($"D{CodeLength}");
    }

    public bool Matches(Parcel parcel, string? presentedCode)
    {
        var expected = For(parcel);
        if (expected is null || presentedCode is null || presentedCode.Length != CodeLength)
        {
            return false;
        }
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(presentedCode));
    }
}
