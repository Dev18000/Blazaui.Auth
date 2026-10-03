using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Maui.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

namespace Blazaui.Auth.Maui
{
    public static class MauiProgram
    {
        // The Android emulator reaches the host machine via 10.0.2.2, not localhost.
        private static string ServerUrl =>
#if ANDROID
            "https://10.0.2.2:7058/";
#else
            "https://localhost:7058/";
#endif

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

            builder.Services.AddAuthorizationCore();
            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddSingleton<MauiAuthStateProvider>();
            builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<MauiAuthStateProvider>());

            builder.Services.AddTransient<JwtAuthHandler>();

            builder.Services.AddHttpClient("AuthClient", client => client.BaseAddress = new Uri(ServerUrl));
            builder.Services.AddHttpClient("ApiClient", client => client.BaseAddress = new Uri(ServerUrl))
                .AddHttpMessageHandler<JwtAuthHandler>();

            builder.Services.AddScoped<IAuthService, MauiAuthService>();

#if DEBUG
    		builder.Services.AddBlazorWebViewDeveloperTools();
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
