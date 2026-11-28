using System.Text;
using System.Threading.RateLimiting;
using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;
using Blazaui.Auth.Core.Models;
using Blazaui.Auth.Core.Options;
using Blazaui.Auth.Infrastructure.Data;
using Blazaui.Auth.Infrastructure.Services;
using Blazaui.Auth.Web.Server.Components;
using Blazaui.Auth.Web.Server.Options;
using Blazaui.Auth.Web.Server.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();

// Throttles brute-force and account-enumeration attempts against login/register — keyed
// per client IP so one abusive caller can't exhaust the budget for everyone else. Scoped to
// just those two actions via [EnableRateLimiting] on AuthController, not the whole
// controller: applying it to GET api/auth/me too used to mean a client's own routine "am I
// still logged in" polling could burn through the same budget and get a 429 back — which
// every client here treats as "not a real answer" and retries into looking logged out, a
// false sign-out rather than the brute-force protection this is actually for.
//
// Partitioned by RemoteIpAddress — behind a reverse proxy or NAT, every client shares that
// one address unless UseForwardedHeaders() is configured to recover the real client IP from
// X-Forwarded-For, which this template deliberately doesn't set up (trusting that header
// blindly is its own vulnerability — it has to be configured for the specific proxy in
// front of it, not assumed generically). Without it, everyone behind the same proxy shares
// one rate-limit budget.
builder.Services.AddOptions<AuthRateLimitOptions>()
    .Bind(builder.Configuration.GetSection(AuthRateLimitOptions.SectionName))
    .Validate(o => o.PermitLimit > 0, "RateLimiting:Auth:PermitLimit должен быть больше нуля.")
    .Validate(o => o.WindowSeconds > 0, "RateLimiting:Auth:WindowSeconds должен быть больше нуля.")
    .ValidateOnStart();
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = (context, _) =>
        new ValueTask(WriteApiStatusAsync(context.HttpContext.Response, StatusCodes.Status429TooManyRequests));

    options.AddPolicy("auth", context =>
    {
        var rateLimiting = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rateLimiting.PermitLimit,
                Window = TimeSpan.FromSeconds(rateLimiting.WindowSeconds),
                QueueLimit = 0
            });
    });
});

// The Wasm host (Blazaui.Auth.Wasm) runs on its own origin — browsers enforce CORS for any
// cross-origin fetch, cookie-carrying or not. AllowCredentials is needed because the Wasm
// client authenticates with the same Identity cookie as Web (see README, "Wasm-путь").
//
// Bound via IOptions + ValidateOnStart, not read eagerly into a local here: ValidateOnStart
// runs its check after the host is built, not while this script is still executing — a
// WebApplicationFactory-based test that overrides configuration via
// ConfigureAppConfiguration only folds that override into builder.Configuration by Build()
// time, so a plain "var x = builder.Configuration...throw" statement at this point in the
// script would run (and fail) against whatever was configured BEFORE the test's override,
// not after. The same reasoning applies to DatabaseOptions and JwtSettings below.
const string WasmClientCorsPolicy = "WasmClient";
builder.Services.AddOptions<WasmCorsOptions>()
    .Bind(builder.Configuration.GetSection(WasmCorsOptions.SectionName))
    .Validate(o => o.Origins.Length > 0, "Секция конфигурации Cors:Origins не найдена или пуста.")
    .ValidateOnStart();
builder.Services.AddCors();
// Configured against the already-bound IOptions<WasmCorsOptions> above instead of
// re-parsing the Cors:Origins section a second time here.
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
    .Configure<IOptions<WasmCorsOptions>>((corsOptions, wasmCorsOptions) =>
    {
        corsOptions.AddPolicy(WasmClientCorsPolicy, policy =>
            policy.WithOrigins(wasmCorsOptions.Value.Origins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials());
    });

builder.Services.AddOptions<DatabaseOptions>()
    .Bind(builder.Configuration.GetSection(DatabaseOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.DefaultConnection),
        "ConnectionStrings:DefaultConnection не задан. Для разработки: dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<строка подключения>\" --project Blazaui.Auth.Web.Server")
    .ValidateOnStart();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseSqlServer(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.DefaultConnection));

builder.Services.AddScoped<IDatabaseInitializer, MigratingDatabaseInitializer>();

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 6;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = false;
})
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<ApplicationClaimsPrincipalFactory>()
    // Localizes Identity's built-in error messages (e.g. "duplicate email") to Russian for end users.
    .AddErrorDescriber<RussianIdentityErrorDescriber>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";

    // The cookie scheme's default behavior is to redirect to LoginPath/AccessDeniedPath on a
    // 401/403 — fine for Blazor page navigation, but an API client (fetch/HttpClient) wants
    // a plain status code back, not a 302 to an HTML page it can't do anything with.
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
            return WriteApiStatusAsync(context.Response, StatusCodes.Status401Unauthorized);

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
            return WriteApiStatusAsync(context.Response, StatusCodes.Status403Forbidden);

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection(JwtSettings.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.SecretKey),
        "JwtSettings:SecretKey не задан. Для разработки: dotnet user-secrets set \"JwtSettings:SecretKey\" \"<значение>\" --project Blazaui.Auth.Web.Server")
    .Validate(o => Encoding.UTF8.GetByteCount(o.SecretKey) >= 32,
        "JwtSettings:SecretKey должен быть не короче 32 байт (256 бит) — HMACSHA256 требует ключ такой длины.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "JwtSettings:Issuer не задан.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "JwtSettings:Audience не задан.")
    .ValidateOnStart();

builder.Services.AddAuthentication()
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme)
    // GET api/auth/me is called both by Wasm (Identity cookie) and MAUI (JWT bearer) —
    // this forwards each request to whichever scheme actually applies to it, based on
    // whether it carries an Authorization header, instead of picking one scheme for both.
    .AddPolicyScheme("CookieOrBearer", "CookieOrBearer", options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            // Checking for the header's mere presence would also forward e.g. "Authorization:
            // Basic ..." to the JWT handler, which would then fail to parse it as a JWT —
            // the scheme (case-insensitively) is what actually says "this is a bearer token".
            var header = context.Request.Headers["Authorization"].ToString();
            return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? JwtBearerDefaults.AuthenticationScheme
                : IdentityConstants.ApplicationScheme;
        };
    });

// Bound to the live IOptions<JwtSettings> rather than a value captured once up front, same
// reasoning as DatabaseOptions/CorsOptions above — and it's the only place
// TokenValidationParameters gets built, so signing (JwtTokenService, via the same
// IOptions<JwtSettings>) and validation can no longer drift apart under test.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtSettings>>((options, jwtSettings) =>
    {
        var settings = jwtSettings.Value;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SecretKey))
        };
    });

builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, WebAuthService>();

builder.Services.AddControllers();

// Normalizes [ApiController]'s automatic 400 on invalid DataAnnotations (e.g. a malformed
// email) to the same ErrorResponse shape every other auth error uses — the default
// ValidationProblemDetails body has "errors" as an object keyed by field name, not the flat
// string array every client's error parser expects.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState.Values
            .SelectMany(v => v.Errors)
            .Select(e => e.ErrorMessage)
            .Where(m => !string.IsNullOrEmpty(m))
            .ToArray();
        return new BadRequestObjectResult(new ErrorResponse(errors));
    };
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// /api never has an HTML page worth re-rendering — excluding it here means every handler
// that writes a plain 401/403/429 to an API caller just does that, with no need to also
// out-maneuver this middleware (which otherwise steps in for any error status with nothing
// written yet and re-executes the request against /not-found, using its original HTTP
// method — for a POST, that used to trip Blazor's own antiforgery check on that render).
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api"), branch =>
    branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
app.UseHttpsRedirection();

app.UseCors(WasmClientCorsPolicy);

app.UseRateLimiter();

app.UseAuthentication();

// CSRF guard for every state-changing /api call, authenticated or not: a cross-site <form>
// can't set a custom header, so requiring one blocks forged submissions to anonymous
// endpoints too (login/register), not just to already-authenticated ones. Bearer clients
// (MAUI) are not naturally exempt here — they now send this header from every HttpClient
// explicitly (see MauiProgram.cs) instead of relying on the presence of an Authorization
// header, which said nothing about whether the caller is this app's own client code versus
// a request an attacker tricked a bearer-holding caller into making.
app.Use(async (context, next) =>
{
    var request = context.Request;
    var isStateChanging = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
        || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);

    if (request.Path.StartsWithSegments("/api")
        && isStateChanging
        && !request.Headers.ContainsKey("X-Requested-With"))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("Missing X-Requested-With header.");
        return;
    }

    await next();
});

app.UseAuthorization();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapControllers();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(Blazaui.Auth.UI.Pages.AuthPage).Assembly);

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().Initialize(db);
}

app.Run();

// A non-empty body (even just "{}") marks the response as "already handled" for any
// middleware downstream that only steps in when nothing has been written yet.
static Task WriteApiStatusAsync(HttpResponse response, int statusCode)
{
    response.StatusCode = statusCode;
    response.ContentType = "application/json";
    return response.WriteAsync("{}");
}
