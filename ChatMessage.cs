using System.Text.Json.Serialization;

namespace Chatbot;

/// <summary>Sohbetteki tek bir mesaj. Ollama API'sinin beklediği "role" ve "content" alanlarıyla serileştirilir.</summary>
public record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

/// <summary>Mesaj rolleri.</summary>
public static class ChatRoles
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
}
