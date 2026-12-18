using System.Net;
using System.Text.Json;
using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Services;

/// <summary>
/// Клиент собственного web-сервера (прокси-кеш cbr-xml-daily.ru).
/// Запросы идут не напрямую в зеркало, а на наш сервер: GET /api/rates?date=YYYY-MM-DD.
/// </summary>
public sealed class CbrApiService : ICbrService
{
    private const string RatesEndpoint = "/api/rates";

    private readonly HttpClient _http;

    public CbrApiService(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    public async Task<RatesResult?> GetRatesForDateAsync(DateTime date, CancellationToken cancellationToken = default)
    {
        var url = $"{RatesEndpoint}?date={date:yyyy-MM-dd}";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            var baseUrl = _http.BaseAddress?.ToString() ?? string.Empty;
            throw new CbrServiceException(
                $"Не удалось связаться с сервером курсов ({baseUrl}): {ex.Message}", ex);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        if (!response.IsSuccessStatusCode)
            throw new CbrServiceException($"Сервер курсов вернул ошибку: {(int)response.StatusCode}");

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        RatesDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RatesDto>(body, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new CbrServiceException("Некорректный ответ сервера курсов.", ex);
        }

        if (dto is null || dto.Currencies is null || dto.Currencies.Count == 0)
            return null;

        var currencies = dto.Currencies
            .Where(c => !string.IsNullOrWhiteSpace(c.Code))
            .Select(c => new CurrencyInfo(c.Code, c.Name ?? c.Code, c.Nominal, c.Value))
            .ToList();

        return new RatesResult(dto.RequestedDate, dto.ActualDate, currencies);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private sealed class RatesDto
    {
        public DateTime RequestedDate { get; set; }
        public DateTime ActualDate { get; set; }
        public List<CurrencyDto>? Currencies { get; set; }
    }

    private sealed class CurrencyDto
    {
        public string Code { get; set; } = string.Empty;
        public string? Name { get; set; }
        public decimal Nominal { get; set; }
        public decimal Value { get; set; }
    }
}

/// <summary>Ошибка обращения к серверу курсов (сеть, HTTP-ошибки, формат ответа).</summary>
public sealed class CbrServiceException : Exception
{
    public CbrServiceException(string message) : base(message) { }
    public CbrServiceException(string message, Exception inner) : base(message, inner) { }
}
