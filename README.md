# Blazaui.Auth

Готовый пример аутентификации для связки **Blazor Web App (Server)** + **.NET MAUI Blazor Hybrid** +
**Blazor WebAssembly** с общей кодовой базой: один сервер, одна база (ASP.NET Core Identity), одна учётная
запись на всех платформах. Web и Wasm получают HttpOnly-cookie, MAUI — JWT. Какой механизм получит клиент,
решает query-параметр `useCookies` на `login`/`register` — оба выдаются одним и тем же контроллером.

Проект — референс/шаблон: если нужна такая связка (общий Razor UI + сервер на cookie + мобильный/десктопный
клиент на JWT, с опциональным браузерным клиентом тоже на cookie), можно смотреть сюда как на рабочий пример
и переносить подход к себе.

## Структура решения

```
Blazaui.Auth
├── Blazaui.Auth.Core            модели, DTO, интерфейсы — не знает про платформу
├── Blazaui.Auth.Infrastructure  EF Core (Identity), генерация JWT
│      └── → Core
├── Blazaui.Auth.UI              общие Razor-компоненты (логин, редирект, демо-страница Home)
│      └── → Core
├── Blazaui.Auth.Web.Server      Blazor Web App (Server) + REST API для аутентификации
│      └── → Core + Infrastructure + UI
├── Blazaui.Auth.Maui            .NET MAUI Blazor Hybrid
│      └── → Core + UI
└── Blazaui.Auth.Wasm            Blazor WebAssembly (hosted) — cookie-клиент к Web.Server
       ├── Blazaui.Auth.Wasm              тонкий ASP.NET Core host, отдаёт только статику/WASM-рантайм
       └── Blazaui.Auth.Wasm.Client       реально исполняется в браузере
              └── → Core + UI
```

## Как это работает

```
Blazaui.Auth.UI (AuthPage.razor)         ← общий компонент логина/регистрации, рендерится на Web, в MAUI и в Wasm
        │  зависит от контракта
        ▼
IAuthService (Blazaui.Auth.Core)         ← LoginAsync / RegisterAsync / LogoutAsync
        │  у каждой платформы своя реализация
        ├─ Web:  WebAuthService  → JS-интероп → fetch(credentials:'include', ?useCookies=true)
        ├─ MAUI: MauiAuthService → HttpClient → SecureStorage (JWT)
        └─ Wasm: WasmAuthService → HttpClient (CORS+credentials, ?useCookies=true) → Identity-cookie браузера
        │  все бьют в один и тот же API
        ▼
AuthController (Blazaui.Auth.Web.Server) ← UserManager + SignInManager + JwtTokenService
        ▼
ASP.NET Core Identity → AppDbContext : IdentityDbContext<ApplicationUser> → SQL Server
```

Ключевая деталь: **один и тот же эндпоинт выдаёт любой из двух механизмов**, в зависимости от query-параметра
`useCookies` — не оба сразу. `useCookies=true` (Web, Wasm) ставит HttpOnly-cookie через `SignInManager`, а
`AuthResponse.Token` в ответе будет `null`; без параметра (MAUI) — наоборот: `CheckPasswordSignInAsync`
проверяет пароль и блокировку, но cookie не ставит, а `Token` в ответе содержит JWT.

### Модель пользователя

```csharp
public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
}
```

Всё остальное (Id, Email, PasswordHash, SecurityStamp...) — стандартный `IdentityUser`. При регистрации
`UserName = Email`. Таблицы `AspNetUsers`, `AspNetRoles` и т.д. создаются миграциями EF Core автоматически.

### Backend — `AuthController`

Единая точка входа для всех платформ: `api/auth/{register|login|logout}` + защищённый `GET api/auth/me`.

```csharp
var user = await _userManager.FindByEmailAsync(req.Email);
if (user is null) return Unauthorized(new { error = "Неверный email или пароль." });

// useCookies=true (Web, Wasm): PasswordSignInAsync заодно ставит Identity-cookie.
// Без параметра (MAUI): CheckPasswordSignInAsync только проверяет пароль/блокировку,
// cookie не ставит — незачем выдавать credential, которым клиент не воспользуется.
var result = useCookies
    ? await _signInManager.PasswordSignInAsync(user, req.Password, isPersistent: false, lockoutOnFailure: true)
    : await _signInManager.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);

if (result.IsLockedOut)
    return Unauthorized(new { error = "Аккаунт временно заблокирован из-за слишком большого числа неудачных попыток входа." });
if (!result.Succeeded)
    return Unauthorized(new { error = "Неверный email или пароль." });

var token = useCookies ? null : _jwt.GenerateToken(user);
return Ok(new AuthResponse(user.Id, user.Email!, user.DisplayName, token));
```

Claim `displayName` в cookie-принципал добавляет не контроллер, а `ApplicationClaimsPrincipalFactory`
(`Infrastructure/Services/ApplicationClaimsPrincipalFactory.cs`) — она переопределяет `CreateAsync` у
`UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>` и подключена через
`.AddClaimsPrincipalFactory<ApplicationClaimsPrincipalFactory>()`, так что claim переживает периодическую
ревалидацию cookie. В JWT тот же claim кладёт `JwtTokenService.GenerateToken` отдельно (см. ниже) — это два
независимых места, не одна точка, просто совпадающее по смыслу значение.

`lockoutOnFailure: true` — после `MaxFailedAccessAttempts` (по умолчанию 5) подряд неверных попыток Identity
сам блокирует аккаунт на `DefaultLockoutTimeSpan` (по умолчанию 5 минут); `result.IsLockedOut` в этом случае
true даже если ПОСЛЕДНИЙ присланный пароль на самом деле верный.

`GET api/auth/me` — первый реально защищённый эндпоинт поверх `AuthController`, принимает и cookie (Wasm), и
Bearer (MAUI) через policy-схему `"CookieOrBearer"` (см. ниже «Wasm-путь»):

```csharp
[HttpGet("me")]
[Authorize(AuthenticationSchemes = "CookieOrBearer")]
public IActionResult Me()
{
    var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
    var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue(JwtRegisteredClaimNames.Email);
    var displayName = User.FindFirstValue("displayName");

    if (id is null || email is null)
        return Unauthorized();

    return Ok(new MeResponse(id, email, displayName));
}
```

Оба варианта claim-имён (`ClaimTypes.NameIdentifier`/`JwtRegisteredClaimNames.Sub` и т.д.) проверяются, потому
что это ОДИН эндпоинт для двух разных источников принципала (cookie и JWT bearer), а то, ремаппятся ли имена
JWT-claim'ов в `ClaimTypes.*` при валидации, зависит от версии токен-хендлера — проще поддержать оба написания,
чем полагаться на конкретное поведение.

### Клиентская сторона `api/auth/me` — один компонент на все три хоста

`IAuthService` расширен методом `Task<MeResponse?> GetMeAsync()`; каждая платформа реализует его через свой
же транспорт — `WebAuthService` дёргает `blazauiAuth.getJson` (JS fetch, cookie того же origin),
`MauiAuthService`/`WasmAuthService` — через `ApiClient` (Bearer/cookie соответственно, уже настроенный под
логин). Поверх этого контракта в `Blazaui.Auth.UI/Pages/HomeContent.razor` лежит **один** презентационный
компонент — вызывает `GetMeAsync()` и показывает `Id`/`Email`/`DisplayName`:

```csharp
protected override async Task OnAfterRenderAsync(bool firstRender)
{
    // Blazor Server пререндерит эту страницу до того, как цепочка SignalR (и JS-интероп)
    // поднимется — ждём firstRender, иначе WebAuthService.GetMeAsync() упадёт на пререндере.
    if (!firstRender) return;

    _me = await AuthService.GetMeAsync();
    StateHasChanged();
}
```

`Home.razor` в каждом хосте — тонкая обёртка из двух строк: `@page "/"` + **свой** механизм защиты
(`[Authorize]` на Web/MAUI, `<AuthorizeView>` на Wasm — см. ниже, почему это нельзя унифицировать) и
`<Blazaui.Auth.UI.Pages.HomeContent />` внутри. Общий компонент не дублируется — дублируется только
неизбежный минимум (способ защиты маршрута отличается платформенно), а не бизнес-логика вызова API.

### Web-путь (cookie)

`WebAuthService` не знает про Identity — дёргает JS-функцию:

```csharp
public Task<string?> LoginAsync(string email, string password) =>
    _js.InvokeAsync<string?>("blazauiAuth.auth", "/api/auth/login?useCookies=true", new { email, password }).AsTask();
```

```js
// wwwroot/js/auth.js
window.blazauiAuth.auth = async function (url, data) {
    const response = await fetch(url, {
        method: 'POST', credentials: 'include', // ← ключевая строка: браузер сам
        headers: {                              //   принимает и хранит Set-Cookie
            'Content-Type': 'application/json',
            'X-Requested-With': 'XMLHttpRequest' // нужен для CSRF-проверки на logout, см. ниже
        },
        body: JSON.stringify(data)
    });
    if (response.ok) return null;
    // иначе парсим { error } / { errors: [...] } и возвращаем текст в Blazor
};
```

После этого вся навигация по Web-приложению защищена cookie, а не JWT — `AuthorizeRouteView` в
`Routes.razor` берёт `ClaimsPrincipal` прямо из `HttpContext`, без единого HTTP-запроса.

**CSRF.** Любой POST/PUT/PATCH/DELETE на `/api/*` без заголовка `X-Requested-With` отклоняется с `400` —
безусловно, включая анонимные `login`/`register`, а не только уже аутентифицированные вызовы. Межсайтовая
`<form>` не может проставить произвольный заголовок — а выставить его может не только страница с того же
origin, что и API, но и страница с origin из `Cors:Origins` (т.е. Wasm-хост): её кросс-origin запрос с
кастомным заголовком проходит CORS-preflight, который явно разрешает именно этот заголовок
(`AllowAnyHeader()`). Так что барьер держится не на «один и тот же origin», а на «origin, который сервер
сам явно пустил через CORS» — для масштаба этого примера простого заголовка достаточно (без полноценных
anti-CSRF токенов). MAUI (бearer) не освобождён от этой проверки — его `HttpClient`'ы просто тоже шлют
`X-Requested-With` на каждый запрос (см. `MauiProgram.cs`), чтобы требование было единым для всех клиентов,
а не завязанным на то, нёс ли запрос заголовок `Authorization` (сам факт его наличия ничего не говорит о
том, что запрос действительно инициировал код этого приложения, а не что-то, что обманом заставило
bearer-держащего клиента его отправить).

Классический **login CSRF** (чужая страница форсирует `POST /api/auth/login?useCookies=true` своими же
учётными данными, залогинив жертву в чужой аккаунт) был заблокирован ещё до этой проверки — сразу двумя
механизмами, независимо друг от друга: `LoginRequest req` ждёт тело в JSON, а обычная межсайтовая `<form>`
физически не может отправить `Content-Type: application/json` без preflight (браузер ограничивает
«простые», не требующие preflight, запросы форматами `application/x-www-form-urlencoded`,
`multipart/form-data` и `text/plain`); а `fetch`/`XHR` с чужого, не внесённого в `Cors:Origins` origin на
JSON-теле этот preflight как раз и запускает — и получает отказ от CORS раньше, чем запрос вообще уйдёт на
сервер. `X-Requested-With` — не единственная защита от login CSRF, а дополнительный рубеж поверх уже
имевшегося: страхует на случай, если формат тела или список разрешённых origin когда-нибудь изменится.

### Формат ошибок — один на все три клиента

`register`/`login` при неудаче возвращают один и тот же JSON-формат — `ErrorResponse { Errors: string[] }`
(`Blazaui.Auth.Core/Dtos/ErrorResponse.cs`), независимо от причины: и список ошибок `Identity`
(`register` с несколькими нарушениями пароля сразу), и единственное сообщение (`login` — неверный
пароль/блокировка), и автоматический `400` от `[ApiController]` на невалидную `DataAnnotations`-модель
(например, некорректный email) — последнее отдельно настроено через `ApiBehaviorOptions.
InvalidModelStateResponseFactory` в `Program.cs`, потому что стандартный `ValidationProblemDetails` отдаёt
`errors` как объект по именам полей, а не плоский массив строк:

```json
{ "errors": ["Неверный email или пароль."] }
```

```json
{ "errors": ["Пароли должны содержать как минимум одну цифру.", "Email уже занят."] }
```

Каждый клиент (`blazauiAuth.auth` в JS, `MauiAuthService.ExtractErrorAsync`,
`WasmAuthService.ExtractErrorAsync`) читает ровно это поле и склеивает строки в одно сообщение для UI — им
больше не нужно по-разному парсить `{ error: "..." }` и `{ errors: [...] }`.

`GET api/auth/me` при успехе возвращает `MeResponse`:

```json
{ "id": "3f1b...", "email": "user@example.com", "displayName": "Имя Фамилия" }
```

### MAUI-путь (JWT) — где физически лежит токен

| Что | Где |
|---|---|
| Сам JWT после логина | `SecureStorage` (MAUI), ключ `jwt_token` — зашифрованное хранилище ОС (Keystore на Android, Keychain на iOS/macOS, DPAPI на Windows) |
| Подстановка в запросы | `JwtAuthHandler : DelegatingHandler` — на каждый исходящий запрос читает токен из `SecureStorage` и добавляет `Authorization: Bearer <token>` |
| UI-состояние (авторизован/нет) | `MauiAuthStateProvider` — **вручную** декодирует payload токена (base64url → claims), без стороннего JWT-пакета на клиенте |

```csharp
// MauiAuthService — после успешного логина
await SecureStorage.Default.SetAsync("jwt_token", auth.Token);
_authProvider.NotifyTokenChanged(auth.Token);
```

```csharp
// JwtAuthHandler — на каждый запрос через "ApiClient"
var token = await SecureStorage.Default.GetAsync("jwt_token");
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
```

В `MauiProgram.cs` регистрируются **два отдельных** `HttpClient`: `"AuthClient"` — голый, для
login/register (токена ещё нет), и `"ApiClient"` — обёрнутый в `JwtAuthHandler`, для всех остальных
защищённых вызовов.

> **Подпись токена на клиенте не проверяется** — и не должна: `MauiAuthStateProvider` нужен только чтобы
> `AuthorizeRouteView` понимал, показывать логин или контент. Настоящая проверка подписи и срока действия
> происходит на сервере, в `AddJwtBearer(...)`, при каждом запросе к защищённому API.

### Wasm-путь (cookie) — отдельный хост, отдельный origin

`Blazaui.Auth.Wasm` — это **два** проекта: `Blazaui.Auth.Wasm` (тонкий ASP.NET Core host, отдаёт только
статику и WASM-рантайм, без единой строчки про Identity) и `Blazaui.Auth.Wasm.Client` — то, что реально
грузится и исполняется в браузере, и именно он ссылается на `Core` + `UI`. В отличие от MAUI, Wasm-клиент
аутентифицируется **той же cookie, что и Web** (`useCookies=true`), а не JWT — никакого токена на клиенте
нет вообще, ни в `localStorage`, ни где-либо ещё:

| Что | Где |
|---|---|
| Сама cookie после логина | устанавливается браузером автоматически по `Set-Cookie` от `Web.Server` — клиентский код её не видит и не трогает |
| Подстановка в запросы | `CookieCredentialsHandler : DelegatingHandler` — C#-аналог `fetch(credentials:'include')`: вызывает `request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include)`, добавляет `X-Requested-With` (нужен для CSRF-проверки, см. выше) и по `401` в ответе зовёт `WasmAuthStateProvider.NotifyLoggedOut()` |
| UI-состояние (авторизован/нет) | `WasmAuthStateProvider` — **не декодирует** ничего локально (cookie непрозрачна для JS), а спрашивает сервер: `GET api/auth/me` → `200` с данными пользователя или `401` → anonymous, с кэшем результата до следующего login/logout **или до первого `401`** |

```csharp
// Program.cs клиента — оба HttpClient получают CookieCredentialsHandler: "AuthClient" —
// чтобы login/register приняли Set-Cookie, "ApiClient" — чтобы api/auth/me и logout её отправляли
builder.Services.AddHttpClient("AuthClient", client => client.BaseAddress = new Uri(ServerUrl))
    .AddHttpMessageHandler<CookieCredentialsHandler>();
builder.Services.AddHttpClient("ApiClient", client => client.BaseAddress = new Uri(ServerUrl))
    .AddHttpMessageHandler<CookieCredentialsHandler>();
```

Несколько моментов, которых нет у MAUI, потому что там нет ни браузера, ни ASP.NET Core pipeline:

- **CORS с `AllowCredentials()`.** Wasm-хост живёт на `https://localhost:7157`, а API — на
  `https://localhost:7058`: разные origin, значит браузер применяет CORS к каждому запросу — в том числе и
  к тем, что несут cookie. Список разрешённых origin'ов читается из конфигурации (`Cors:Origins` в
  `appsettings.json`), и, в отличие от первоначального JWT-варианта, теперь нужен `AllowCredentials()` —
  без него браузер просто не станет ни отправлять cookie на кросс-origin запрос, ни принимать `Set-Cookie`
  из ответа.
- **Почему cookie вообще доезжает до другого порта.** `localhost:7157` и `localhost:7058` — разные origin
  (CORS и Same-Origin Policy учитывают порт), но один **site** (порт на вычисление site не влияет) — поэтому
  браузер спокойно шлёт Identity-cookie с дефолтным `SameSite=Lax` между ними, как same-site запрос. В
  продакшене это условие держится, если клиент и API — поддомены одного домена (`app.example.com` /
  `api.example.com`, тоже один site). Если они окажутся на по-настоящему разных сайтах — потребуется
  `SameSite=None` (+`Secure`), а современные браузеры всё активнее режут такие cookie как сторонние; в этом
  случае схема перестаёт быть простым решением, и выбор — между BFF и токеном в памяти (см. «Возможные
  улучшения» ниже).
- **Policy-схема `"CookieOrBearer"`.** `GET api/auth/me` должен приниматься и от Wasm (cookie), и от MAUI
  (Bearer) — одним и тем же эндпоинтом. Вместо того чтобы выбирать одну схему, регистрируется схема-роутер:
  ```csharp
  .AddPolicyScheme("CookieOrBearer", "CookieOrBearer", options =>
  {
      options.ForwardDefaultSelector = context =>
      {
          // Проверка на голое наличие заголовка пересылала бы в JWT-обработчик и
          // "Authorization: Basic ...", и он бы просто не распарсил это как JWT.
          var header = context.Request.Headers["Authorization"].ToString();
          return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
              ? JwtBearerDefaults.AuthenticationScheme
              : IdentityConstants.ApplicationScheme;
      };
  });
  ```
  — именно значение заголовка (`Bearer <token>`, без учёта регистра), а не сам факт его наличия, решает,
  какой реальной схеме перенаправить аутентификацию этого конкретного запроса.
- **Никакого `[Authorize]` на страницах хоста.** `@attribute [Authorize]` на `@page`-компоненте — это не только
  клиентская проверка: ASP.NET Core на сервере тоже сканирует её и требует полноценный `AddAuthentication()` +
  `UseAuthorization()` pipeline на эндпоинте, то есть фактически вторую, независимую систему аутентификации
  прямо в «немом» host-проекте — а её там нет и не должно быть (identity как был, так и остался только на
  `Web.Server`). Поэтому защита в `Home.razor` сделана через обычный `<AuthorizeView>` внутри страницы, а не
  через `AuthorizeRouteView` + `[Authorize]`: сервер в этом случае вообще не видит auth-метаданных и не
  требует серверного auth pipeline.

```razor
@* Blazaui.Auth.Wasm.Client/Components/Pages/Home.razor *@
<AuthorizeView>
    <Authorized><Blazaui.Auth.UI.Pages.HomeContent /></Authorized>
    <NotAuthorized Context="authContext">
        @if (authContext.User.Identity?.IsAuthenticated == true)
        {
            <Blazaui.Auth.UI.Pages.AccessDenied />
        }
        else
        {
            <Blazaui.Auth.UI.Pages.RedirectToLogin />
        }
    </NotAuthorized>
</AuthorizeView>
```

`NotAuthorized` различает два разных случая, которые Blazor сам не разводит: анонимного пользователя (нет
принципала вообще — ведёт на `/login`) и залогиненного, которому просто не хватает прав, например будущей
роли (принципал есть, но не прошёл `[Authorize]` — ведёт на `/access-denied`, а не обратно на логин, в
который он и так уже вошёл). То же самое — в `AuthorizeRouteView` у Web и MAUI (`Routes.razor`).

**Prerendering выключен** (`<Routes @rendermode="new InteractiveWebAssemblyRenderMode(prerender: false)" />`
в `App.razor` хоста). Причина тоньше, чем «сервер не видит чужую cookie»: cookie привязана к хосту, а не к
порту (см. same-site выше), так что браузер при обращении к Wasm-хосту физически пришлёт ту же cookie и
туда. Но это ничего не даёт — у Wasm-хоста нет ни Identity, ни ключей Data Protection, которыми эта cookie
зашифрована, так что прочитать/провалидировать её там всё равно нечем. А главное: `WasmAuthStateProvider`
при пререндере выполнялся бы **на сервере** Wasm-хоста, и его `HttpClient`-запрос к `api/auth/me` ушёл бы на
`Web.Server` без браузерной cookie вообще (серверный `HttpClient` не пересылает автоматически cookie из
входящего запроса в исходящий) — то есть пререндер в любом случае увидел бы anonymous. Если не выключить
пререндер, сгенерированный на сервере HTML всегда показывал бы «не авторизован», а сразу после загрузки WASM
в браузере — настоящее состояние: заметное мигание на каждой загрузке страницы.

### Защита маршрутов и API — сводная таблица

| Слой | Механизм | Где настроено |
|---|---|---|
| Blazor-страницы (Web + MAUI) | `AuthorizeRouteView` + `[Authorize]` на странице | `Routes.razor` в каждом хосте |
| Blazor-страницы (Wasm) | `<AuthorizeView>` внутри страницы — без `[Authorize]`, т.к. у хоста нет серверной identity (см. выше) | `Home.razor` в `Blazaui.Auth.Wasm.Client` (контент — общий `HomeContent.razor` из `UI`) |
| Неавторизован (аноним) → редирект | `NotAuthorized` → `RedirectToLogin.razor` (общий, из `Blazaui.Auth.UI`) | `Routes.razor` (Web/MAUI) или прямо в странице (Wasm) |
| Авторизован, но без прав → «Нет доступа» | `NotAuthorized` → `AccessDenied.razor` (общий, из `Blazaui.Auth.UI`) вместо повторного `RedirectToLogin` | там же — ветвление по `context.User.Identity.IsAuthenticated` |
| Web/Wasm cookie | ASP.NET Core Identity cookie, `LoginPath="/login"`, 401/403 вместо редиректа для `/api/*` | `Program.cs` → `ConfigureApplicationCookie` |
| `GET api/auth/me` (Wasm cookie + MAUI Bearer, один эндпоинт) | `[Authorize(AuthenticationSchemes = "CookieOrBearer")]` | `AuthController.Me` + policy-схема в `Program.cs` |
| Будущий эндпоинт только для MAUI (Wasm его не вызывает) | `[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]` | контроллеры на будущих защищённых эндпоинтах |
| Будущий эндпоинт, который вызывает и Wasm тоже | `[Authorize(AuthenticationSchemes = "CookieOrBearer")]` — Bearer-only его просто не пустит с cookie | контроллеры на будущих защищённых эндпоинтах |
| Анонимный запрос к `/api/*` | чистый `401`/`403` (не `302` на `/login`, не HTML) — через `OnRedirectToLogin`/`OnRedirectToAccessDenied` (cookie-схема); JWT-схема отдаёт свой стандартный `401` как есть, потому что `/api/*` вообще исключён из `UseStatusCodePagesWithReExecute` — переписывать тело специально, чтобы не попасть под re-execute, больше не нужно | `Program.cs` |
| CSRF на state-changing `/api/*` | требование заголовка `X-Requested-With` на POST/PUT/PATCH/DELETE к `/api/*` — безусловно, для всех клиентов и в том числе для анонимных `login`/`register` | `Program.cs`, middleware перед `UseAuthorization()` |
| Rate limiting на `login`/`register` | fixed-window лимитер по IP клиента (`RateLimiting:Auth:PermitLimit`/`WindowSeconds` в конфигурации, по умолчанию 10 запросов/60 секунд); `GET api/auth/me` и `logout` под лимит не подпадают — иначе рутинная проверка «залогинен ли я ещё» могла бы исчерпать тот же бюджет и выглядеть как случайный разлогин | `[EnableRateLimiting("auth")]` на `Register`/`Login` в `AuthController`, политика — в `Program.cs` → `AddRateLimiter` |
| Кросс-origin доступ к API (Wasm) | CORS-политика по origin из конфигурации, с `AllowCredentials()` | `Blazaui.Auth.Web.Server/Program.cs` → `AddCors`/`UseCors`, `appsettings.json` → `Cors:Origins` |
| Кто есть кто | `ClaimTypes.NameIdentifier` — одинаково читается что из cookie, что из JWT (за счёт `JwtRegisteredClaimNames.Sub` при генерации токена) | `HttpContext.User` |

## Как запустить у себя после клонирования

Проект **сознательно не содержит** ни строки подключения к БД, ни секрета для подписи JWT — только пустые
плейсхолдеры в `appsettings.Development.json`. Без шага ниже приложение при старте упадёт с понятным
сообщением, что именно нужно задать.

### 1. Подготовить SQL Server

Подойдёт LocalDB, полноценный SQL Server или Express — что угодно, до чего дотягивается строка подключения.
Саму базу руками создавать не нужно — её создаст миграция (шаг 3).

### 2. Задать секреты для `Blazaui.Auth.Web.Server`

Через [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) — они хранятся вне
репозитория (`%APPDATA%\Microsoft\UserSecrets\...` / `~/.microsoft/usersecrets/...`) и никогда не попадают в git:

```bash
cd Blazaui.Auth.Web.Server
dotnet user-secrets init

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\mssqllocaldb;Database=BlazauiAuthDb;Trusted_Connection=True;MultipleActiveResultSets=true"

# ключ должен быть длинным и случайным, не короче 32 байт (256 бит) — HMACSHA256 требует
# ключ такой длины, и это проверяется при старте (см. ниже)
dotnet user-secrets set "JwtSettings:SecretKey" "<сгенерировать случайную строку 64+ байт>"
```

Сгенерировать случайный ключ можно так — через `RandomNumberGenerator`, а не `Get-Random`: последний не
криптографический ГПСЧ и не годится для секрета, которым подписываются токены.

```powershell
# PowerShell 7+ (.NET 6+): RandomNumberGenerator.GetBytes — статический метод
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(64))
```

```powershell
# PowerShell 5.1 (.NET Framework): статического GetBytes(int) ещё нет, нужен экземпляр
$bytes = New-Object byte[] 64
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
[Convert]::ToBase64String($bytes)
```

`ConnectionStrings:DefaultConnection`, `Cors:Origins` и все поля `JwtSettings` (включая минимальную длину
ключа) проверяются через `IOptions<T>.ValidateOnStart()` — отсутствующее или некорректное значение валит
приложение сразу при старте с понятным сообщением, а не роняет его на первом запросе, который до этого
значения дотянется.

Для продакшена user-secrets не используются — те же ключи задаются через переменные окружения
(`ConnectionStrings__DefaultConnection`, `JwtSettings__SecretKey`, двойное подчёркивание — соглашение
ASP.NET Core) или настоящий secret-менеджер (Key Vault и т.п.), но никогда — в `appsettings*.json`.

### 3. Запустить

```bash
dotnet run --project Blazaui.Auth.Web.Server
```

Миграция (`InitIdentity`) уже лежит в репозитории (`Blazaui.Auth.Infrastructure/Data/Migrations`) и применяется
**автоматически при старте** — через `IDatabaseInitializer` (`Services/DatabaseInitializer.cs`, вызывается из
`Program.cs`; боевая реализация — `MigratingDatabaseInitializer.Initialize()` → `db.Database.Migrate()`) —
базу и таблицы создавать отдельной командой не нужно, достаточно валидной строки подключения из шага 2.
Интерфейс — не абстракция ради абстракции, а единственный шов, которым интеграционные тесты подменяют
инициализацию на `EnsureCreated()` (см. `Blazaui.Auth.Tests`): штатные миграции содержат SqlServer-специфичные
типы столбцов и не выполняются на Sqlite, которую используют тесты.

По умолчанию сервер поднимется на `https://localhost:7058` (см. `Properties/launchSettings.json`). Откройте
`/register`, заведите пользователя — попадёте на защищённую `/` (главная страница помечена `[Authorize]` как
демонстрация).

Если модель данных поменяется в будущем и понадобится новая миграция — `dotnet-ef` для этого всё равно нужен
(`dotnet tool install --global dotnet-ef`):

```bash
dotnet ef migrations add <Название> --project Blazaui.Auth.Infrastructure --startup-project Blazaui.Auth.Web.Server -o Data/Migrations
```

её применять руками не надо — снова подхватится сама при следующем `dotnet run`.

### 4. MAUI-клиент (опционально)

`MauiProgram.cs` указывает на `https://localhost:7058` (на эмуляторе Android — автоматически `10.0.2.2` вместо
`localhost`). Если меняли порт сервера в `launchSettings.json` — поправьте `ServerUrl` в `MauiProgram.cs` тем же
значением. Сервер должен быть запущен параллельно с MAUI-приложением.

### 5. Wasm-клиент (опционально)

```bash
dotnet run --project Blazaui.Auth.Wasm/Blazaui.Auth.Wasm --launch-profile https
```

Поднимется на `https://localhost:7157` (см. `Blazaui.Auth.Wasm/Blazaui.Auth.Wasm/Properties/launchSettings.json`).
`Blazaui.Auth.Web.Server` должен быть запущен параллельно — так же, как и с MAUI. Если меняли порты в
`launchSettings.json` любого из двух проектов — поправьте синхронно:

- `ServerUrl` в `Blazaui.Auth.Wasm.Client/Program.cs` (куда Wasm-клиент шлёт запросы);
- `Cors:Origins` в `Blazaui.Auth.Web.Server/appsettings.json` — иначе браузер заблокирует запросы с нового
  origin (а с `AllowCredentials()` в CORS-политике нельзя просто разрешить «любой origin» — список должен
  быть явным).

## Известные упрощения

- Политика паролей задана явно в `Program.cs` (`AddIdentity(options => ...)`): минимум 6 символов, хотя бы
  одна цифра и хотя бы одна строчная буква (`RequireLowercase` нигде не выключен — остаётся дефолтным
  `true`), без требования заглавных букв/спецсимволов. Ужесточить/ослабить — там же.
- Refresh-токена нет — JWT (MAUI) просто живёт `JwtSettings:ExpiryMinutes` (по умолчанию 60 минут) и не
  продлевается. Вместо тихого зависания в состоянии "авторизован, но всё падает" сделан автоматический
  разлогин: MAUI сам проверяет `exp` на клиенте (`MauiAuthStateProvider`) и ловит `401` от сервера
  (`JwtAuthHandler`), очищая токен и возвращая пользователя к экрану логина. У Wasm эта проблема не стоит
  так остро — `WasmAuthStateProvider` вообще не хранит и не декодирует токен, а спрашивает сервер
  (`api/auth/me`) и кэширует ответ; от молча истёкшей cookie защищает тот же механизм, что у MAUI —
  `CookieCredentialsHandler` ловит `401` от сервера и зовёт `NotifyLoggedOut()`, сбрасывая кэш в anonymous
  без нового похода на сервер (иначе кэш так и показывал бы «авторизован» до следующего явного
  login/logout). Истечение самой сессии регулируется cookie-опциями Identity, а не отдельным сроком
  годности JWT. Продление сессии (refresh-токен) как отдельная фича не реализована.
- **У JWT нет отзыва.** Выданный токен валиден до `exp`, что бы ни произошло с учёткой за это время:
  — `LogoutAsync()` на MAUI — чисто локальная операция (`SecureStorage.Remove` + сброс состояния клиента),
    `POST api/auth/logout` для bearer-клиента вообще не вызывается — серверной сессии, которую можно было бы
    завершить, для JWT попросту нет;
  — смена пароля или удаление пользователя (через `UserManager`, не через API этого проекта — отдельного
    эндпоинта для этого нет) не инвалидируют уже выданные токены немедленно: `AddJwtBearer` проверяет только
    подпись/issuer/audience/`exp`, не `SecurityStamp` и не факт существования пользователя в БД на момент
    запроса. Токен остаётся рабочим до истечения `exp`, даже если аккаунт за это время удалён. Cookie-сессию
    (Web/Wasm) это не касается — её периодически ревалидирует `IdentityRevalidatingAuthenticationStateProvider`
    (сверка `SecurityStamp`) плюс штатная ревалидация cookie в самом Identity.
- CORS на `Blazaui.Auth.Web.Server` читается из конфигурации (`Cors:Origins`), но в `appsettings.json`
  захардкожены сами значения (localhost-порты Wasm-хоста) — нормально для локальной разработки, для
  реального деплоя значения просто нужно переопределить через переменные окружения/секрет-менеджер, как и
  остальные настройки.
- CSRF-защита (`X-Requested-With`) — простая и достаточная для масштаба примера, но не полноценный
  anti-CSRF токен с привязкой к сессии; для публичного продакшена стоит присмотреться к встроенному
  ASP.NET Core Antiforgery или аналогу. Проверка безусловна и касается в том числе `login`/`register` —
  login CSRF этим закрыт (см. раздел «CSRF» выше).
- **Шаблон рассчитан на размещение в корне домена** (`https://example.com/`, а не
  `https://example.com/app/`). `ReturnUrlValidator`, `RedirectToLogin` и дефолтный `returnUrl = "/"` считают
  путь от `BaseUri`, что при корневом хостинге совпадает с корнем сайта; под поддиректорией это потребует
  отдельной проверки (сейчас не делалось и не тестировалось).
- **Rate limiting за обратным прокси или NAT.** Лимитер партиционирует по `HttpContext.Connection.
  RemoteIpAddress` — за прокси (nginx, Azure App Service и т.п.) или NAT это IP самого прокси для всех
  клиентов разом, то есть все они делят один бюджет на `login`/`register`. Для реального деплоя за прокси
  нужен `UseForwardedHeaders()` с явно заданными доверенными прокси/сетями (не «доверять любому
  `X-Forwarded-For` вслепую» — это отдельная уязвимость, если прокси, которому не доверяли, может
  подделать заголовок).
- `Blazaui.Auth.Core`, `Infrastructure` и `UI` не содержат ничего специфичного для конкретного домена —
  это чистая инфраструктура аутентификации, поверх которой добавляется остальная функциональность приложения.

## Возможные улучшения

### BFF (Backend-For-Frontend) — следующий шаг после cookie для Wasm

Изначально Wasm-клиент в этом проекте хранил JWT в `localStorage` браузера — простой, но не то, как это
стоит делать в бою: содержимое `localStorage` доступно любому JS на странице, и при XSS токен потенциально
можно похитить (тот же риск у `sessionStorage` и `IndexedDB` — ни один не «безопаснее» другого, раз все
читаются одинаково). Сейчас Wasm переведён на ту же HttpOnly-cookie, что и Web (см. «Wasm-путь (cookie)»
выше) — это и есть тот самый «лёгкий вариант» без смены архитектуры: токен вообще не существует в браузере,
cookie читать из JS нельзя, а сессия управляется ровно теми же механизмами Identity, что и у Web-клиента.

Более тяжёлый, но более гибкий следующий шаг — полноценный **BFF-паттерн** (его же советует черновик RFC
«OAuth 2.0 for Browser-Based Apps»): между браузером и защищённым API встаёт прокси-сервер, который сам
держит access/refresh-токены на своей стороне (in-memory/Redis), а браузеру выдаёт только cookie сессии.
Смысл добавлять BFF поверх уже работающей cookie-схемы появляется, когда:

- аутентификация переезжает на **внешний OIDC-провайдер** (Entra ID, Keycloak, Auth0 и т.п.) — BFF обычно и
  существует для того, чтобы спрятать токен-обмен с внешним provider'ом от браузера;
- нужен прокси-слой, скрывающий реальный адрес/топологию API от клиента, или агрегирующий несколько
  бэкендов за одним фронтовым origin'ом.

Готовая реализация под ASP.NET Core — пакет `Duende.BFF`, но у него есть два предположения, которые стоит
проверить ДО того, как тянуть его в проект: он рассчитан именно на **внешний OIDC-провайдер** (а не
«сервер сам себе Identity», как здесь), и распространяется по **коммерческой лицензии** (бесплатна только
ниже определённого порога выручки компании — см. актуальные условия на сайте Duende). Если оба условия не
подходят — cookie-схема, которая уже реализована в этом проекте, и есть разумная конечная точка, а не
промежуточный шаг к чему-то большему.
