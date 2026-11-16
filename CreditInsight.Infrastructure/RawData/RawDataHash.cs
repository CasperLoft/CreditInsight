using System.Security.Cryptography;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// The SHA-256 of a raw data blob's exact bytes. It is stored with the analysis row in SQL when the blob is written,
/// and checked on every read, so a blob changed or replaced in storage is detected.
/// </summary>
public static class RawDataHash
{
    public const int Length = SHA256.HashSizeInBytes;

    public static byte[] Compute(BinaryData content) => SHA256.HashData(content.ToMemory().Span);

    public static bool Matches(BinaryData content, byte[] expected) =>
        CryptographicOperations.FixedTimeEquals(Compute(content), expected);
}
