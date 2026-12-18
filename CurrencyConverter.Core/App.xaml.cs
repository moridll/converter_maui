namespace CurrencyConverter.Core
{
    public partial class App : Application
    {
        /// <summary>Доступ к DI-контейнеру из страниц (заполняется в MauiProgram).</summary>
        public static IServiceProvider MauiServices { get; set; } = null!;

        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell());
        }
    }
}
