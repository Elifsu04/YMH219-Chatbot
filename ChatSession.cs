namespace Chatbot;

/// <summary>
/// Konuşma geçmişini (bağlamı) tutar. Her istekte önceki mesajlar modele tekrar gönderilir;
/// böylece bot önceki konuşmayı "hatırlar". Servisi ve arayüzü bilmez.
/// </summary>
public class ChatSession
{
    /// <summary>Modelin bağlam penceresi sınırlıdır; isteğe yalnızca son N mesaj eklenir.</summary>
    public const int MaxContextMessages = 20;

    private readonly List<ChatMessage> _messages = new();

    /// <summary>Botun rolünü belirleyen sistem talimatı (örn. "Sen bir ders asistanısın").</summary>
    public string SystemPrompt { get; set; } = "";

    public IReadOnlyList<ChatMessage> Messages => _messages;

    public void AddUser(string content) => _messages.Add(new ChatMessage(ChatRoles.User, content));

    public void AddAssistant(string content) => _messages.Add(new ChatMessage(ChatRoles.Assistant, content));

    /// <summary>Başarısız bir istekten sonra eklenmiş son kullanıcı mesajını geri alır.</summary>
    public void RemoveLast()
    {
        if (_messages.Count > 0)
            _messages.RemoveAt(_messages.Count - 1);
    }

    public void Clear() => _messages.Clear();

    public void Replace(IEnumerable<ChatMessage> messages)
    {
        _messages.Clear();
        _messages.AddRange(messages);
    }

    /// <summary>Servise gönderilecek mesaj listesi: sistem talimatı + son N mesaj.</summary>
    public IReadOnlyList<ChatMessage> BuildRequestMessages()
    {
        var list = new List<ChatMessage>();
        if (!string.IsNullOrWhiteSpace(SystemPrompt))
            list.Add(new ChatMessage(ChatRoles.System, SystemPrompt.Trim()));

        list.AddRange(_messages.TakeLast(MaxContextMessages));
        return list;
    }
}
