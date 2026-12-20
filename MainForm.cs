namespace Chatbot;

/// <summary>
/// Ana pencere: sohbet penceresi, mesaj kutusu, model seçimi ve bot rolü (sistem talimatı).
/// Cevaplar akış olarak yazılır; istek sürerken arayüz donmaz ve istek durdurulabilir.
/// </summary>
public class MainForm : Form
{
    private const string DefaultSystemPrompt = "Sen yardımsever bir ders asistanısın. Kısa, anlaşılır ve Türkçe cevap ver.";

    private readonly ChatService _service = new();
    private readonly ChatSession _session = new();
    private CancellationTokenSource? _cts;

    private readonly Font _regular = new("Segoe UI", 10.5f);
    private readonly Font _bold = new("Segoe UI", 10.5f, FontStyle.Bold);

    private readonly ComboBox _cmbModel = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 230 };
    private readonly Button _btnRefresh = new() { Text = "Modelleri Yenile", Size = new Size(130, 28) };
    private readonly TextBox _txtSystem = new() { Dock = DockStyle.Fill, Multiline = true, Text = DefaultSystemPrompt, ScrollBars = ScrollBars.Vertical };
    private readonly RichTextBox _chat = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BackColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle,
        DetectUrls = false,
        HideSelection = false
    };
    private readonly TextBox _txtInput = new() { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Segoe UI", 11) };

    private readonly Button _btnSend = new() { Text = "Gönder", Dock = DockStyle.Fill };
    private readonly Button _btnStop = new() { Text = "Durdur", Dock = DockStyle.Fill, Visible = false };
    private readonly Button _btnClear = new() { Text = "Geçmişi Temizle", Size = new Size(125, 32) };
    private readonly Button _btnSave = new() { Text = "Sohbeti Kaydet", Size = new Size(115, 32) };
    private readonly Button _btnLoad = new() { Text = "Sohbet Yükle", Size = new Size(105, 32) };

    private readonly ToolStripStatusLabel _lblStatus = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Visible = false, Width = 120 };

    public MainForm()
    {
        Text = "YMH219 - LLM Sohbet Botu";
        ClientSize = new Size(900, 700);
        MinimumSize = new Size(720, 560);
        StartPosition = FormStartPosition.CenterScreen;
        _chat.Font = _regular;

        BuildLayout();
        WireEvents();

        ShowInfo("Merhaba! Aşağıya bir mesaj yazıp Enter'a basın (Shift+Enter: yeni satır).\n" +
                 "Geçmişi silmek için \"/temizle\" yazabilir veya \"Geçmişi Temizle\" düğmesini kullanabilirsiniz.\n");
        SetStatus("Hazır.");

        Shown += async (_, _) => await LoadModelsAsync();
    }

    // ---------- Arayüz ----------

    private void BuildLayout()
    {
        var status = new StatusStrip();
        status.Items.Add(_lblStatus);
        status.Items.Add(_progress);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.Controls.Add(BuildTopPanel(), 0, 0);
        root.Controls.Add(_chat, 0, 1);
        root.Controls.Add(BuildInputRow(), 0, 2);
        root.Controls.Add(BuildButtonRow(), 0, 3);

        Controls.Add(root);
        Controls.Add(status);
    }

    private Control BuildTopPanel()
    {
        var modelRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        modelRow.Controls.Add(new Label { Text = "Model:", AutoSize = false, Width = 55, Height = 28, TextAlign = ContentAlignment.MiddleLeft });
        modelRow.Controls.Add(_cmbModel);
        modelRow.Controls.Add(_btnRefresh);

        var promptGroup = new GroupBox { Text = "Botun rolü (sistem talimatı)", Dock = DockStyle.Fill };
        promptGroup.Controls.Add(_txtSystem);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(modelRow, 0, 0);
        layout.Controls.Add(promptGroup, 0, 1);
        return layout;
    }

    private Control BuildInputRow()
    {
        var buttons = new Panel { Dock = DockStyle.Fill };
        buttons.Controls.Add(_btnSend);
        buttons.Controls.Add(_btnStop);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 6, 0, 0) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        layout.Controls.Add(_txtInput, 0, 0);
        layout.Controls.Add(buttons, 1, 0);
        return layout;
    }

    private Control BuildButtonRow()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        row.Controls.AddRange(new Control[] { _btnClear, _btnSave, _btnLoad });
        return row;
    }

    private void WireEvents()
    {
        _btnSend.Click += async (_, _) => await SendAsync();
        _btnStop.Click += (_, _) => _cts?.Cancel();
        _btnRefresh.Click += async (_, _) => await LoadModelsAsync();
        _btnClear.Click += (_, _) => ClearHistory(askConfirmation: true);
        _btnSave.Click += (_, _) => SaveChat();
        _btnLoad.Click += (_, _) => LoadChat();

        _txtInput.KeyDown += async (_, e) =>
        {
            // Enter gönderir, Shift+Enter yeni satır ekler.
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                await SendAsync();
            }
        };
    }

    // ---------- Sohbet ----------

    private async Task SendAsync()
    {
        if (_cts is not null) return; // zaten bir cevap bekleniyor

        string text = _txtInput.Text.Trim();
        if (text.Length == 0) return;

        if (text.Equals("/temizle", StringComparison.OrdinalIgnoreCase))
        {
            _txtInput.Clear();
            ClearHistory(askConfirmation: false);
            return;
        }

        string model = _cmbModel.Text.Trim();
        if (model.Length == 0)
        {
            ShowWarning("Bir model adı girin veya listeden seçin (örn. llama3.2:1b).");
            _cmbModel.Focus();
            return;
        }

        _session.SystemPrompt = _txtSystem.Text;
        _session.AddUser(text);
        _txtInput.Clear();

        Append("Sen: ", Color.RoyalBlue, bold: true);
        Append(text + "\n\n", Color.Black);
        Append("Bot: ", Color.SeaGreen, bold: true);

        _cts = new CancellationTokenSource();
        try
        {
            SetBusy(true);
            SetStatus("Bot yazıyor...");

            // await sonrası arayüz iş parçacığına döndüğümüz için parçalar doğrudan eklenebilir.
            string reply = await _service.SendAsync(
                model,
                _session.BuildRequestMessages(),
                chunk => Append(chunk, Color.Black),
                _cts.Token);

            _session.AddAssistant(reply);
            Append("\n\n", Color.Black);
            SetStatus($"Hazır. Konuşmada {_session.Messages.Count} mesaj var.");
        }
        catch (OperationCanceledException)
        {
            _session.RemoveLast(); // cevap tamamlanmadı; bağlamda yarım çift kalmasın
            Append("\n[Durduruldu]\n\n", Color.DimGray);
            _txtInput.Text = text;
            SetStatus("İstek durduruldu.");
        }
        catch (ChatException ex)
        {
            _session.RemoveLast();
            Append("\n[Hata] " + ex.Message + "\n\n", Color.Firebrick);
            _txtInput.Text = text; // mesaj kaybolmasın, tekrar gönderilebilsin
            SetStatus("Cevap alınamadı.");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            _txtInput.Focus();
        }
    }

    private void ClearHistory(bool askConfirmation)
    {
        if (_session.Messages.Count == 0 && _chat.TextLength > 0 && askConfirmation)
        {
            ShowWarning("Temizlenecek bir konuşma yok.");
            return;
        }

        if (askConfirmation && _session.Messages.Count > 0)
        {
            var answer = MessageBox.Show("Konuşma geçmişi silinsin mi? Bot önceki mesajları unutacak.",
                "Geçmişi temizle", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
        }

        _session.Clear();
        _chat.Clear();
        ShowInfo("Geçmiş temizlendi. Yeni bir konuşma başlayabilirsiniz.\n");
        SetStatus("Geçmiş temizlendi.");
    }

    // ---------- Model listesi ----------

    private async Task LoadModelsAsync()
    {
        try
        {
            SetStatus("Modeller alınıyor...");
            var models = await _service.GetModelsAsync();

            string previous = _cmbModel.Text;
            _cmbModel.Items.Clear();
            foreach (string m in models) _cmbModel.Items.Add(m);

            if (models.Count == 0)
            {
                SetStatus("Ollama çalışıyor ama yüklü model yok.");
                ShowInfo("Ollama çalışıyor ancak yüklü model bulunamadı. Komut satırında örneğin şunu çalıştırın:\n  ollama pull llama3.2:1b\nSonra \"Modelleri Yenile\"ye basın.\n\n", Color.Firebrick);
                return;
            }

            _cmbModel.Text = models.Contains(previous) ? previous : models[0];
            SetStatus($"{models.Count} model bulundu. Seçili: {_cmbModel.Text}");
        }
        catch (ChatException ex)
        {
            SetStatus("Ollama'ya bağlanılamadı.");
            ShowInfo("[Bağlantı hatası] " + ex.Message + "\n\n", Color.Firebrick);
        }
    }

    // ---------- Kaydet / yükle ----------

    private void SaveChat()
    {
        if (_session.Messages.Count == 0)
        {
            ShowWarning("Kaydedilecek bir konuşma yok.");
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Sohbeti kaydet",
            Filter = "JSON dosyası (*.json)|*.json",
            FileName = $"sohbet_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            ChatHistoryStore.Save(dialog.FileName, new ChatHistoryFile
            {
                SystemPrompt = _txtSystem.Text,
                Model = _cmbModel.Text,
                Messages = _session.Messages.ToList()
            });
            MessageBox.Show($"Sohbet kaydedildi:\n{dialog.FileName}", "Kaydedildi",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (ChatException ex)
        {
            ShowError(ex.Message);
        }
    }

    private void LoadChat()
    {
        if (_cts is not null) return;

        using var dialog = new OpenFileDialog { Title = "Sohbet yükle", Filter = "JSON dosyası (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var file = ChatHistoryStore.Load(dialog.FileName);

            _session.Replace(file.Messages);
            _txtSystem.Text = file.SystemPrompt;
            if (file.Model.Length > 0) _cmbModel.Text = file.Model;

            _chat.Clear();
            foreach (var m in file.Messages)
            {
                bool user = m.Role == ChatRoles.User;
                Append(user ? "Sen: " : "Bot: ", user ? Color.RoyalBlue : Color.SeaGreen, bold: true);
                Append(m.Content + "\n\n", Color.Black);
            }
            SetStatus($"Sohbet yüklendi ({file.Messages.Count} mesaj). Devam edebilirsiniz.");
        }
        catch (ChatException ex)
        {
            ShowError(ex.Message);
        }
    }

    // ---------- Yardımcılar ----------

    private void Append(string text, Color color, bool bold = false)
    {
        _chat.SelectionStart = _chat.TextLength;
        _chat.SelectionLength = 0;
        _chat.SelectionColor = color;
        _chat.SelectionFont = bold ? _bold : _regular;
        _chat.AppendText(text);
        _chat.SelectionColor = _chat.ForeColor;
        _chat.ScrollToCaret();
    }

    private void ShowInfo(string text, Color? color = null) => Append(text, color ?? Color.DimGray);

    private void SetBusy(bool busy)
    {
        _progress.Visible = busy;
        _btnSend.Visible = !busy;
        _btnStop.Visible = busy;
        _btnClear.Enabled = !busy;
        _btnSave.Enabled = !busy;
        _btnLoad.Enabled = !busy;
        _btnRefresh.Enabled = !busy;
        _cmbModel.Enabled = !busy;
        _txtSystem.Enabled = !busy;
    }

    private void SetStatus(string text) => _lblStatus.Text = text;

    private static void ShowError(string message) =>
        MessageBox.Show(message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);

    private static void ShowWarning(string message) =>
        MessageBox.Show(message, "Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel(); // süren istek varsa iptal et
        base.OnFormClosing(e);
    }
}
