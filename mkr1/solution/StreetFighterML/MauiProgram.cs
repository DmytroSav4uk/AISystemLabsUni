using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Http;
using StreetFighterML.Components.Services;
#if WINDOWS
using StreetFighterML.Platforms.Windows;
#endif
namespace StreetFighterML
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                });

            builder.Services.AddMauiBlazorWebView();

            // Core app services
            builder.Services.AddSingleton<ExcelDataLoaderService>();
            builder.Services.AddSingleton<MatchmakingService>();
            builder.Services.AddSingleton<ClubMatchmakingService>();
            builder.Services.AddSingleton<CharacterGuideService>();
            builder.Services.AddSingleton<IWindowService, WindowService>();

#if WINDOWS
            builder.Services.AddSingleton<IScreenCapture, WindowsScreenCapture>();
#else
            builder.Services.AddSingleton<IScreenCapture, UnsupportedScreenCapture>();
#endif

            builder.Services.AddSingleton<VersusDetector>();
            builder.Services.AddSingleton<VersusWatcher>();

            builder.Services.AddSingleton<VersusDetector>();
            builder.Services.AddSingleton<VersusWatcher>();


            // HTTP Client & AI Coach Service configuration
            builder.Services.AddHttpClient<OllamaService>(client =>
            {
                client.BaseAddress = new Uri("http://localhost:11434/");
            });

          


#if DEBUG
            builder.Services.AddBlazorWebViewDeveloperTools();
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}