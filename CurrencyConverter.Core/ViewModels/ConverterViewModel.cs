using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;

namespace CurrencyConverter.Core.ViewModels;

/// <summary>
/// ViewModel конвертера валют (MVVM, ручной INotifyPropertyChanged).
/// Пересчёт происходит при изменении валюты и при вводе значения в любое из двух полей.
/// </summary>
public sealed class ConverterViewModel : INotifyPropertyChanged
{
    private readonly ICbrService _service;

    private List<CurrencyInfo> _currencies = [];
    private CurrencyInfo? _fromCurrency;
    private CurrencyInfo? _toCurrency;
    private string _amountFromText = string.Empty;
    private string _amountToText = string.Empty;
    private DateTime _selectedDate;
    private bool _isLoading;
    private bool _isRefreshing;
    private string? _errorText;
    private string? _foundDateHint;
    private string _rateText = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ConverterViewModel(ICbrService service, DateTime? today = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _selectedDate = (today ?? DateTime.Today).Date;
        LoadCommand = new RelayCommand(_ => _ = LoadAsync());
        SwapCommand = new RelayCommand(_ => SwapCurrencies());
    }

    public ICommand LoadCommand { get; }

    public ICommand SwapCommand { get; }

    public IReadOnlyList<CurrencyInfo> Currencies => _currencies;

    public CurrencyInfo? FromCurrency
    {
        get => _fromCurrency;
        set
        {
            if (ReferenceEquals(_fromCurrency, value) || (_fromCurrency?.Code == value?.Code && value is not null))
                return;

            _fromCurrency = value;
            OnPropertyChanged();
            RecalculateAfterCurrencyChange();
        }
    }

    public CurrencyInfo? ToCurrency
    {
        get => _toCurrency;
        set
        {
            if (ReferenceEquals(_toCurrency, value) || (_toCurrency?.Code == value?.Code && value is not null))
                return;

            _toCurrency = value;
            OnPropertyChanged();
            RecalculateAfterCurrencyChange();
        }
    }

    /// <summary>Сумма в исходной валюте (текст поля ввода).</summary>
    public string AmountFromText
    {
        get => _amountFromText;
        set
        {
            value ??= string.Empty;
            if (_amountFromText == value)
                return;

            _amountFromText = value;
            OnPropertyChanged();
            RecalculateFromSide();
        }
    }

    /// <summary>Сумма в целевой валюте (текст поля ввода).</summary>
    public string AmountToText
    {
        get => _amountToText;
        set
        {
            value ??= string.Empty;
            if (_amountToText == value)
                return;

            _amountToText = value;
            OnPropertyChanged();
            RecalculateToSide();
        }
    }

    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            var newDate = value.Date;
            if (_selectedDate == newDate)
                return;

            _selectedDate = newDate;
            OnPropertyChanged();
            _ = LoadAsync();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            _isLoading = value;
            OnPropertyChanged();
        }
    }

    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            _errorText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>Подсказка «Курс найден на дату: …», если курсов на выбранную дату не было.</summary>
    public string? FoundDateHint
    {
        get => _foundDateHint;
        private set
        {
            _foundDateHint = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFoundDateHint));
        }
    }

    public bool HasFoundDateHint => !string.IsNullOrEmpty(_foundDateHint);

    /// <summary>Курс между выбранными валютами: «1 USD = 83.29 RUB».</summary>
    public string RateText
    {
        get => _rateText;
        private set
        {
            _rateText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Загружает курсы на SelectedDate (или ближайшую более раннюю дату).</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        IsLoading = true;
        ErrorText = null;

        try
        {
            var result = await _service.GetRatesForDateAsync(_selectedDate, cancellationToken).ConfigureAwait(false);

            if (result is null)
            {
                ErrorText = $"Курсы на дату {_selectedDate:dd.MM.yyyy} и более ранние не найдены.";
                return;
            }

            _currencies = result.Currencies.ToList();
            OnPropertyChanged(nameof(Currencies));

            SelectCurrenciesPreservingChoice(_currencies);

            FoundDateHint = result.IsExact
                ? null
                : $"Курс найден на дату: {result.ActualDate:dd.MM.yyyy}";

            RecalculateAfterCurrencyChange();
        }
        catch (OperationCanceledException)
        {
            // отмена — молча
        }
        catch (CbrServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            _isRefreshing = false;
            IsLoading = false;
        }
    }

    /// <summary>Меняет местами исходную и целевую валюты.</summary>
    public void SwapCurrencies()
    {
        var from = _fromCurrency;
        var to = _toCurrency;

        FromCurrency = to;
        ToCurrency = from;
    }

    private void SelectCurrenciesPreservingChoice(IReadOnlyList<CurrencyInfo> currencies)
    {
        var from = currencies.FirstOrDefault(c => c.Code == _fromCurrency?.Code);
        var to = currencies.FirstOrDefault(c => c.Code == _toCurrency?.Code && c.Code != from?.Code);

        if (from is null)
            from = PickDefault(currencies, "USD", exclude: to);

        if (to is null)
            to = PickDefault(currencies, "EUR", exclude: from);

        _fromCurrency = from;
        OnPropertyChanged(nameof(FromCurrency));

        _toCurrency = to;
        OnPropertyChanged(nameof(ToCurrency));
    }

    private static CurrencyInfo? PickDefault(IReadOnlyList<CurrencyInfo> currencies, string preferredCode, CurrencyInfo? exclude)
    {
        var preferred = currencies.FirstOrDefault(c => c.Code == preferredCode && c.Code != exclude?.Code);
        if (preferred is not null)
            return preferred;

        return currencies.FirstOrDefault(c => c.Code != exclude?.Code) ?? currencies.FirstOrDefault();
    }

    private void RecalculateFromSide()
    {
        if (_fromCurrency is null || _toCurrency is null)
            return;

        var amount = AmountParser.Parse(_amountFromText);
        _amountToText = amount is null
            ? string.Empty
            : AmountParser.Format(ConversionCalculator.Convert(amount.Value, _fromCurrency, _toCurrency));
        OnPropertyChanged(nameof(AmountToText));
    }

    private void RecalculateToSide()
    {
        if (_fromCurrency is null || _toCurrency is null)
            return;

        var amount = AmountParser.Parse(_amountToText);
        _amountFromText = amount is null
            ? string.Empty
            : AmountParser.Format(ConversionCalculator.Convert(amount.Value, _toCurrency, _fromCurrency));
        OnPropertyChanged(nameof(AmountFromText));
    }

    private void RecalculateAfterCurrencyChange()
    {
        if (_fromCurrency is null || _toCurrency is null)
        {
            RateText = string.Empty;
            return;
        }

        RateText = $"1 {_fromCurrency.Code} = {ConversionCalculator.GetRate(_fromCurrency, _toCurrency).ToString("0.####", CultureInfo.InvariantCulture)} {_toCurrency.Code}";

        var fromAmount = AmountParser.Parse(_amountFromText);
        var toAmount = AmountParser.Parse(_amountToText);

        if (fromAmount is not null)
        {
            _amountToText = AmountParser.Format(ConversionCalculator.Convert(fromAmount.Value, _fromCurrency, _toCurrency));
            OnPropertyChanged(nameof(AmountToText));
        }
        else if (toAmount is not null)
        {
            _amountFromText = AmountParser.Format(ConversionCalculator.Convert(toAmount.Value, _toCurrency, _fromCurrency));
            OnPropertyChanged(nameof(AmountFromText));
        }
        else
        {
            _amountFromText = string.Empty;
            _amountToText = string.Empty;
            OnPropertyChanged(nameof(AmountFromText));
            OnPropertyChanged(nameof(AmountToText));
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
