using System.Net;
using CurrencyConverter.Core.Services;
using Xunit;

namespace CurrencyConverter.Tests;

public class CbrApiServiceTests
{
    private const string OkJson = """
        {
          "requestedDate": "2026-12-20",
          "actualDate": "2026-12-18",
          "isExact": false,
          "currencies": [
            { "code": "USD", "name": "Доллар США", "nominal": 1, "value": 83.2852 },
            { "code": "EUR", "name": "Евро", "nominal": 1, "value": 89.1485 }
          ]
        }
        """;

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; }
            = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty) };

        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(Responder(request));
        }
    }

    private static (CbrApiService Service, FakeHttpMessageHandler Handler) CreateService()
    {
        var handler = new FakeHttpMessageHandler();
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:5210")
        };
        var service = new CbrApiService(client);
        return (service, handler);
    }

    [Fact]
    public async Task GetRatesForDate_Ok_ReturnsMappedResult()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(OkJson) };

        var result = await service.GetRatesForDateAsync(new DateTime(2026, 12, 20));

        Assert.NotNull(result);
        Assert.Equal(new DateTime(2026, 12, 20), result!.RequestedDate);
        Assert.Equal(new DateTime(2026, 12, 18), result.ActualDate);
        Assert.False(result.IsExact);
        Assert.Equal(2, result.Currencies.Count);
        var usd = result.Currencies.Single(c => c.Code == "USD");
        Assert.Equal(83.2852m, usd.Value);
    }

    [Fact]
    public async Task GetRatesForDate_PutsDateInQuery()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(OkJson) };

        await service.GetRatesForDateAsync(new DateTime(2026, 12, 20));

        Assert.Contains("date=2026-12-20", handler.LastRequestUri!.ToString());
    }

    [Fact]
    public async Task GetRatesForDate_NotFound_ReturnsNull()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var result = await service.GetRatesForDateAsync(new DateTime(2026, 12, 20));

        Assert.Null(result);
    }

    [Fact]
    public async Task GetRatesForDate_ServerError_Throws()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<CbrServiceException>(
            () => service.GetRatesForDateAsync(new DateTime(2026, 12, 20)));
    }

    [Fact]
    public async Task GetRatesForDate_BadJson_Throws()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{ not json") };

        await Assert.ThrowsAsync<CbrServiceException>(
            () => service.GetRatesForDateAsync(new DateTime(2026, 12, 20)));
    }

    [Fact]
    public async Task GetRatesForDate_ConnectionLost_Throws()
    {
        var (service, handler) = CreateService();
        handler.Responder = _ => throw new HttpRequestException("connection refused");

        await Assert.ThrowsAsync<CbrServiceException>(
            () => service.GetRatesForDateAsync(new DateTime(2026, 12, 20)));
    }
}
