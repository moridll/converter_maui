using System.Diagnostics;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;
using CurrencyConverter.Core.ViewModels;
using Xunit;

namespace CurrencyConverter.Tests;

public class ConverterViewModelTests
{
    /// <summary>Воскресенье — курсов нет, ожидаем откат на пятницу.</summary>
    private static readonly DateTime RequestedDate = new(2026, 12, 20);
    private static readonly DateTime ActualDate = new(2026, 12, 18);

    private static readonly CurrencyInfo Usd = new("USD", "Доллар США", 1, 83.2852m);
    private static readonly CurrencyInfo Eur = new("EUR", "Евро", 1, 89.1485m);
    private static readonly CurrencyInfo Jpy = new("JPY", "Иен", 100, 51.3979m);

    private sealed class FakeCbrService : ICbrService
    {
        public RatesResult? Result;
        public Exception? ExceptionToThrow;
        public int CallCount;
        public DateTime? LastRequestedDate;

        public Task<RatesResult?> GetRatesForDateAsync(DateTime date, CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastRequestedDate = date;
            if (ExceptionToThrow is not null)
                throw ExceptionToThrow;

            return Task.FromResult(Result);
        }
    }

    private static (ConverterViewModel Vm, FakeCbrService Service) CreateVm()
    {
        var service = new FakeCbrService();
        var vm = new ConverterViewModel(service, RequestedDate);
        return (vm, service);
    }

    private static RatesResult MakeResult(DateTime requested, DateTime actual, params CurrencyInfo[] currencies)
        => new(requested, actual, currencies);

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
            await Task.Delay(10);

        Assert.True(condition(), "Условие не выполнилось за отведённое время.");
    }

    [Fact]
    public async Task LoadAsync_PopulatesCurrencies_SelectsUsdEurByDefault()
    {
        var (vm, service) = CreateVm();
        service.Result = MakeResult(RequestedDate, ActualDate, Jpy, Usd, Eur);

        await vm.LoadAsync();

        Assert.Equal(3, vm.Currencies.Count);
        Assert.Equal("USD", vm.FromCurrency?.Code);
        Assert.Equal("EUR", vm.ToCurrency?.Code);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task LoadAsync_WeekendRequested_SetsFoundDateHint()
    {
        var service = new FakeCbrService
        {
            Result = MakeResult(RequestedDate, ActualDate, Usd, Eur)
        };
        var (vm, _) = CreateVmWith(service);

        await vm.LoadAsync();

        Assert.Equal($"Курс найден на дату: {ActualDate:dd.MM.yyyy}", vm.FoundDateHint);
    }

    [Fact]
    public async Task LoadAsync_ExactDate_HintIsNull()
    {
        var service = new FakeCbrService
        {
            Result = MakeResult(RequestedDate, RequestedDate, Usd, Eur)
        };
        var (vm, _) = CreateVmWith(service);

        await vm.LoadAsync();

        Assert.Null(vm.FoundDateHint);
    }

    [Fact]
    public async Task LoadAsync_NullResult_SetsErrorText()
    {
        var service = new FakeCbrService { Result = null };
        var (vm, _) = CreateVmWith(service);

        await vm.LoadAsync();

        Assert.Equal($"Курсы на дату {RequestedDate:dd.MM.yyyy} и более ранние не найдены.", vm.ErrorText);
    }

    [Fact]
    public async Task LoadAsync_ServiceThrows_SetsErrorText()
    {
        var service = new FakeCbrService
        {
            ExceptionToThrow = new CbrServiceException("Сервер недоступен")
        };
        var (vm, _) = CreateVmWith(service);

        await vm.LoadAsync();

        Assert.Equal("Сервер недоступен", vm.ErrorText);
    }

    [Fact]
    public async Task LoadAsync_ClearsPreviousError()
    {
        var service = new FakeCbrService
        {
            ExceptionToThrow = new CbrServiceException("Ошибка")
        };
        var (vm, _) = CreateVmWith(service);

        await vm.LoadAsync();
        Assert.NotNull(vm.ErrorText);

        service.ExceptionToThrow = null;
        service.Result = MakeResult(RequestedDate, ActualDate, Usd, Eur);
        await vm.LoadAsync();

        Assert.Null(vm.ErrorText);
    }

    [Fact]
    public async Task LoadAsync_PreservesSelectionIfStillAvailable()
    {
        var service = new FakeCbrService
        {
            Result = MakeResult(RequestedDate, ActualDate, Usd, Eur, Jpy)
        };
        var (vm, _) = CreateVmWith(service);
        await vm.LoadAsync();

        vm.FromCurrency = Jpy;
        vm.ToCurrency = Usd;

        await vm.LoadAsync();

        Assert.Equal("JPY", vm.FromCurrency?.Code);
        Assert.Equal("USD", vm.ToCurrency?.Code);
    }

    [Fact]
    public async Task AmountFromText_Set_RecalculatesAmountToText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();

        vm.AmountFromText = "100";

        Assert.Equal(AmountParser.Format(ConversionCalculator.Convert(100m, Usd, Eur)), vm.AmountToText);
    }

    [Fact]
    public async Task AmountToText_Set_RecalculatesAmountFromText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();

        vm.AmountToText = "100";

        Assert.Equal(AmountParser.Format(ConversionCalculator.Convert(100m, Eur, Usd)), vm.AmountFromText);
    }

    [Fact]
    public async Task AmountFromText_Invalid_ClearsAmountToText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();
        vm.AmountFromText = "100";
        Assert.NotEmpty(vm.AmountToText);

        vm.AmountFromText = "abc";

        Assert.Equal(string.Empty, vm.AmountToText);
    }

    [Fact]
    public async Task AmountFromText_Empty_ClearsAmountToText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();
        vm.AmountFromText = "100";

        vm.AmountFromText = string.Empty;

        Assert.Equal(string.Empty, vm.AmountToText);
    }

    [Fact]
    public async Task FromCurrency_Changed_RecalculatesAmountToText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();
        vm.AmountFromText = "100";

        vm.FromCurrency = vm.Currencies.Single(c => c.Code == "JPY");

        Assert.Equal(AmountParser.Format(ConversionCalculator.Convert(100m, Jpy, Eur)), vm.AmountToText);
    }

    [Fact]
    public async Task ToCurrency_Changed_RecalculatesAmountToText()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();
        vm.AmountFromText = "100";

        vm.ToCurrency = vm.Currencies.Single(c => c.Code == "JPY");

        Assert.Equal(AmountParser.Format(ConversionCalculator.Convert(100m, Usd, Jpy)), vm.AmountToText);
    }

    [Fact]
    public async Task RateText_ReflectsSelectedCurrencies()
    {
        var (vm, _) = await LoadWithDefaultCurrencies();

        Assert.Equal($"1 USD = {ConversionCalculator.GetRate(Usd, Eur).ToString("0.####")} EUR", vm.RateText);
    }

    [Fact]
    public async Task SelectedDate_Changed_TriggersReload()
    {
        var (vm, service) = await LoadWithDefaultCurrencies();

        vm.SelectedDate = new DateTime(2026, 12, 21);

        await WaitUntil(() => service.CallCount == 2);
        Assert.Equal(new DateTime(2026, 12, 21), service.LastRequestedDate);
    }

    [Fact]
    public async Task LoadCommand_TriggersLoadAsync()
    {
        var (vm, service) = CreateVm();
        service.Result = MakeResult(RequestedDate, ActualDate, Usd, Eur);

        vm.LoadCommand.Execute(null);

        await WaitUntil(() => service.CallCount == 1);
    }

    private static async Task<(ConverterViewModel Vm, FakeCbrService Service)> LoadWithDefaultCurrencies()
    {
        var (vm, service) = CreateVm();
        service.Result = MakeResult(RequestedDate, ActualDate, Usd, Eur, Jpy);
        await vm.LoadAsync();
        return (vm, service);
    }

    private static (ConverterViewModel Vm, FakeCbrService Service) CreateVmWith(FakeCbrService service)
    {
        var vm = new ConverterViewModel(service, RequestedDate);
        return (vm, service);
    }
}
