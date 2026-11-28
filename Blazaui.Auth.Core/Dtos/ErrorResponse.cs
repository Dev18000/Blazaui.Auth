namespace Blazaui.Auth.Core.Dtos;

// Single shape for every auth error body (register's multiple Identity errors, login's one
// message) so every client (Web JS, MAUI, Wasm) parses errors the same way instead of each
// guessing between an "errors" array and a lone "error" string.
public record ErrorResponse(IReadOnlyList<string> Errors)
{
    public static ErrorResponse Single(string message) => new(new[] { message });
}
