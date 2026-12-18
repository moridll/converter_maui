using System.Globalization;
using System.Text.Json;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;

namespace CurrencyConverter.Web;

/// <summary>
/// Кеш курсов на диске: по одному JSON-файлу на дату (имя — yyyy-MM-dd.json)
/// и метафайл _meta.json с временем последнего обращения к upstream.
/// </summary>
public sealed class JsonFileRatesStore
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] DateFormats = ["yyyy-MM-dd"];

    private readonly string _directory;
    private readonly string _metaFile;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public JsonFileRatesStore(string directory)
    {
        _directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(_directory);
        _metaFile = Path.Combine(_directory, "_meta.json");
    }

    public string CacheDirectory => _directory;

    public void Save(DateTime date, IReadOnlyList<CurrencyInfo> currencies)
    {
        var payload = new StoredRates
        {
            Date = date.Date,
            Currencies = currencies.Select(c => new StoredCurrency(c.Code, c.Name, c.Nominal, c.Value)).ToList()
        };

        File.WriteAllText(PathFor(date), JsonSerializer.Serialize(payload, _jsonOptions));
    }

    public IReadOnlyList<CurrencyInfo>? Load(DateTime date)
    {
        var path = PathFor(date);
        if (!File.Exists(path))
            return null;

        var payload = JsonSerializer.Deserialize<StoredRates>(File.ReadAllText(path));
        if (payload?.Currencies is null || payload.Currencies.Count == 0)
            return null;

        return payload.Currencies
            .Select(c => new CurrencyInfo(c.Code, c.Name, c.Nominal, c.Value))
            .ToList();
    }

    /// <summary>Самая поздняя доступная дата &lt;= requested (откат по дням назад).</summary>
    public DateTime? FindNearestAvailableDate(DateTime requested)
        => DateFallback.FindNearestAvailableDate(requested, AvailableDates());

    public IEnumerable<DateTime> AvailableDates()
    {
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (DateTime.TryParseExact(name, DateFormats, Invariant, DateTimeStyles.None, out var date))
                yield return date.Date;
        }
    }

    public DateTime? LastUpstreamFetchUtc
    {
        get
        {
            if (!File.Exists(_metaFile))
                return null;

            var meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(_metaFile));
            return meta?.LastUpstreamFetchUtc;
        }
    }

    public void MarkUpstreamFetched(DateTime utc)
        => File.WriteAllText(_metaFile, JsonSerializer.Serialize(new Meta { LastUpstreamFetchUtc = utc }, _jsonOptions));

    private string PathFor(DateTime date) => Path.Combine(_directory, $"{date:yyyy-MM-dd}.json");

    private sealed class StoredRates
    {
        public DateTime Date { get; set; }
        public List<StoredCurrency> Currencies { get; set; } = [];
    }

    private sealed record StoredCurrency(string Code, string Name, decimal Nominal, decimal Value);

    private sealed class Meta
    {
        public DateTime LastUpstreamFetchUtc { get; set; }
    }
}
