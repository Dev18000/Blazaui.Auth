# Blazaui.Auth

Готовый пример аутентификации для связки **Blazor Web App (Server)** + **.NET MAUI Blazor Hybrid** с общей кодовой базой:
один сервер, одна база (ASP.NET Core Identity), одна учётная запись на всех устройствах. Web получает
HttpOnly-cookie, MAUI — JWT. Оба механизма выдаются одним и тем же контроллером за один запрос.

Проект — референс/шаблон: если нужна такая связка (общий Razor UI + сервер на cookie + мобильный/десктопный
клиент на JWT), можно смотреть сюда как на рабочий пример и переносить подход к себе.

## Структура решения

```
Blazaui.Auth
├── Blazaui.Auth.Core            модели, DTO, интерфейсы — не знает про платформу
├── Blazaui.Auth.Infrastructure  EF Core (Identity), генерация JWT
│      └── → Core
├── Blazaui.Auth.UI              общие Razor-компоненты (страница логина, редирект)
│      └── → Core
├── Blazaui.Auth.Web.Server      Blazor Web App (Server) + REST API для аутентификации
│      └── → Core + Infrastructure + UI
└── Blazaui.Auth.Maui            .NET MAUI Blazor Hybrid
       └── → Core + UI
```

## Как это работает

```
Blazaui.Auth.UI (AuthPage.razor)         ← общий компонент логина/регистрации, рендерится и на Web, и в MAUI
        │  зависит от контракта
        ▼
IAuthService (Blazaui.Auth.Core)         ← LoginAsync / RegisterAsync / LogoutAsync
        │  у каждой платформы своя реализация
        ├─ Web:  WebAuthService  → JS-интероп → fetch(credentials:'include')
        └─ MAUI: MauiAuthService → HttpClient → SecureStorage
        │  обе бьют в один и тот же API
        ▼
AuthController (Blazaui.Auth.Web.Server) ← UserManager + SignInManager + JwtTokenService
        ▼
ASP.NET Core Identity → AppDbContext : IdentityDbContext<ApplicationUser> → SQL Server
```

Ключевая деталь: **каждый успешный `login`/`register` выдаёт сразу оба механизма** — cookie (через
`SignInManager`) и JWT (через `JwtTokenService`) в теле ответа. Web-клиент JWT из ответа просто игнорирует,
MAUI-клиент игнорирует cookie (в MAUI `HttpClient` её и не сохраняет).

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

Единая точка входа для обеих платформ: `api/auth/{register|login|logout}`.

```csharp
var result = await _signInManager.PasswordSignInAsync(req.Email, req.Password, isPersistent: false, lockoutOnFailure: false);
if (!result.Succeeded) return Unauthorized(new { error = "Неверный email или пароль." });

var user = await _userManager.FindByEmailAsync(req.Email);
await _signInManager.SignInWithClaimsAsync(user!, isPersistent: false, ExtraClaims(user!));
// ↑ ставит HttpOnly cookie — используется Web-клиентом

return Ok(new AuthResponse(user!.Id, user.Email!, user.DisplayName, _jwt.GenerateToken(user)));
// ↑ Token в теле ответа используется MAUI-клиентом, Web его просто игнорирует
```

`ExtraClaims` добавляет claim `displayName` — и в cookie-принципал, и (отдельно) в JWT, — чтобы `MainLayout`
мог показать имя пользователя без похода в БД.

### Web-путь (cookie)

`WebAuthService` не знает про Identity — дёргает JS-функцию:

```csharp
public Task<string?> LoginAsync(string email, string password) =>
    _js.InvokeAsync<string?>("blazauiAuth.auth", "/api/auth/login", new { email, password }).AsTask();
```

```js
// wwwroot/js/auth.js
window.blazauiAuth.auth = async function (url, data) {
    const response = await fetch(url, {
        method: 'POST', credentials: 'include', // ← ключевая строка: браузер сам
        headers: { 'Content-Type': 'application/json' },  //   принимает и хранит Set-Cookie
        body: JSON.stringify(data)
    });
    if (response.ok) return null;
    // иначе парсим { error } / { errors: [...] } и возвращаем текст в Blazor
};
```

После этого вся навигация по Web-приложению защищена cookie, а не JWT — `AuthorizeRouteView` в
`Routes.razor` берёт `ClaimsPrincipal` прямо из `HttpContext`, без единого HTTP-запроса.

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

### Защита маршрутов и API — сводная таблица

| Слой | Механизм | Где настроено |
|---|---|---|
| Blazor-страницы (Web + MAUI, общие) | `AuthorizeRouteView` + `[Authorize]` на странице | `Routes.razor` в каждом хосте |
| Неавторизован → редирект | `NotAuthorized` → `RedirectToLogin.razor` (общий, из `Blazaui.Auth.UI`) | `Routes.razor` |
| Web cookie | ASP.NET Core Identity cookie, `LoginPath="/login"` | `Program.cs` → `ConfigureApplicationCookie` |
| HTTP API для внешних клиентов (MAUI и т.п.) | `[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]` | контроллеры на будущих защищённых эндпоинтах |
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

# ключ должен быть длинным и случайным, например:
dotnet user-secrets set "JwtSettings:SecretKey" "<сгенерировать случайную строку 64+ байт>"
```

Сгенерировать случайный ключ можно так:

```powershell
[Convert]::ToBase64String((1..64 | ForEach-Object { Get-Random -Maximum 256 }))
```

Для продакшена user-secrets не используются — те же ключи задаются через переменные окружения
(`ConnectionStrings__DefaultConnection`, `JwtSettings__SecretKey`, двойное подчёркивание — соглашение
ASP.NET Core) или настоящий secret-менеджер (Key Vault и т.п.), но никогда — в `appsettings*.json`.

### 3. Запустить

```bash
dotnet run --project Blazaui.Auth.Web.Server
```

Миграция (`InitIdentity`) уже лежит в репозитории (`Blazaui.Auth.Infrastructure/Data/Migrations`) и применяется
**автоматически при старте** (`db.Database.Migrate()` в `Program.cs`) — базу и таблицы создавать отдельной командой
не нужно, достаточно валидной строки подключения из шага 2.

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

## Известные упрощения

- Политика паролей задана явно в `Program.cs` (`AddIdentity(options => ...)`): минимум 6 символов и хотя бы
  одна цифра, без требования заглавных букв/спецсимволов. Ужесточить/ослабить — там же.
- Refresh-токена нет — JWT просто живёт `JwtSettings:ExpiryMinutes` (по умолчанию 60 минут) и не продлевается.
  Вместо тихого зависания в состоянии "авторизован, но всё падает" сделан автоматический разлогин: MAUI сам
  проверяет `exp` на клиенте (`MauiAuthStateProvider`) и ловит `401` от сервера (`JwtAuthHandler`), очищая
  токен и возвращая пользователя к экрану логина. Само продление сессии (refresh-токен) — как отдельная
  фича, не реализовано ни здесь, ни в Finami, из которого перенесена эта схема.
- `Blazaui.Auth.Core`, `Infrastructure` и `UI` не содержат ничего специфичного для конкретного домена —
  это чистая инфраструктура аутентификации, поверх которой добавляется остальная функциональность приложения.
