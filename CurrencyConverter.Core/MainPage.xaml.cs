using CurrencyConverter.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CurrencyConverter.Core
{
    public partial class MainPage : ContentPage
    {
        private readonly ConverterViewModel _viewModel;

        public MainPage()
        {
            InitializeComponent();
            _viewModel = App.MauiServices.GetRequiredService<ConverterViewModel>();
            BindingContext = _viewModel;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _ = _viewModel.LoadAsync();
        }
    }
}
