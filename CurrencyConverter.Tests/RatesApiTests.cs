using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CurrencyConverter.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace CurrencyConverter.Tests.Web;

public class RatesApiTests
{
    private const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <ValCurs Date="18.12.2026" name="Foreign Currency Market">
          <Valute ID="R01235"><NumCode>840</NumCode><CharCode>USD</CharCode><Nominal>1</Nominal><Name>Доллар США</Name><Value>83,2852</Value><VunitRate>83,2852</VunitRate></Valute>
          <Valute ID="R01239"><NumCode>978</NumCode><CharCode>EUR</CharCode><Nominal>1</Nominal><Name>Евро</Name><Value>89,1485</Value><VunitRate>89,1485</VunitRate></Valute>
          <Valute ID="R01820"><NumCode>392</NumCode><CharCode>JPY</CharCode><Nominal>100</Nominal><Name>Иен</Name><Value>51,3979</Value><VunitRate>0,513979</VunitRate></Valute>
        </ValCurs>
        """;

    private const string ErrorXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <error>
          <header>Ошибка: курс ЦБ РФ на эту дату не задан</header>
        </error>
        """;

    /// <summary>
    /// Локальный HTTP-сервер, эмулирующий cbr-xml-daily.ru:
    /// «сегодняшний» URL отдаёт dailyXml, архивные URL (/archive/yyyy/MM/dd/...) —
    /// XML из словаря archives (отсутствующая дата — 404).
    /// </summary>
    private sealed class FakeUpstream : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly string _dailyXml;
        private readonly Dictionary<string, string> _archives;
        private readonly List<string> _requestedPaths = [];
        private readonly object _pathLock = new();
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);
        public string Url { get; }

        public IReadOnlyList<string> RequestedPaths
        {
            get
            {
                lock (_pathLock)
                    return _requestedPaths.ToList();
            }
        }

        private FakeUpstream(HttpListener listener, string url, string dailyXml, Dictionary<string, string> archives)
        {
            _listener = listener;
            Url = url;
            _dailyXml = dailyXml;
            _archives = archives;
        }

        public static FakeUpstream Start(string dailyXml, Dictionary<string, string>? archives = null)
        {
            HttpListener? listener = null;
            var port = 0;
            for (var candidatePort = 18080; candidatePort < 19000; candidatePort++)
            {
                var candidate = new HttpListener();
                candidate.Prefixes.Add($"http://127.0.0.1:{candidatePort}/");
                try
                {
                    candidate.Start();
                    listener = candidate;
                    port = candidatePort;
                    break;
                }
                catch (HttpListenerException)
                {
                    // Порт занят — пробуем следующий.
                }
            }

            if (listener is null)
                throw new InvalidOperationException("Не удалось найти свободный порт для тестового upstream-сервера.");

            var upstream = new FakeUpstream(
                listener, $"http://127.0.0.1:{port}/daily.xml", dailyXml, archives ?? new Dictionary<string, string>());
            _ = Task.Run(upstream.HandleLoopAsync);
            return upstream;
        }

        /// <summary>Сколько раз запрашивали ровно этот path.</summary>
        public int CountPath(string path)
        {
            lock (_pathLock)
                return _requestedPaths.Count(p => p == path);
        }

        private async Task HandleLoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await Task.Run(() => _listener.GetContext()).ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                Interlocked.Increment(ref _callCount);
                var path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
                lock (_pathLock)
                    _requestedPaths.Add(path);

                int status;
                string body;
                if (path.StartsWith("/archive/", StringComparison.OrdinalIgnoreCase))
                {
                    // /archive/yyyy/MM/dd/daily_utf8.xml
                    var segments = path.Split('/');
                    var dateKey = $"{segments[2]}-{segments[3]}-{segments[4]}";
                    if (_archives.TryGetValue(dateKey, out var archiveXml))
                    {
                        status = 200;
                        body = archiveXml;
                    }
                    else
                    {
                        status = 404;
                        body = string.Empty;
                    }
                }
                else
                {
                    status = 200;
                    body = _dailyXml;
                }

                var buffer = Encoding.UTF8.GetBytes(body);
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "text/xml";
                await ctx.Response.OutputStream.WriteAsync(buffer).ConfigureAwait(false);
                ctx.Response.Close();
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            _listener.Close();
        }
    }

    private sealed class TestServer : IDisposable
    {
        public WebApplicationFactory<Program> Factory { get; }
        public HttpClient Client { get; }
        public FakeUpstream Upstream { get; }
        public string TempDir { get; }

        private TestServer(WebApplicationFactory<Program> factory, HttpClient client, FakeUpstream upstream, string tempDir)
        {
            Factory = factory;
            Client = client;
            Upstream = upstream;
            TempDir = tempDir;
        }

        public static TestServer Create(string dailyXml, double ttlHours = 1.0, Dictionary<string, string>? archives = null)
        {
            var tempDir = Directory.CreateTempSubdirectory("cbr_cache_").FullName;
            var upstream = FakeUpstream.Start(dailyXml, archives);

            var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseSetting("Cbr:CacheDirectory", tempDir);
                    builder.UseSetting("Cbr:UpstreamUrl", upstream.Url);
                    builder.UseSetting("Cbr:CacheTtlHours", ttlHours.ToString(CultureInfo.InvariantCulture));
                });

            return new TestServer(factory, factory.CreateClient(), upstream, tempDir);
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            Upstream.Dispose();
            try
            {
                Directory.Delete(TempDir, true);
            }
            catch (IOException)
            {
                // не критично для тестов
            }
        }
    }

    private sealed record CurrencyDto(string Code, string Name, decimal Nominal, decimal Value);
    private sealed record RatesDto(DateTime RequestedDate, DateTime ActualDate, bool IsExact, IReadOnlyList<CurrencyDto> Currencies);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static async Task<RatesDto> GetRatesAsync(HttpClient client, string date)
    {
        var response = await client.GetAsync($"/api/rates?date={date}");
        Assert.True(response.IsSuccessStatusCode, $"Ожидался 2xx, получен {(int)response.StatusCode}");
        var body = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<RatesDto>(body, Json)!;
    }

    [Fact]
    public async Task GetRates_WeekendRequested_ReturnsLatestNotAfterRequested()
    {
        using var server = TestServer.Create(SampleXml, archives: ArchiveWith("2026-12-18", SampleXml));

        var result = await GetRatesAsync(server.Client, "2026-12-20");

        Assert.Equal(new DateTime(2026, 12, 20), result.RequestedDate);
        Assert.Equal(new DateTime(2026, 12, 18), result.ActualDate);
        Assert.False(result.IsExact);
        Assert.Equal(3, result.Currencies.Count);

        var usd = result.Currencies.Single(c => c.Code == "USD");
        Assert.Equal(83.2852m, usd.Value);
    }

    [Fact]
    public async Task GetRates_ExactDate_IsExactTrue()
    {
        using var server = TestServer.Create(SampleXml, archives: ArchiveWith("2026-12-18", SampleXml));

        var result = await GetRatesAsync(server.Client, "2026-12-18");

        Assert.True(result.IsExact);
        Assert.Equal(new DateTime(2026, 12, 18), result.ActualDate);
    }

    [Fact]
    public async Task GetRates_RepeatedRequests_UpstreamFetchedOnce()
    {
        using var server = TestServer.Create(SampleXml, archives: ArchiveWith("2026-12-18", SampleXml));

        for (var i = 0; i < 3; i++)
            await GetRatesAsync(server.Client, "2026-12-18");

        Assert.Equal(1, server.Upstream.CallCount);
    }

    [Fact]
    public async Task GetRates_TtlExpired_RefetchesUpstream()
    {
        using var server = TestServer.Create(SampleXml, ttlHours: 0, archives: ArchiveWith("2026-12-18", SampleXml));

        await GetRatesAsync(server.Client, "2026-12-18");
        await GetRatesAsync(server.Client, "2026-12-18");

        Assert.Equal(2, server.Upstream.CallCount);
    }

    [Fact]
    public async Task GetRates_CacheFilesAreWritten()
    {
        using var server = TestServer.Create(SampleXml, archives: ArchiveWith("2026-12-18", SampleXml));

        await GetRatesAsync(server.Client, "2026-12-18");

        Assert.True(File.Exists(Path.Combine(server.TempDir, "2026-12-18.json")));
    }

    [Fact]
    public async Task GetRates_InvalidDate_ReturnsBadRequest()
    {
        using var server = TestServer.Create(SampleXml);

        var response = await server.Client.GetAsync("/api/rates?date=garbage");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetRates_MissingDate_ReturnsBadRequest()
    {
        using var server = TestServer.Create(SampleXml);

        var response = await server.Client.GetAsync("/api/rates");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetRates_NoDataAnywhere_ReturnsNotFound()
    {
        using var server = TestServer.Create(ErrorXml);

        var response = await server.Client.GetAsync("/api/rates?date=2026-12-18");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetRates_HistoricalDate_FetchesFromArchive()
    {
        var date = DateTime.Today.AddDays(-4);
        var archives = new Dictionary<string, string>
        {
            [date.ToString("yyyy-MM-dd")] = MakeSampleXml(date, usdValue: "82,0000")
        };
        using var server = TestServer.Create(SampleXml, archives: archives);

        var result = await GetRatesAsync(server.Client, date.ToString("yyyy-MM-dd"));

        Assert.True(result.IsExact);
        Assert.Equal(date.Date, result.ActualDate);
        var usd = result.Currencies.Single(c => c.Code == "USD");
        Assert.Equal(82.0m, usd.Value);

        // Запрос ушёл в архив (не на «сегодняшний» URL), и дата закеширована на диск.
        Assert.Contains($"/archive/{date:yyyy}/{date:MM}/{date:dd}/daily_utf8.xml", server.Upstream.RequestedPaths);
        Assert.True(File.Exists(Path.Combine(server.TempDir, $"{date:yyyy-MM-dd}.json")));
    }

    [Fact]
    public async Task GetRates_HistoricalDate_CachedAfterFirstFetch()
    {
        var date = DateTime.Today.AddDays(-4);
        var archives = new Dictionary<string, string>
        {
            [date.ToString("yyyy-MM-dd")] = MakeSampleXml(date)
        };
        using var server = TestServer.Create(SampleXml, archives: archives);

        await GetRatesAsync(server.Client, date.ToString("yyyy-MM-dd"));
        await GetRatesAsync(server.Client, date.ToString("yyyy-MM-dd"));

        // Архив запрашен ровно один раз; «сегодняшний» URL не задействован.
        Assert.Equal(1, server.Upstream.CountPath($"/archive/{date:yyyy}/{date:MM}/{date:dd}/daily_utf8.xml"));
        Assert.DoesNotContain("/daily.xml", server.Upstream.RequestedPaths);
    }

    [Fact]
    public async Task GetRates_HistoricalWeekend_FallsBackToEarlierArchivedDate()
    {
        var missing = DateTime.Today.AddDays(-4);
        var available = DateTime.Today.AddDays(-5);
        var archives = new Dictionary<string, string>
        {
            [available.ToString("yyyy-MM-dd")] = MakeSampleXml(available)
        };
        using var server = TestServer.Create(SampleXml, archives: archives);

        var result = await GetRatesAsync(server.Client, missing.ToString("yyyy-MM-dd"));

        Assert.False(result.IsExact);
        Assert.Equal(missing.Date, result.RequestedDate);
        Assert.Equal(available.Date, result.ActualDate);
    }

    [Fact]
    public async Task GetRates_HistoricalDate_NoDataAnywhere_ReturnsNotFound()
    {
        using var server = TestServer.Create(ErrorXml);

        var response = await server.Client.GetAsync(
            $"/api/rates?date={DateTime.Today.AddDays(-3):yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Health_ReturnsOk()
    {
        using var server = TestServer.Create(SampleXml);

        var response = await server.Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Словарь архива: одна дата → XML.</summary>
    private static Dictionary<string, string> ArchiveWith(string dateKey, string xml)
        => new() { [dateKey] = xml };

    /// <summary>XML в формате cbr-xml-daily.ru на заданную дату.</summary>
    private static string MakeSampleXml(DateTime date, string usdValue = "83,2852") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <ValCurs Date="{date:dd.MM.yyyy}" name="Foreign Currency Market">
          <Valute ID="R01235"><NumCode>840</NumCode><CharCode>USD</CharCode><Nominal>1</Nominal><Name>Доллар США</Name><Value>{usdValue}</Value><VunitRate>{usdValue}</VunitRate></Valute>
          <Valute ID="R01239"><NumCode>978</NumCode><CharCode>EUR</CharCode><Nominal>1</Nominal><Name>Евро</Name><Value>89,1485</Value><VunitRate>89,1485</VunitRate></Valute>
        </ValCurs>
        """;
}
