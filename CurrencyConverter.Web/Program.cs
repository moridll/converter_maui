using System.Globalization;
using System.Net;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Web;

var builder = WebApplication.CreateBuilder(args);

var options = builder.Configuration.GetSection("Cbr").Get<CbrOptions>() ?? new CbrOptions();
if (string.IsNullOrWhiteSpace(options.UpstreamUrl))
    options.UpstreamUrl = "https://www.cbr-xml-daily.ru/daily_utf8.xml";
if (string.IsNullOrWhiteSpace(options.CacheDirectory))
    options.CacheDirectory = "data";

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(_ =>
{
    var handler = new SocketsHttpHandler();

    // Системный прокси (WinINET) не должен перехватывать запросы к loopback
    // (тесты, локальное зеркало): для них — прямое соединение.
    var proxy = new WebProxy();
    proxy.BypassList = ["127.0.0.1", "localhost", "::1"];
    handler.Proxy = proxy;

    return new HttpClient(handler)
    {
        BaseAddress = new Uri(options.UpstreamUrl),
        Timeout = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddSingleton<UpstreamClient>();

var store = new JsonFileRatesStore(options.CacheDirectory);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton<RatesProvider>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/api/rates", async (HttpContext context, RatesProvider provider, CancellationToken ct) =>
{
    var dateParam = context.Request.Query["date"].ToString();
    if (!TryParseDate(dateParam, out var requested))
        return Results.BadRequest(new { error = "Ожидался параметр date в формате YYYY-MM-DD." });

    var result = await provider.GetRatesAsync(requested, ct);
    if (result is null)
        return Results.NotFound(new
        {
            requestedDate = requested.ToString("yyyy-MM-dd"),
            error = "Курсы на эту дату и более ранние не найдены."
        });

    return Results.Ok(new RatesResponse(result.RequestedDate, result.ActualDate, result.IsExact, result.Currencies));
});

app.Run();

static bool TryParseDate(string? raw, out DateTime date)
{
    date = default;
    return raw is not null &&
           DateTime.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}

/// <summary>Ответ /api/rates.</summary>
public sealed record RatesResponse(DateTime RequestedDate, DateTime ActualDate, bool IsExact, IReadOnlyList<CurrencyInfo> Currencies);

/// <summary>Точка входа для WebApplicationFactory в тестах.</summary>
public partial class Program;
