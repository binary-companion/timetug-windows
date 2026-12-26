namespace TimeTug.Presentation.Inference;

/// <summary>
/// An external AI service the person can opt into as the duplicate finder (the Mac's <c>RemoteProviderKind</c>). The engine speaks each
/// protocol; the app supplies the address, the model name, the key and the HTTPS exchange.
/// </summary>
/// <param name="Protocol">The engine's wire name for the protocol.</param>
/// <param name="DefaultModel">A small, inexpensive model; the person can type another.</param>
/// <param name="KeyHeader">The header the key goes in, after <paramref name="KeyPrefix"/>.</param>
public sealed record RemoteProvider(string Id, string DisplayName, string Protocol, string Endpoint, string DefaultModel, string KeyHeader, string KeyPrefix)
{
    public static IReadOnlyList<RemoteProvider> All { get; } =
    [
        new("openai", "OpenAI", "openai", "https://api.openai.com/v1/responses", "gpt-6-luna", "Authorization", "Bearer "),
        new("anthropic", "Anthropic", "anthropic", "https://api.anthropic.com/v1/messages", "claude-haiku-5-5", "x-api-key", ""),
        new("jev", "TypeSafe (Jev)", "jev", "https://api.typesafe.ai/v1/systemone", "jev-latest", "Authorization", "Bearer "),
    ];

    public static RemoteProvider? Find(string? id) => All.FirstOrDefault(p => p.Id == id);
}
