using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chatbot;

/// <summary>
/// Yerel LLM servisi Ollama ile konuşan sınıf (sohbet mantığı burada kapsüllenir).
/// HttpClient ile POST isteği gönderir, JSON gövdeyi System.Text.Json ile hazırlar ve çözümler.
/// Cevap akış (stream) olarak gelir; parçalar geldikçe arayüze iletilir.
/// Tüm ağ/servis hataları ChatException olarak anlaşılır biçimde bildirilir.
/// </summary>
public class ChatService
{
    public const string DefaultBaseUrl = "http://localhost:11434";

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(180); // ilk istekte model belleğe yüklenir
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(10);

    // Akış uzun sürebileceği için HttpClient zaman aşımı kapalı; süreleri kendimiz yönetiriz.
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly Uri _baseUri;

    public ChatService(string baseUrl = DefaultBaseUrl)
    {
        _baseUri = new Uri(baseUrl.TrimEnd('/') + "/");
    }

    public string BaseUrl => _baseUri.ToString().TrimEnd('/');

    private string UnreachableMessage =>
        $"Ollama'ya ulaşılamadı ({BaseUrl}).\n\n" +
        "Ollama kurulu ve çalışıyor mu? Kurulumdan sonra uygulamanın arka planda açık olduğundan emin olun. " +
        "Komut satırında \"ollama list\" yazarak kontrol edebilirsiniz.";

    /// <summary>Yüklü modellerin adlarını getirir (GET /api/tags).</summary>
    public async Task<IReadOnlyList<string>> GetModelsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(ShortTimeout);

            using var response = await Http.GetAsync(new Uri(_baseUri, "api/tags"), cts.Token);
            if (!response.IsSuccessStatusCode)
                throw new ChatException($"Model listesi alınamadı (HTTP {(int)response.StatusCode}).");

            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);

            var names = new List<string>();
            if (doc.RootElement.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in models.EnumerateArray())
                {
                    if (m.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } name)
                        names.Add(name);
                }
            }
            return names;
        }
        catch (ChatException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new ChatException(UnreachableMessage, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ChatException(UnreachableMessage, ex);
        }
        catch (JsonException ex)
        {
            throw new ChatException("Servisten beklenmeyen bir cevap alındı.", ex);
        }
    }

    /// <summary>
    /// Konuşmayı modele gönderir (POST /api/chat) ve cevabı akış olarak okur.
    /// Her parça geldiğinde <paramref name="onChunk"/> çağrılır. Tam cevabı döndürür.
    /// </summary>
    public async Task<string> SendAsync(
        string model,
        IReadOnlyList<ChatMessage> messages,
        Action<string>? onChunk,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new ChatException("Bir model adı girin veya listeden seçin (örn. llama3.2:1b).");
        if (messages.Count == 0)
            throw new ChatException("Gönderilecek mesaj yok.");

        string body = JsonSerializer.Serialize(new ChatRequest(model.Trim(), messages, Stream: true));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseUri, "api/chat"))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        try
        {
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectCts.CancelAfter(ConnectTimeout);

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connectCts.Token);
            connectCts.CancelAfter(Timeout.InfiniteTimeSpan); // bağlantı kuruldu; akış sırasında zaman aşımı yok

            if (!response.IsSuccessStatusCode)
                throw await CreateHttpErrorAsync(response, model, cancellationToken);

            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var full = new StringBuilder();
            while (true)
            {
                string? line = await reader.ReadLineAsync(cancellationToken);
                if (line is null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                var (chunk, done) = ParseLine(line);
                if (chunk.Length > 0)
                {
                    full.Append(chunk);
                    onChunk?.Invoke(chunk);
                }
                if (done) break;
            }

            if (full.Length == 0)
                throw new ChatException("Model boş bir yanıt döndürdü. Mesajı değiştirip tekrar deneyin.");

            return full.ToString();
        }
        catch (ChatException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // kullanıcı iptal etti; arayüz bunu ayrıca ele alır
        }
        catch (OperationCanceledException ex)
        {
            throw new ChatException(
                "Model zamanında yanıt vermedi. Model ilk kullanımda belleğe yüklendiği için ilk cevap uzun sürebilir; tekrar deneyin.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ChatException(UnreachableMessage, ex);
        }
        catch (IOException ex)
        {
            throw new ChatException("Servisle bağlantı yanıt sırasında koptu. Ollama'nın çalıştığından emin olup tekrar deneyin.", ex);
        }
    }

    /// <summary>Akıştaki tek bir JSON satırını çözümler: (metin parçası, bitti mi).</summary>
    private static (string Chunk, bool Done) ParseLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var error))
                throw new ChatException($"Servis hata döndürdü: {error.GetString()}");

            string chunk = "";
            if (root.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                chunk = content.GetString() ?? "";
            }

            bool done = root.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.True;
            return (chunk, done);
        }
        catch (JsonException ex)
        {
            throw new ChatException("Servisten beklenmeyen bir cevap alındı.", ex);
        }
    }

    private static async Task<ChatException> CreateHttpErrorAsync(
        HttpResponseMessage response, string model, CancellationToken cancellationToken)
    {
        string details = "";
        try
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e))
                details = e.GetString() ?? "";
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException)
        {
            // Gövde okunamazsa yalnızca durum koduyla bildir.
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
            return new ChatException(
                $"'{model}' modeli yüklü değil.\n\nKomut satırında şunu çalıştırın:\n  ollama pull {model}\n\n" +
                "veya listeden yüklü bir model seçin.");

        return new ChatException(
            $"Servis hata döndürdü (HTTP {(int)response.StatusCode}). {details}".Trim());
    }

    private record ChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages,
        [property: JsonPropertyName("stream")] bool Stream);
}
