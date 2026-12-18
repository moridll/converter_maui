using CurrencyConverter.Core.Services;
using CurrencyConverter.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace CurrencyConverter.Core
{
    public static class MauiProgram
    {
        /// <summary>Адрес собственного web-сервера (прокси-кеш cbr-xml-daily.ru).</summary>
        public const string ServerBaseUrl = "http://localhost:5210";

        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            builder.Services.AddSingleton<ICbrService>(_ => new CbrApiService(new HttpClient(
                new SocketsHttpHandler { UseProxy = false }) // локальный сервер: системный прокси не используем
            {
                BaseAddress = new Uri(ServerBaseUrl),
                Timeout = TimeSpan.FromSeconds(30)
            }));
            builder.Services.AddSingleton<ConverterViewModel>();

#if DEBUG
     		builder.Logging.AddDebug();
#endif

            var app = builder.Build();
            App.MauiServices = app.Services;
            return app;
        }
    }
}
