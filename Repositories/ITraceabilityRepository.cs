using HT_Web.Models.Traceability;

namespace HT_Web.Repositories;

public sealed class TestSummary
{
 public int Failed { get; set; }
 public int Total { get; set; }
}

public sealed class ReworkSummary
{
 public int Reworked { get; set; }
 public int Harnesses { get; set; }
}

public interface ITraceabilityRepository
{
     Task<List<TraceabilityRecord>> GetTraceabilityByFinalLabelAsync(
 string site,
 string finalLabel,
 CancellationToken ct = default);

 Task<List<TraceabilityRecord>> GetTraceabilityByTravelTicketAsync(
 string site,
 string travelTicket,
 CancellationToken ct = default);

 Task<List<SolvedErrorRecord>> GetErrorsAsync(
 string site,
 string travelTicket,
 CancellationToken ct = default);

 Task<List<ErrorSearchResult>> GetEtStationsAsync(
 string site,
 string travelTicket,
 CancellationToken ct = default);

 Task<string?> GetStationFamilyAsync(
 string site,
 string hostname,
 DateTime testDate,
 CancellationToken ct = default);

 Task<(DateTime DateBegin, DateTime DateEnd)?> GetTestDatesAsync(
 string site,
 string hostname,
 DateTime testDate,
 CancellationToken ct = default);

 Task<List<SolvedErrorRecord>> GetErrorsByDateAsync(
 string site,
 string hostname,
 DateTime dateBegin,
 DateTime dateEnd,
 CancellationToken ct = default);

 Task LogTrackingAsync(
        string serialNumber,
        string site,
        string username,
        DateTime timestamp,
        string additionalInfo,
        string type);

    Task<TrackingStatisticsResult> GetTrackingStatisticsAsync(
        DateTime startDate,
        DateTime endDate,
        string? siteFilter,
        List<string> allowedSites);
    Task<TestSummary> GetTestSummaryAsync(
 string site,
 DateTime startDate,
 DateTime endDate,
 IReadOnlyCollection<string> hostnames);
 Task<ReworkSummary> GetReworkSummaryAsync(
 string site,
 DateTime startDate,
 DateTime endDate,
 IReadOnlyCollection<string> hostnames);
 Task<List<ProductionRawRecord>> GetProductionDataAsync(
        string site,
        DateTime startDate,
        DateTime endDate);
    Task<List<TraceabilityRecord>> GetStationHistoryAsync(
        string site,
        string hostname,
        DateTime startDate,
        DateTime endDate);

    Task<List<HostnameLookupItem>> FindHostnamesByBarcodeAsync(
        string site,
        string searchMode,
        string searchValue);

    Task<List<HostnameLookupItem>> FindHostnamesBySiteBanksAsync(
        string site);
    Task<List<SolvedErrorRecord>> GetErrorsByKeysAsync(
        string site,
         List<string> travelTickets,
 DateTime? minDate = null,
 DateTime? maxDate = null,
 CancellationToken ct = default);
 Task<List<StationDefectRecord>> GetStationDefectsAsync(
 string site,
 string hostname,
 DateTime startDate,
 DateTime endDate);
 Task<EtTestOverview?> GetTestOverviewAsync(
 string site,
 string hostname,
 DateTime testDate,
 CancellationToken ct = default);
 Task<List<EtTestOverview>> GetTestsByKeysAsync(
  string site,
 List<string> keys,
 List<string> hosts,
 DateTime minDate,
 DateTime maxDate,
 CancellationToken ct = default);
}