using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Chatbot;

/// <summary>Sohbet dosyası: sistem talimatı, model adı ve mesajlar.</summary>
public class ChatHistoryFile
{
    public string SystemPrompt { get; set; } = "";
    public string Model { get; set; } = "";
    public DateTime SavedAt { get; set; } = DateTime.Now;
    public List<ChatMessage> Messages { get; set; } = new();
}

/// <summary>Sohbet geçmişini JSON dosyasına kaydeder ve okur.</summary>
public static class ChatHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Türkçe karakterler okunabilir kalsın
    };

    public static void Save(string path, ChatHistoryFile file)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOptions), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ChatException($"Sohbet kaydedilemedi:\n{path}\n\n{ex.Message}", ex);
        }
    }

    public static ChatHistoryFile Load(string path)
    {
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var file = JsonSerializer.Deserialize<ChatHistoryFile>(json, JsonOptions)
                       ?? throw new ChatException("Sohbet dosyası boş.");

            // Bozuk/elle düzenlenmiş dosyalara karşı: yalnızca geçerli mesajları al.
            file.Messages = file.Messages
                .Where(m => m is not null
                            && (m.Role == ChatRoles.User || m.Role == ChatRoles.Assistant)
                            && !string.IsNullOrEmpty(m.Content))
                .ToList();
            file.SystemPrompt ??= "";
            file.Model ??= "";
            return file;
        }
        catch (FileNotFoundException ex)
        {
            throw new ChatException($"Dosya bulunamadı:\n{path}", ex);
        }
        catch (JsonException ex)
        {
            throw new ChatException($"Sohbet dosyası bozuk veya geçersiz biçimde:\n{path}", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ChatException($"Dosya okunamadı:\n{path}\n\n{ex.Message}", ex);
        }
    }
}
