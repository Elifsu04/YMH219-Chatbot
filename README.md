# YMH219-Chatbot

Nesne Tabanlı Programlama (YMH219) dersi için geliştirilmiş, bir büyük dil modeliyle (LLM) sohbet eden Windows Forms uygulaması. Model **bilgisayarda yerel olarak** (Ollama ile) çalışır; konuşma geçmişi her istekte modele gönderildiği için bot önceki mesajların bağlamını korur.

**Öğrenci:** Elif su Kansu

**Öğrenci No:** 250541004

## Proje Amacı

`HttpClient` ile POST isteği göndermek ve JSON gövde hazırlamak, `async/await` ile arayüzü bloklamadan çalışmak, `System.Text.Json` ile cevabı çözümlemek, konuşma geçmişini koleksiyonda tutarak bağlamı yönetmek ve sohbet mantığını ayrı bir servis sınıfında kapsüllemek.

## Kullanılan Model / Servis ve Teknolojiler

- **LLM servisi:** [Ollama](https://ollama.com) (yerel, ücretsiz) — REST API: `POST /api/chat` ve `GET /api/tags`
- **Kullanılan model:** llama3.2:1b (örn. `llama3.2:1b`)
- **Neden yerel model?** Ücretsizdir, internet gerektirmez ve **API anahtarı kullanılmaz**; bu yüzden depoda gizli bilgi yoktur.
- C# / .NET 10 (`net10.0-windows`), Windows Forms, Visual Studio 2026
- `HttpClient`, `async/await`, `System.Text.Json`
- Harici NuGet paketi kullanılmamıştır.

## Kurulum ve Çalıştırma

1. **Ollama'yı kurun:** https://ollama.com/download adresinden indirip kurun (kurulumdan sonra arka planda çalışır).
2. **Bir model indirin** (komut satırında):
   ```
   ollama pull llama3.2:1b
   ```
   Kurulu modelleri görmek için: `ollama list`
3. Depoyu klonlayın: `git clone https://github.com/Elifsu04/YMH219-Chatbot.git`
4. `YMH219-Chatbot.csproj` dosyasını Visual Studio ile açın ve `F5` ile çalıştırın (veya `dotnet run`).
5. Uygulama açılışta Ollama'dan yüklü modelleri listeler. Listeden bir model seçip mesaj yazın.

Gereksinimler: Windows, .NET 10 SDK, Ollama ve en az bir indirilmiş model (küçük modeller için ~4 GB boş RAM önerilir).

## Temel Özellikler

- Mesaj yazıp gönderme (Enter: gönder, Shift+Enter: yeni satır); bot cevabı **akış halinde** (parça parça) görünür
- **Konuşma geçmişi** (`ChatSession`) tutulur ve her istekte modele gönderilir; bot önceki mesajları hatırlar (son 20 mesaj)
- **Sistem talimatı:** botun rolü ayarlanabilir (varsayılan: ders asistanı)
- **Model seçimi:** yüklü modeller Ollama'dan listelenir
- **Geçmişi temizleme:** düğme veya `/temizle` komutu
- **Sohbeti kaydet / yükle:** JSON dosyası olarak
- İstek sürerken arayüz donmaz; **Durdur** düğmesiyle istek iptal edilebilir
- Hata yönetimi (uygulama çökmez, anlaşılır mesaj gösterilir): Ollama çalışmıyor/ulaşılamıyor, model yüklü değil, zaman aşımı, bağlantının yanıt sırasında kopması, bozuk JSON cevabı, bozuk sohbet dosyası. Hata olduğunda yazılan mesaj kutuda kalır ve konuşma geçmişi bozulmaz.

## Sınıf Yapısı

| Sınıf | Görev |
|---|---|
| `ChatService` | Ollama ile HTTP/JSON iletişimi (sohbet mantığı burada kapsüllenir) |
| `ChatSession` | Konuşma geçmişi (`List<ChatMessage>`), sistem talimatı, bağlam penceresi |
| `ChatMessage` | Tek mesaj (rol + içerik) |
| `ChatHistoryStore` | Sohbeti JSON dosyasına kaydeder/yükler |
| `ChatException` | Kullanıcıya gösterilecek anlaşılır hata |
| `MainForm` | Arayüz ve olaylar |

## Ekran Görüntüleri

![Sohbet](screenshots/sohbet.png)
![Hata mesajı (Ollama kapalı)](screenshots/hata.png)

## Bilinen Sınırlamalar / Geliştirme Notları

- Cevap kalitesi ve hızı seçilen modele ve bilgisayara bağlıdır; küçük modeller Türkçede hata yapabilir ve CPU'da yavaş olabilir. İlk cevap, model belleğe yüklendiği için daha uzun sürer.
- Bağlam penceresi sınırlıdır; isteğe yalnızca son 20 mesaj eklenir, daha eski mesajlar unutulur.
- Yalnızca Ollama desteklenir; bulut tabanlı API'ler (anahtar gerektirenler) eklenmemiştir.
- Bot cevapları yanlış olabilir; önemli bilgiler doğrulanmalıdır. Uygulama eğitsel amaçla geliştirilmiştir.
- Kullanılan llama3.2:1b modeli çok küçük olduğu için Türkçe cevapları zayıf olabilir; bağlam testleri İngilizce mesajlarla yapılmıştır.
