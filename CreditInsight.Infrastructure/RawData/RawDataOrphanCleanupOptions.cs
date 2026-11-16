using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// Schedule for removing raw data blobs whose analysis row was never written, for example because the process
/// stopped between the two writes.
/// </summary>
public sealed class RawDataOrphanCleanupOptions
{
    public const string SectionName = "RawDataOrphanCleanup";

    public bool Enabled { get; init; } = true;

    /// <summary>Wait after startup before the first run. A first run on every start keeps cleanup happening even
    /// when the process restarts more often than <see cref="Interval"/>.</summary>
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Time between runs after the first. Orphans are rare and harmless for a while, so once a day is enough.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Minimum blob age before it can be treated as an orphan. A younger blob may still be waiting for its
    /// analysis row, which is written right after it.</summary>
    public TimeSpan GracePeriod { get; init; } = TimeSpan.FromHours(1);
}

public sealed class RawDataOrphanCleanupOptionsValidator : IValidateOptions<RawDataOrphanCleanupOptions>
{
    private static readonly TimeSpan Minimum = TimeSpan.FromMinutes(1);

    public ValidateOptionsResult Validate(string? name, RawDataOrphanCleanupOptions options)
    {
        var failures = new List<string>();
        if (options.InitialDelay < TimeSpan.Zero)
        {
            failures.Add("RawDataOrphanCleanup:InitialDelay must not be negative.");
        }
        if (options.Interval < Minimum)
        {
            failures.Add("RawDataOrphanCleanup:Interval must be at least one minute.");
        }
        if (options.GracePeriod < Minimum)
        {
            failures.Add("RawDataOrphanCleanup:GracePeriod must be at least one minute, or new blobs could be deleted before their row is written.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
