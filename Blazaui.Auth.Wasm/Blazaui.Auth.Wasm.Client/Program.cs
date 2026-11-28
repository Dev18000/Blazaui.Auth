using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Wasm.Client.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// Must match Blazaui.Auth.Web.Server's launchSettings.json (https profile).
const string ServerUrl = "https://localhost:7058/";

builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton<WasmAuthStateProvider>();
builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<WasmAuthStateProvider>());

builder.Services.AddTransient<CookieCredentialsHandler>();
builder.Services.AddTransient<ApiCookieCredentialsHandler>();

// Both clients need credentials:include — "AuthClient" to receive the Set-Cookie from
// login/register, "ApiClient" to send it back on every subsequent call (api/auth/me,
// logout, and whatever protected endpoints this app grows later). Only ApiClient also
// reacts to a 401 as "session expired" — see ApiCookieCredentialsHandler.
builder.Services.AddHttpClient("AuthClient", client => client.BaseAddress = new Uri(ServerUrl))
    .AddHttpMessageHandler<CookieCredentialsHandler>();
builder.Services.AddHttpClient("ApiClient", client => client.BaseAddress = new Uri(ServerUrl))
    .AddHttpMessageHandler<ApiCookieCredentialsHandler>();

builder.Services.AddScoped<IAuthService, WasmAuthService>();

await builder.Build().RunAsync();
