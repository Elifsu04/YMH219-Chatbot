namespace Chatbot;

/// <summary>Servise erişim, model veya dosya kaynaklı, kullanıcıya gösterilecek anlaşılır hata.</summary>
public class ChatException : Exception
{
    public ChatException(string message) : base(message) { }

    public ChatException(string message, Exception inner) : base(message, inner) { }
}
