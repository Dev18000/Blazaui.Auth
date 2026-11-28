namespace Blazaui.Auth.Web.Server.Options;

// Named for what it's actually for (the Wasm client's cross-origin access), not just
// "CorsOptions" — that name collides with the framework's own
// Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions, confusing to read next to it.
public class WasmCorsOptions
{
    public const string SectionName = "Cors";

    public string[] Origins { get; set; } = Array.Empty<string>();
}
