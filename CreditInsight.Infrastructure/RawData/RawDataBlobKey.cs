namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// The blob name of an analysis's raw provider data is derived from its analysis ID, so SQL stores no key: the
/// analysis row and its blob are found from the same ID.
/// </summary>
public static class RawDataBlobKey
{
    private const string Extension = ".json";

    public static string For(Guid analysisId) => $"{analysisId:D}{Extension}";

    /// <summary>Reverses <see cref="For"/>. Fails for any name this application did not create.</summary>
    public static bool TryGetAnalysisId(string blobKey, out Guid analysisId)
    {
        analysisId = Guid.Empty;
        return blobKey.EndsWith(Extension, StringComparison.Ordinal) &&
               Guid.TryParseExact(blobKey[..^Extension.Length], "D", out analysisId) &&
               // Only the exact form For produces, e.g. not an upper-case variant.
               string.Equals(blobKey, For(analysisId), StringComparison.Ordinal);
    }
}
