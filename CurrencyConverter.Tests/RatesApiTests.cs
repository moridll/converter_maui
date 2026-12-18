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

    /// <summary>Локальный HTTP-сервер, эмулирующий cbr-xml-daily.ru.</summary>
    private sealed class FakeUpstream : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly string _xml;
        private int _callCount;

        public int CallCount => Volatile.Read(ref _callCount);
        public string Url { get; }

        private FakeUpstream(HttpListener listener, string url, string xml)
        {
            _listener = listener;
            Url = url;
            _xml = xml;
        }

        public static FakeUpstream Start(string xml)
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

            var upstream = new FakeUpstream(listener, $"http://127.0.0.1:{port}/daily.xml", xml);
            _ = Task.Run(upstream.HandleLoopAsync);
            return upstream;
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
                var buffer = Encoding.UTF8.GetBytes(_xml);
                ctx.Response.StatusCode = 200;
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

        public static TestServer Create(string upstreamXml, double ttlHours = 1.0)
        {
            var tempDir = Directory.CreateTempSubdirectory("cbr_cache_").FullName;
            var upstream = FakeUpstream.Start(upstreamXml);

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
        using var server = TestServer.Create(SampleXml);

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
        using var server = TestServer.Create(SampleXml);

        var result = await GetRatesAsync(server.Client, "2026-12-18");

        Assert.True(result.IsExact);
        Assert.Equal(new DateTime(2026, 12, 18), result.ActualDate);
    }

    [Fact]
    public async Task GetRates_RepeatedRequests_UpstreamFetchedOnce()
    {
        using var server = TestServer.Create(SampleXml);

        for (var i = 0; i < 3; i++)
            await GetRatesAsync(server.Client, "2026-12-18");

        Assert.Equal(1, server.Upstream.CallCount);
    }

    [Fact]
    public async Task GetRates_TtlExpired_RefetchesUpstream()
    {
        using var server = TestServer.Create(SampleXml, ttlHours: 0);

        await GetRatesAsync(server.Client, "2026-12-18");
        await GetRatesAsync(server.Client, "2026-12-18");

        Assert.Equal(2, server.Upstream.CallCount);
    }

    [Fact]
    public async Task GetRates_CacheFilesAreWritten()
    {
        using var server = TestServer.Create(SampleXml);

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
    public async Task Health_ReturnsOk()
    {
        using var server = TestServer.Create(SampleXml);

        var response = await server.Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
