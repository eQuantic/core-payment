using System.Security.Cryptography;
using System.Text;

namespace eQuantic.Payment.Efi.Pix;

/// <summary>
/// The ids the Pix API leaves to the caller: a charge's <c>txid</c> (26 to 35 letters and digits, unique per receiver)
/// and a refund's id (1 to 35, unique per payment). Efí refuses a repeated one, so the same <c>IdempotencyKey</c>
/// always gives the same id, and a retry cannot act twice. A retry can cross an upgrade of this package: how an id
/// comes out of its key must never change.
/// </summary>
internal static class EfiPixId
{
    /// <summary>32 hexadecimal digits: inside the length of both, and 128 bits of the hash.</summary>
    private const int Length = 32;

    public static string OfCharge(string? idempotencyKey) => Of("charge", idempotencyKey);

    public static string OfRefund(string? idempotencyKey) => Of("refund", idempotencyKey);

    /// <summary>The operation is hashed with the key, so a charge and a refund under one key have different ids.</summary>
    private static string Of(string operation, string? idempotencyKey) => string.IsNullOrWhiteSpace(idempotencyKey)
        ? Guid.NewGuid().ToString("N")
        : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"efi-pix:{operation}:{idempotencyKey}")))[..Length];
}
