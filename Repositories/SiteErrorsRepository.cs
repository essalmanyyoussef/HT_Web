using Dapper;
using HT_Web.Data;
using HT_Web.Models.Traceability;

namespace HT_Web.Repositories;

public interface ISiteErrorsRepository
{
Task<List<SiteErrorRow>> GetSiteErrorsAsync(string site, DateTime startDate, DateTime endDate);
}

// Read-only. Daily defect totals per station, bank and defect location.
public sealed class SiteErrorsRepository : ISiteErrorsRepository
{
private readonly SqlConnectionFactory _connectionFactory;

public SiteErrorsRepository(SqlConnectionFactory connectionFactory)
{
_connectionFactory = connectionFactory;
}

public async Task<List<SiteErrorRow>> GetSiteErrorsAsync(string site, DateTime startDate, DateTime endDate)
{
QueryLimits.EnsureMaxRange(startDate, endDate);
// Newest run per hour, so a re-run never counts twice. Hours are added up to days here to keep the result small.
const string sql = @"
WITH LatestRows AS (
SELECT
[Date],
[Type],
[Hostname],
[Bank],
[Counterpart1],
[Counterpart2],
[EntryCount],
[TotalTimeU],
ROW_NUMBER() OVER (
PARTITION BY [Date], [Hour], [Type], [Hostname], [Bank], [Counterpart1], [Counterpart2]
ORDER BY [RunTimestamp] DESC
) AS rn
FROM dbo.AggregatedSolvedErrors WITH (NOLOCK)
WHERE [Date] BETWEEN @StartDate AND @EndDate
AND [AggregationName] = 'SolvedErrorsAggregation'
)
SELECT
CAST([Date] AS date) AS [Date],
CAST([Type] AS int) AS [Type],
[Hostname],
[Bank],
[Counterpart1],
[Counterpart2],
CAST(SUM([EntryCount]) AS int) AS [EntryCount],
CAST(SUM(CAST([TotalTimeU] AS bigint)) AS bigint) AS [TotalTimeU]
FROM LatestRows
WHERE rn = 1
GROUP BY CAST([Date] AS date), [Type], [Hostname], [Bank], [Counterpart1], [Counterpart2]
OPTION (RECOMPILE);";

using var connection = _connectionFactory.CreateConnection(site);
await connection.OpenAsync();

var rows = (await connection.QueryAsync<SiteErrorRow>(
new CommandDefinition(
sql,
new { StartDate = startDate.Date, EndDate = endDate.Date },
commandTimeout: 120))).ToList();

foreach (var row in rows)
{
SiteErrorBank.Prepare(row);
}

return rows;
}
}

