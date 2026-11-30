using HT_Web.Models.Traceability;
using HT_Web.Repositories;
using Microsoft.Extensions.Logging;

namespace HT_Web.Services.Traceability;

public class TraceabilityService : ITraceabilityService
{
    private readonly ITraceabilityRepository _repository;
    private readonly ILogger<TraceabilityService> _logger;

    public TraceabilityService(
        ITraceabilityRepository repository,
        ILogger<TraceabilityService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<TraceabilitySearchResult> SearchAsync(TraceabilitySearchRequest request)
    {
        var result = await SearchProcessHistoryAsync(request);
        result.Errors = await SearchErrorsAsync(request, result.ProcessHistory, result.ErrorSearchKeys, result.EtTestWindows);
        return result;
    }

    public async Task<TraceabilitySearchResult> SearchProcessHistoryAsync(TraceabilitySearchRequest request)
    {
        var result = new TraceabilitySearchResult();
        var searchKeys = new List<string>();

        if (request.IsFinalLabel)
        {
            var initial = await _repository.GetTraceabilityByFinalLabelAsync(
                request.Site,
                request.SearchValue);

            if (initial.Count > 0)
            {
                var first = initial[0];

                if (!string.IsNullOrWhiteSpace(first.TravelTicketLabel))
                    searchKeys.Add(first.TravelTicketLabel);
                if (!string.IsNullOrWhiteSpace(first.SecondLabel))
                    searchKeys.Add(first.SecondLabel);
                if (!string.IsNullOrWhiteSpace(first.ThirdTravelTicketLabel))
                    searchKeys.Add(first.ThirdTravelTicketLabel);
                if (!string.IsNullOrWhiteSpace(first.FourthTravelTicketLabel))
                    searchKeys.Add(first.FourthTravelTicketLabel);

                if (searchKeys.Count > 0)
                {
                    result.ProcessHistory = await _repository.GetTraceabilityByTravelTicketAsync(
                        request.Site,
                        searchKeys[0]);

                    if (result.ProcessHistory.Count > 15)
                    {
                        result.ProcessHistory = initial;
                    }
                }
                else
                {
                    result.ProcessHistory = initial;
                }
            }
        }
        else
        {
            result.ProcessHistory = await _repository.GetTraceabilityByTravelTicketAsync(
                request.Site,
                request.SearchValue);

            searchKeys.Add(request.SearchValue);

            // Also gather any IN_Barcode_1..3 from the retrieved rows
            foreach (var row in result.ProcessHistory)
            {
                if (!string.IsNullOrWhiteSpace(row.SecondLabel)) searchKeys.Add(row.SecondLabel);
                if (!string.IsNullOrWhiteSpace(row.ThirdTravelTicketLabel)) searchKeys.Add(row.ThirdTravelTicketLabel);
                if (!string.IsNullOrWhiteSpace(row.FourthTravelTicketLabel)) searchKeys.Add(row.FourthTravelTicketLabel);
            }
        }

        searchKeys = searchKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var distinctEtTargets = ExtractDistinctEtTargets(result.ProcessHistory);

        // Date window for fast indexed dbo.tests Part/Batch lookup (30 days before earliest test to +1 day)
        DateTime? minTestDate = result.ProcessHistory.Count > 0
            ? result.ProcessHistory.Min(x => x.TestDate).AddDays(-7)
            : null;
        DateTime? maxTestDate = result.ProcessHistory.Count > 0
            ? result.ProcessHistory.Max(x => x.TestDate).AddDays(1)
            : null;

        // Run HarnessInformation, ET test windows, and Part/Batch dbo.tests (including NOK) IN PARALLEL
        var familyTask = ResolveHarnessInformationAsync(request.Site, request.SearchValue, distinctEtTargets);
        var etWindowsTask = FetchEtTestWindowsAsync(request.Site, distinctEtTargets);
        var keyTestsTask = _repository.GetTestsByKeysAsync(request.Site, searchKeys, minTestDate, maxTestDate);

        await Task.WhenAll(familyTask, etWindowsTask, keyTestsTask);

        result.HarnessInformation = await familyTask;

        // Combine dbo.tests rows from Part/Batch (includes NOK) + ET station windows
        var allRawTests = new List<EtTestOverview>();
        allRawTests.AddRange(await keyTestsTask);
        allRawTests.AddRange(await etWindowsTask);

        // Resolve ProcessName (Bank _XX -> ProcessHistory Station fallback) and merge duplicate rows except Hostname
        result.EtTestWindows = await ResolveAndGroupTestsAsync(request.Site, allRawTests, result.ProcessHistory);

        var latest = result.EtTestWindows.OrderByDescending(x => x.DateEnd).FirstOrDefault();
        if (latest is not null)
        {
            latest.TotalEtTestsCount = result.EtTestWindows.Count;
            result.LatestEtTest = latest;
        }

        // Sort Process History ASC by TestDate
        result.ProcessHistory = GroupProcessHistory(result.ProcessHistory)
            .OrderBy(x => x.TestDate)
            .ToList();

        result.ErrorSearchKeys = searchKeys;
        return result;
    }

    public async Task<List<SolvedErrorRecord>> SearchErrorsAsync(
        TraceabilitySearchRequest request,
        List<TraceabilityRecord> processHistory,
        List<string> searchKeys,
        List<EtTestOverview>? cachedEtWindows = null)
    {
        var testWindows = cachedEtWindows;
        if (testWindows is null)
        {
            var distinctEtTargets = ExtractDistinctEtTargets(processHistory);
            testWindows = await FetchEtTestWindowsAsync(request.Site, distinctEtTargets);
        }

        // Query solvederrors strictly on each exact (Hostname, DateBegin..DateEnd) test window (fast index seek < 1s)
        var targetWindows = testWindows
            .Where(w => w.DateEnd >= w.DateBegin && (w.DateEnd - w.DateBegin).TotalHours <= 6)
            .SelectMany(w => w.Hostname
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(h => (Host: h, w.DateBegin, w.DateEnd)))
            .Distinct()
            .ToList();

        List<SolvedErrorRecord> combinedRawErrors;

        if (targetWindows.Count > 0)
        {
            var tasks = targetWindows.Select(w =>
                _repository.GetErrorsByDateAsync(request.Site, w.Host, w.DateBegin, w.DateEnd));

            var results = await Task.WhenAll(tasks);
            combinedRawErrors = results.SelectMany(x => x).ToList();
        }
        else
        {
            // Fallback ONLY if dbo.tests returned zero windows (tight 24h bound)
            DateTime? minDate = processHistory.Count > 0 ? processHistory.Min(x => x.TestDate).AddHours(-12) : null;
            DateTime? maxDate = processHistory.Count > 0 ? processHistory.Max(x => x.TestDate).AddHours(12) : null;
            combinedRawErrors = await _repository.GetErrorsByKeysAsync(request.Site, searchKeys, minDate, maxDate);
        }

        var groupedErrors = GroupErrorRecords(combinedRawErrors)
            .OrderBy(x => x.StartDate)
            .ToList();

        _ = Task.Run(async () =>
        {
            try
            {
                var searchType = request.IsFinalLabel ? "Final Label" : "Travel Ticket";
                var user = string.IsNullOrWhiteSpace(request.Username) ? "Unknown" : request.Username;
                var info = $"Steps: {processHistory.Count}, Errors: {groupedErrors.Count} - HT_Web";

                await _repository.LogTrackingAsync(
                    request.SearchValue,
                    request.Site,
                    user,
                    DateTime.Now,
                    info,
                    searchType);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write tracking log for {SearchValue}", request.SearchValue);
            }
        });

        return groupedErrors;
    }

    private async Task<List<EtTestOverview>> ResolveAndGroupTestsAsync(
        string site,
        List<EtTestOverview> rawTests,
        List<TraceabilityRecord> history)
    {
        if (rawTests.Count == 0)
            return new List<EtTestOverview>();

        // Deduplicate raw (Hostname, DateBegin, DateEnd, State) first
        var uniqueTests = rawTests
            .Where(t => !string.IsNullOrWhiteSpace(t.Hostname))
            .GroupBy(t => (Host: t.Hostname.Trim().ToUpperInvariant(), t.DateBegin, t.DateEnd, t.State))
            .Select(g => g.First())
            .ToList();

        // Lookup Bank for each distinct (Hostname, DateEnd) in parallel to detect _ET/_CT/_VT/_TM
        var bankLookupTasks = uniqueTests
            .Where(t => string.IsNullOrWhiteSpace(t.Bank))
            .Select(t => (Host: t.Hostname.Trim(), t.DateEnd))
            .Distinct()
            .Select(async pair =>
            {
                var bank = await _repository.GetStationFamilyAsync(site, pair.Host, pair.DateEnd);
                return (Key: (pair.Host.ToUpperInvariant(), pair.DateEnd), Bank: bank);
            });

        var bankResults = await Task.WhenAll(bankLookupTasks);
        var bankMap = bankResults
            .GroupBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.First().Bank);

        // Build Hostname -> Station map from ProcessHistory as fallback
        var hostStationMap = history
            .Where(h => !string.IsNullOrWhiteSpace(h.Hostname) && !string.IsNullOrWhiteSpace(h.Station))
            .SelectMany(h => h.Hostname
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(host => (Host: host.ToUpperInvariant(), Station: h.Station!)))
            .GroupBy(x => x.Host)
            .ToDictionary(g => g.Key, g => g.First().Station);

        foreach (var t in uniqueTests)
        {
            var hostKey = t.Hostname.Trim().ToUpperInvariant();
            var bank = !string.IsNullOrWhiteSpace(t.Bank) ? t.Bank : (bankMap.TryGetValue((hostKey, t.DateEnd), out var b) ? b : null);
            hostStationMap.TryGetValue(hostKey, out var historyStation);
            t.ProcessName = ResolveProcessName(bank, historyStation);
        }

        // Merge rows that have identical data except Hostname -> "Host1 / Host2" and sort ASC
        return uniqueTests
            .GroupBy(t => new { t.DateBegin, t.DateEnd, t.State, t.ProcessName })
            .Select(g =>
            {
                var first = g.First();
                var hosts = g
                    .Select(x => x.Hostname.Trim())
                    .Where(h => !string.IsNullOrWhiteSpace(h))
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                return new EtTestOverview
                {
                    DateBegin = first.DateBegin,
                    DateEnd = first.DateEnd,
                    State = first.State,
                    ProcessName = first.ProcessName,
                    Hostname = string.Join(" / ", hosts)
                };
            })
            .OrderBy(x => x.DateBegin)
            .ToList();
    }

    private static string ResolveProcessName(string? bank, string? historyStation)
    {
        // 1. Check Bank ending with '_' + 2 characters (e.g. _ET, _TE, _CT, _TC, _VT, _TV, _TM)
        if (!string.IsNullOrWhiteSpace(bank))
        {
            var parts = bank.Split('_', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].Length == 2)
            {
                var suffix = parts[^1].ToUpperInvariant();
                var mapped = suffix switch
                {
                    "ET" or "TE" => "Electrical Test",
                    "CT" or "TC" => "Clip Test",
                    "VT" or "TV" => "Vision Test",
                    "TM" => "Torque Machine",
                    _ => null
                };
                if (mapped is not null)
                    return mapped;
            }
        }

        // 2. Fallback to ProcessHistory Station name for this Hostname
        if (!string.IsNullOrWhiteSpace(historyStation))
        {
            if (historyStation.Contains("Elec", StringComparison.OrdinalIgnoreCase)
                || historyStation.Contains("ET", StringComparison.OrdinalIgnoreCase)
                || historyStation.Contains("Electrical", StringComparison.OrdinalIgnoreCase))
                return "Electrical Test";

            if (historyStation.Contains("Torque", StringComparison.OrdinalIgnoreCase))
                return "Torque Machine";

            if (historyStation.Contains("Clip", StringComparison.OrdinalIgnoreCase))
                return "Clip Test";

            if (historyStation.Contains("Vision", StringComparison.OrdinalIgnoreCase))
                return "Vision Test";

            return historyStation;
        }

        return "Electrical Test";
    }

    private async Task<List<EtTestOverview>> FetchEtTestWindowsAsync(
        string site,
        List<(string Host, DateTime TestDate)> etTargets)
    {
        if (etTargets.Count == 0)
            return new List<EtTestOverview>();

        var tasks = etTargets.Select(async target =>
        {
            var test = await _repository.GetTestOverviewAsync(site, target.Host, target.TestDate);
            if (test is null) return null;
            if ((target.TestDate - test.DateBegin).TotalHours > 5) return null;
            if (string.IsNullOrWhiteSpace(test.Hostname)) test.Hostname = target.Host;
            return test;
        });

        var results = await Task.WhenAll(tasks);
        return results.Where(x => x is not null).Select(x => x!).ToList();
    }

    private static List<(string Host, DateTime TestDate)> ExtractDistinctEtTargets(List<TraceabilityRecord> history)
    {
        return history
            .Where(r => IsEtStation(r.Station) && !string.IsNullOrWhiteSpace(r.Hostname))
            .SelectMany(r => r.Hostname
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(h => (Host: h, r.TestDate)))
            .Distinct()
            .ToList();
    }

    private async Task<HarnessInformation?> ResolveHarnessInformationAsync(
        string site,
        string serialNumber,
        List<(string Host, DateTime TestDate)> etTargets)
    {
        if (etTargets.Count == 0)
            return null;

        var bankTasks = etTargets.Select(t => _repository.GetStationFamilyAsync(site, t.Host, t.TestDate));
        var banks = await Task.WhenAll(bankTasks);

        foreach (var bank in banks)
        {
            if (string.IsNullOrWhiteSpace(bank))
                continue;

            var parts = bank.Split('_', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 5
                && parts[^2].StartsWith("L", StringComparison.OrdinalIgnoreCase)
                && (parts[^1].Equals("ET", StringComparison.OrdinalIgnoreCase) || parts[^1].Equals("CT", StringComparison.OrdinalIgnoreCase)))
            {
                var customerCode = parts[0].ToUpperInvariant();
                var customer = customerCode switch
                {
                    "PSA" or "STL" => "STELLANTIS",
                    "TYT" or "TOY" => "TOYOTA",
                    "SUZ" => "SUZUKI",
                    "RNLT" or "RENA" or "RSA" or "RNL" or "RNT" => "RENAULT",
                    "NIS" or "NISS" or "NSN" => "NISSAN",
                    _ => customerCode
                };

                return new HarnessInformation
                {
                    SerialNumber = serialNumber,
                    Customer = customer,
                    Project = parts[1],
                    Family = string.Join("_", parts.Skip(2).Take(parts.Length - 4)),
                    Line = parts[^2]
                };
            }
        }

        return null;
    }

    private static List<TraceabilityRecord> GroupProcessHistory(List<TraceabilityRecord> records)
    {
        if (records.Count <= 1) return records;
        return records
            .GroupBy(r => new
            {
                Reference = r.Reference ?? string.Empty,
                TravelTicketLabel = r.TravelTicketLabel ?? string.Empty,
                Station = r.Station ?? string.Empty,
                SecondLabel = r.SecondLabel ?? string.Empty,
                ThirdTravelTicketLabel = r.ThirdTravelTicketLabel ?? string.Empty,
                FourthTravelTicketLabel = r.FourthTravelTicketLabel ?? string.Empty,
                FinalLabel = r.FinalLabel ?? string.Empty,
                r.TestDate,
                Reworked = r.Reworked ?? string.Empty,
                ReworkId = r.ReworkId ?? string.Empty
            })
            .Select(g =>
            {
                var first = g.First();
                var hostnames = g.Select(x => x.Hostname?.Trim()).Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.OrdinalIgnoreCase);
                return new TraceabilityRecord
                {
                    Reference = first.Reference, TravelTicketLabel = first.TravelTicketLabel, Station = first.Station,
                    SecondLabel = first.SecondLabel, ThirdTravelTicketLabel = first.ThirdTravelTicketLabel, FourthTravelTicketLabel = first.FourthTravelTicketLabel,
                    FinalLabel = first.FinalLabel, TestDate = first.TestDate, Reworked = first.Reworked, ReworkId = first.ReworkId,
                    Hostname = string.Join(" / ", hostnames)
                };
            }).ToList();
    }

    private static List<SolvedErrorRecord> GroupErrorRecords(List<SolvedErrorRecord> errors)
    {
        if (errors.Count <= 1) return errors;
        return errors
            .GroupBy(e => new
            {
                Reference = e.Reference ?? string.Empty, Batch = e.Batch ?? string.Empty, TravelTicketLabel = e.TravelTicketLabel ?? string.Empty,
                WorkerId = e.WorkerId ?? string.Empty, e.ErrorType, Tmp01 = e.Tmp01 ?? string.Empty, Tmp02 = e.Tmp02 ?? string.Empty,
                Object = e.Object ?? string.Empty, Wire1 = e.Wire1 ?? string.Empty, Wire2 = e.Wire2 ?? string.Empty, Way = e.Way ?? string.Empty,
                e.StartDate, e.EndDate, e.TimeU, CPV1 = e.CPV1 ?? string.Empty, CPV2 = e.CPV2 ?? string.Empty, CPV3 = e.CPV3 ?? string.Empty, CPV4 = e.CPV4 ?? string.Empty
            })
            .Select(g =>
            {
                var first = g.First();
                var hostnames = g.Select(x => x.Hostname?.Trim()).Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.OrdinalIgnoreCase);
                return new SolvedErrorRecord
                {
                    Reference = first.Reference, Batch = first.Batch, TravelTicketLabel = first.TravelTicketLabel, WorkerId = first.WorkerId,
                    ErrorType = first.ErrorType, Tmp01 = first.Tmp01, Tmp02 = first.Tmp02, Object = first.Object, Wire1 = first.Wire1,
                    Wire2 = first.Wire2, Way = first.Way, StartDate = first.StartDate, EndDate = first.EndDate, TimeU = first.TimeU,
                    CPV1 = first.CPV1, CPV2 = first.CPV2, CPV3 = first.CPV3, CPV4 = first.CPV4, Hostname = string.Join(" / ", hostnames)
                };
            }).ToList();
    }

    private static bool IsEtStation(string? station)
    {
        if (string.IsNullOrWhiteSpace(station)) return false;
        return station.Contains("ET", StringComparison.OrdinalIgnoreCase)
            || station.Contains("ELEC", StringComparison.OrdinalIgnoreCase)
            || station.Contains("ELECTRIC", StringComparison.OrdinalIgnoreCase)
            || station.Contains("Test Electric", StringComparison.OrdinalIgnoreCase);
    }
}