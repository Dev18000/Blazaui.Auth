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

            // The server now requires X-Requested-With on every state-changing /api call,
            // including anonymous login/register — a cross-site form can't set a custom
            // header, so this is the CSRF guard for an ambient-credential client. A bearer
            // token (added below for ApiClient) isn't ambient, but sending the header from
            // both clients keeps the requirement uniform for every /api caller.
            builder.Services.AddHttpClient("AuthClient", client =>
            {
                client.BaseAddress = new Uri(ServerUrl);
                client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
            });
            builder.Services.AddHttpClient("ApiClient", client =>
            {
                client.BaseAddress = new Uri(ServerUrl);
                client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
            })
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
