namespace HT_Web.Repositories;

// One place for the date-range safety limit, enforced in the repository layer so every
// code path (not only the UI pages) is protected from unbounded queries.
public static class QueryLimits
{
    public const int DefaultMaxMonths = 3;

    public static void EnsureMaxRange(DateTime start, DateTime end, int maxMonths = DefaultMaxMonths)
    {
        // +1 day of slack: some callers pass an exclusive end date (end date + 1 day).
        if (end.Date > start.Date.AddMonths(maxMonths).AddDays(1))
            throw new InvalidOperationException(
                $"Selected period cannot exceed {maxMonths} months (production safety limit).");
    }
}