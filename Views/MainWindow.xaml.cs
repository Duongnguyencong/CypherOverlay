using System.Collections.ObjectModel;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CypherOverlay.Models;
using CypherOverlay.Native;
using CypherOverlay.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfClipboard = System.Windows.Clipboard;
using WpfColor = System.Windows.Media.Color;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace CypherOverlay.Views;

public sealed class MessageBubbleViewModel
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;

    public string RoleLabel => Role == "assistant" ? "AI" : "Bạn";
    public string TimeLabel => Timestamp.ToString("HH:mm");
    public WpfHorizontalAlignment Alignment => Role == "assistant"
        ? WpfHorizontalAlignment.Left
        : WpfHorizontalAlignment.Right;

    public WpfBrush BubbleBackground => new SolidColorBrush(Role == "assistant"
        ? WpfColor.FromArgb(0xEE, 0x1D, 0x22, 0x33)
        : WpfColor.FromArgb(0xEE, 0x26, 0x3A, 0x61));

    public WpfBrush BubbleBorder => new SolidColorBrush(Role == "assistant"
        ? WpfColor.FromArgb(0x33, 0xFF, 0xFF, 0xFF)
        : WpfColor.FromArgb(0x66, 0x5C, 0x8D, 0xF6));

    public WpfBrush RoleColor => new SolidColorBrush(Role == "assistant"
        ? WpfColor.FromRgb(0x3A, 0xD2, 0x9F)
        : WpfColor.FromRgb(0x8A, 0xB4, 0xF8));
}

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly LlmClientService _llmClient;
    private readonly ObservableCollection<MessageBubbleViewModel> _messageBubbles = [];

    private AppSettings _settings;
    private ChatSession _currentSession = new();
    private ScreenCaptureService.CaptureResult? _pendingCapture;
    private HwndSource? _hwndSource;
    private nint _hwnd;
    private NotifyIcon? _trayIcon;
    private CancellationTokenSource? _llmCts;
    private CancellationTokenSource? _autoTypeCts;
    private bool _isStreaming;
    private bool _isInitializingUi = true;

    public MainWindow()
    {
        InitializeComponent();

        _settingsService = new SettingsService();
        _historyService = new HistoryService(_settingsService.AppDataDirectory);
        _llmClient = new LlmClientService();
        _settings = _settingsService.Load();

        MessagesItems.ItemsSource = _messageBubbles;

        // Place near top-right corner of primary screen
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Top + 28;

        LoadSettingsIntoUi();
        SetupTrayIcon();
        SourceInitialized += OnSourceInitialized;
        Closed += OnWindowClosed;

        _isInitializingUi = false;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        Win32Interop.ApplyOverlayWindowStyles(_hwnd, _settings.NoActivateMode, _settings.ExcludeFromCapture);
        ApplyCaptureExclusion(_settings.ExcludeFromCapture);
        RegisterGlobalHotkeys();
    }

    private void RegisterGlobalHotkeys()
    {
        uint mods = Win32Interop.MOD_ALT | Win32Interop.MOD_SHIFT | Win32Interop.MOD_NOREPEAT;
        Win32Interop.RegisterHotKey(_hwnd, Win32Interop.HOTKEY_TOGGLE_OVERLAY, mods, 'O');
        Win32Interop.RegisterHotKey(_hwnd, Win32Interop.HOTKEY_CAPTURE_REGION, mods, 'S');
        Win32Interop.RegisterHotKey(_hwnd, Win32Interop.HOTKEY_TOGGLE_STEALTH, mods, 'C');
        Win32Interop.RegisterHotKey(_hwnd, Win32Interop.HOTKEY_AUTOTYPE_LAST, mods, 'T');
    }

    private void UnregisterGlobalHotkeys()
    {
        if (_hwnd == nint.Zero) return;
        Win32Interop.UnregisterHotKey(_hwnd, Win32Interop.HOTKEY_TOGGLE_OVERLAY);
        Win32Interop.UnregisterHotKey(_hwnd, Win32Interop.HOTKEY_CAPTURE_REGION);
        Win32Interop.UnregisterHotKey(_hwnd, Win32Interop.HOTKEY_TOGGLE_STEALTH);
        Win32Interop.UnregisterHotKey(_hwnd, Win32Interop.HOTKEY_AUTOTYPE_LAST);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case Win32Interop.HOTKEY_TOGGLE_OVERLAY:
                    ToggleOverlayVisibility();
                    handled = true;
                    break;
                case Win32Interop.HOTKEY_CAPTURE_REGION:
                    Dispatcher.InvokeAsync(CaptureAndOcrAsync);
                    handled = true;
                    break;
                case Win32Interop.HOTKEY_TOGGLE_STEALTH:
                    ToggleCaptureExclusion();
                    handled = true;
                    break;
                case Win32Interop.HOTKEY_AUTOTYPE_LAST:
                    Dispatcher.InvokeAsync(AutoTypeLastAssistantMessageAsync);
                    handled = true;
                    break;
            }
        }
        else if (msg == Win32Interop.WM_MOUSEACTIVATE && _settings.NoActivateMode)
        {
            handled = true;
            return Win32Interop.MA_NOACTIVATE;
        }
        else if (msg is Win32Interop.WM_DPICHANGED or Win32Interop.WM_DISPLAYCHANGE)
        {
            // Re-apply display affinity after DPI or monitor topology changes
            Win32Interop.SetWindowDisplayAffinity(
                _hwnd,
                _settings.ExcludeFromCapture ? Win32Interop.WDA_EXCLUDEFROMCAPTURE : Win32Interop.WDA_NONE);
        }

        return nint.Zero;
    }

    private void ToggleOverlayVisibility()
    {
        if (IsVisible)
        {
            Hide();
        }
        else
        {
            Show();
            if (!_settings.NoActivateMode)
            {
                Activate();
                PromptBox.Focus();
            }
            else
            {
                Win32Interop.ShowWindow(_hwnd, Win32Interop.SW_SHOWNOACTIVATE);
            }
        }
    }

    private void ApplyCaptureExclusion(bool exclude)
    {
        _settings.ExcludeFromCapture = exclude;
        if (_hwnd != nint.Zero)
        {
            bool ok = Win32Interop.SetWindowDisplayAffinity(
                _hwnd,
                exclude ? Win32Interop.WDA_EXCLUDEFROMCAPTURE : Win32Interop.WDA_NONE);
            if (!ok)
            {
                SetStatus("Không đặt được WDA_EXCLUDEFROMCAPTURE (cần Windows 10 2004+ / 11).");
            }
        }

        StealthDot.Fill = new SolidColorBrush(exclude
            ? WpfColor.FromRgb(0x3A, 0xD2, 0x9F)
            : WpfColor.FromRgb(0xF6, 0xB8, 0x5C));
        StealthBtn.ToolTip = exclude
            ? "WDA_EXCLUDEFROMCAPTURE (0x11): ĐANG BẬT (Alt+Shift+C)"
            : "WDA_EXCLUDEFROMCAPTURE (0x11): ĐANG TẮT (Alt+Shift+C)";
    }

    private void ToggleCaptureExclusion()
    {
        ApplyCaptureExclusion(!_settings.ExcludeFromCapture);
        _settingsService.Save(_settings);
        SetStatus(_settings.ExcludeFromCapture
            ? "Đã BẬT ẩn khỏi capture (WDA_EXCLUDEFROMCAPTURE = 0x11)."
            : "Đã TẮT ẩn khỏi capture (cửa sổ hiển thị bình thường).");
    }

    private async Task CaptureAndOcrAsync()
    {
        bool wasVisible = IsVisible;
        if (wasVisible)
            Hide();

        await Task.Delay(120); // Let window disappear cleanly before screenshot

        var picker = new CaptureOverlayWindow();
        bool? picked = picker.ShowDialog();

        if (picked == true && picker.SelectedScreenRegion is Rectangle region)
        {
            try
            {
                var capture = ScreenCaptureService.CaptureRegion(region, _settings.JpegQuality);
                _pendingCapture = capture;

                AttachmentThumb.Source = capture.Preview;
                AttachmentInfo.Text = $"Ảnh JPEG: {capture.Width}×{capture.Height} px ({capture.JpegBytes.Length / 1024.0:F1} KB)";
                OcrInfo.Text = "Đang chạy OCR cục bộ (Windows.Media.Ocr)...";
                AttachmentBar.Visibility = Visibility.Visible;

                Show();
                SetStatus("Đang nhận diện văn bản cục bộ...");

                var ocr = await OcrService.RecognizeFromImageBytesAsync(capture.JpegBytes, _settings.OcrLanguageTag);
                if (ocr.Success)
                {
                    OcrInfo.Text = string.IsNullOrWhiteSpace(ocr.Text)
                        ? $"OCR ({ocr.LanguageUsed}): Không thấy văn bản."
                        : $"OCR ({ocr.LanguageUsed}): {ocr.Text.Length} ký tự.";

                    if (!string.IsNullOrWhiteSpace(ocr.Text))
                    {
                        PromptBox.Text = string.IsNullOrWhiteSpace(PromptBox.Text)
                            ? ocr.Text
                            : $"{PromptBox.Text.TrimEnd()}{Environment.NewLine}{ocr.Text}";
                        PromptBox.CaretIndex = PromptBox.Text.Length;
                    }
                    SetStatus("Chụp & OCR hoàn tất. Nhấn Enter để gửi.");
                }
                else
                {
                    OcrInfo.Text = ocr.ErrorMessage ?? "OCR thất bại.";
                    SetStatus(ocr.ErrorMessage ?? "OCR thất bại.");
                }
            }
            catch (Exception ex)
            {
                Show();
                SetStatus($"Lỗi chụp màn hình: {ex.Message}");
            }
        }
        else if (wasVisible)
        {
            Show();
            SetStatus("Đã hủy chụp vùng.");
        }
    }

    private async Task SendPromptAsync()
    {
        if (_isStreaming)
        {
            _llmCts?.Cancel();
            return;
        }

        string userText = PromptBox.Text.Trim();
        if (string.IsNullOrEmpty(userText) && _pendingCapture is null)
            return;

        string apiKey = SettingsService.GetDecryptedApiKey(_settings);
        bool isLocalEndpoint = _settings.BaseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase)
                            || _settings.BaseUrl.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(apiKey) && !isLocalEndpoint)
        {
            SettingsPanel.Visibility = Visibility.Visible;
            SetStatus("Chưa có API key. Hãy nhập trong mục Cài đặt (⚙).");
            return;
        }

        bool attachImage = _pendingCapture is not null && (_settings.SendImageWithOcr || string.IsNullOrEmpty(userText));
        var userMessage = new ChatMessageItem
        {
            Role = "user",
            Content = string.IsNullOrEmpty(userText) ? "Hãy phân tích ảnh chụp màn hình này." : userText,
            HasImage = attachImage,
            ImageBase64Jpeg = attachImage ? _pendingCapture?.Base64Jpeg : null,
            Timestamp = DateTime.Now
        };

        _currentSession.Messages.Add(userMessage);
        _messageBubbles.Add(new MessageBubbleViewModel
        {
            Role = "user",
            Content = userMessage.Content + (attachImage ? "\n[Đã đính kèm ảnh JPEG]" : string.Empty),
            Timestamp = userMessage.Timestamp
        });

        PromptBox.Clear();
        ClearPendingCapture();

        var assistantMessage = new ChatMessageItem
        {
            Role = "assistant",
            Content = string.Empty,
            Timestamp = DateTime.Now
        };
        var assistantBubble = new MessageBubbleViewModel
        {
            Role = "assistant",
            Content = "…",
            Timestamp = assistantMessage.Timestamp
        };

        _currentSession.Messages.Add(assistantMessage);
        _messageBubbles.Add(assistantBubble);
        ScrollToBottom();

        _isStreaming = true;
        SendBtn.Content = "Dừng";
        _llmCts = new CancellationTokenSource();
        SetStatus($"Đang gọi {_settings.Model}...");

        try
        {
            string fullReply = await _llmClient.StreamChatCompletionAsync(
                _settings,
                apiKey,
                _currentSession.Messages.Take(_currentSession.Messages.Count - 1).ToList(),
                delta =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (assistantBubble.Content == "…")
                            assistantBubble.Content = string.Empty;

                        assistantBubble.Content += delta;
                        assistantMessage.Content = assistantBubble.Content;
                        RefreshLastBubble(assistantBubble);
                        ScrollToBottom();
                    });
                },
                _llmCts.Token);

            assistantMessage.Content = fullReply;
            if (string.IsNullOrWhiteSpace(fullReply))
            {
                assistantBubble.Content = "(Không có nội dung trả về)";
                RefreshLastBubble(assistantBubble);
            }

            _historyService.SaveSession(_currentSession);
            SetStatus($"Hoàn tất · {_currentSession.Messages.Count} tin trong phiên.");
        }
        catch (OperationCanceledException)
        {
            assistantMessage.Content = assistantBubble.Content;
            SetStatus("Đã dừng phản hồi.");
        }
        catch (Exception ex)
        {
            assistantBubble.Content = $"[Lỗi] {ex.Message}";
            assistantMessage.Content = assistantBubble.Content;
            RefreshLastBubble(assistantBubble);
            SetStatus($"Lỗi API: {ex.Message}");
        }
        finally
        {
            _isStreaming = false;
            SendBtn.Content = "Gửi";
            _llmCts?.Dispose();
            _llmCts = null;
        }
    }

    private void RefreshLastBubble(MessageBubbleViewModel bubble)
    {
        int idx = _messageBubbles.IndexOf(bubble);
        if (idx >= 0)
        {
            _messageBubbles[idx] = new MessageBubbleViewModel
            {
                Role = bubble.Role,
                Content = bubble.Content,
                Timestamp = bubble.Timestamp
            };
        }
    }

    private async Task AutoTypeLastAssistantMessageAsync()
    {
        if (_autoTypeCts is not null)
        {
            _autoTypeCts.Cancel();
            return;
        }

        string? lastReply = _currentSession.Messages
            .LastOrDefault(m => m.Role == "assistant")?.Content;

        if (string.IsNullOrWhiteSpace(lastReply))
        {
            SetStatus("Chưa có câu trả lời AI để tự gõ.");
            return;
        }

        _autoTypeCts = new CancellationTokenSource();
        SetStatus("Đang tự gõ (SendInput)... Nhấn ESC để dừng khẩn cấp!");

        try
        {
            var result = await AutoTypeService.TypeTextAsync(
                lastReply,
                _settings.AutoTypeDelayMs,
                _autoTypeCts.Token);

            SetStatus(result.StoppedByEscape
                ? $"Đã dừng tự gõ bằng ESC ({result.CharactersSent} ký tự)."
                : result.StoppedByFocusChange
                    ? $"Đã dừng tự gõ vì cửa sổ đích đổi focus ({result.CharactersSent} ký tự)."
                    : $"Tự gõ hoàn tất ({result.CharactersSent} ký tự).");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Đã hủy tự gõ.");
        }
        finally
        {
            _autoTypeCts?.Dispose();
            _autoTypeCts = null;
        }
    }

    private void LoadSettingsIntoUi()
    {
        BaseUrlBox.Text = _settings.BaseUrl;
        ModelBox.Text = _settings.Model;
        ModelBadge.Text = _settings.Model;
        ApiKeyBox.Password = SettingsService.GetDecryptedApiKey(_settings);
        SystemPromptBox.Text = _settings.SystemPrompt;
        AutoTypeDelaySlider.Value = _settings.AutoTypeDelayMs;
        JpegQualitySlider.Value = _settings.JpegQuality;
        OpacitySlider.Value = _settings.WindowOpacity;
        Opacity = _settings.WindowOpacity;
        SendImageCheck.IsChecked = _settings.SendImageWithOcr;
        NoActivateCheck.IsChecked = _settings.NoActivateMode;

        DelayLabel.Text = $"Auto-type delay: {_settings.AutoTypeDelayMs} ms";
        JpegLabel.Text = $"JPEG Quality: {_settings.JpegQuality}";
        OpacityLabel.Text = $"Độ mờ: {(int)(_settings.WindowOpacity * 100)}%";

        OcrLangCombo.Items.Clear();
        OcrLangCombo.Items.Add("(Tự động theo Windows)");
        try
        {
            foreach (string tag in OcrService.GetAvailableLanguageTags())
                OcrLangCombo.Items.Add(tag);
        }
        catch
        {
            // Ignore on systems without OCR language query support
        }

        if (!string.IsNullOrWhiteSpace(_settings.OcrLanguageTag) && OcrLangCombo.Items.Contains(_settings.OcrLanguageTag))
            OcrLangCombo.SelectedItem = _settings.OcrLanguageTag;
        else
            OcrLangCombo.SelectedIndex = 0;
    }

    private void SetupTrayIcon()
    {
        _trayIcon = new NotifyIcon
        {
            Text = "CypherOverlay (Alt+Shift+O để ẩn/hiện)",
            Icon = SystemIcons.Application,
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Hiện / Ẩn (Alt+Shift+O)", null, (_, _) => Dispatcher.Invoke(ToggleOverlayVisibility));
        menu.Items.Add("Chụp vùng & OCR (Alt+Shift+S)", null, (_, _) => Dispatcher.InvokeAsync(CaptureAndOcrAsync));
        menu.Items.Add("Bật/tắt WDA 0x11 (Alt+Shift+C)", null, (_, _) => Dispatcher.Invoke(ToggleCaptureExclusion));
        menu.Items.Add("Phiên chat mới", null, (_, _) => Dispatcher.Invoke(StartNewSession));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Thoát", null, (_, _) => Dispatcher.Invoke(() => System.Windows.Application.Current.Shutdown()));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ToggleOverlayVisibility);
    }

    private void StartNewSession()
    {
        _currentSession = new ChatSession();
        _messageBubbles.Clear();
        ClearPendingCapture();
        SetStatus("Đã tạo phiên mới.");
    }

    private void ClearPendingCapture()
    {
        _pendingCapture = null;
        AttachmentThumb.Source = null;
        AttachmentBar.Visibility = Visibility.Collapsed;
    }

    private void ScrollToBottom() => ChatScroll.ScrollToEnd();
    private void SetStatus(string text) => StatusText.Text = text;

    private void RefreshHistoryList()
    {
        HistoryList.ItemsSource = _historyService.ListSessions();
    }

    // Event Handlers
    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private async void CaptureBtn_Click(object sender, RoutedEventArgs e) => await CaptureAndOcrAsync();
    private void StealthBtn_Click(object sender, RoutedEventArgs e) => ToggleCaptureExclusion();
    private void HideBtn_Click(object sender, RoutedEventArgs e) => Hide();
    private void ClearAttachmentBtn_Click(object sender, RoutedEventArgs e) => ClearPendingCapture();
    private void NewSessionBtn_Click(object sender, RoutedEventArgs e) => StartNewSession();

    private void SettingsToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool opening = SettingsPanel.Visibility != Visibility.Visible;
        SettingsPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
        if (opening)
            HistoryPanel.Visibility = Visibility.Collapsed;
    }

    private void HistoryToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool opening = HistoryPanel.Visibility != Visibility.Visible;
        HistoryPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
        if (opening)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            RefreshHistoryList();
        }
    }

    private void SaveSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BaseUrl = BaseUrlBox.Text.Trim();
        _settings.Model = ModelBox.Text.Trim();
        _settings.SystemPrompt = SystemPromptBox.Text.Trim();
        _settings.AutoTypeDelayMs = (int)AutoTypeDelaySlider.Value;
        _settings.JpegQuality = (long)JpegQualitySlider.Value;
        _settings.WindowOpacity = OpacitySlider.Value;
        _settings.SendImageWithOcr = SendImageCheck.IsChecked == true;
        _settings.NoActivateMode = NoActivateCheck.IsChecked == true;
        _settings.OcrLanguageTag = OcrLangCombo.SelectedIndex > 0
            ? (OcrLangCombo.SelectedItem?.ToString() ?? string.Empty)
            : string.Empty;

        SettingsService.SetPlainApiKey(_settings, ApiKeyBox.Password);
        _settingsService.Save(_settings);

        ModelBadge.Text = _settings.Model;
        Opacity = _settings.WindowOpacity;
        if (_hwnd != nint.Zero)
            Win32Interop.SetNoActivateStyle(_hwnd, _settings.NoActivateMode);

        SettingsPanel.Visibility = Visibility.Collapsed;
        SetStatus("Đã lưu cài đặt (API key mã hóa DPAPI).");
    }

    private void DeleteSessionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is ChatSessionSummary summary)
        {
            _historyService.DeleteSession(summary.Id);
            if (_currentSession.Id == summary.Id)
                StartNewSession();
            RefreshHistoryList();
            SetStatus("Đã xóa phiên đã chọn.");
        }
    }

    private void HistoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HistoryList.SelectedItem is not ChatSessionSummary summary)
            return;

        var loaded = _historyService.LoadSession(summary.Id);
        if (loaded is null)
            return;

        _currentSession = loaded;
        _messageBubbles.Clear();
        foreach (var msg in loaded.Messages)
        {
            _messageBubbles.Add(new MessageBubbleViewModel
            {
                Role = msg.Role,
                Content = msg.Content,
                Timestamp = msg.Timestamp
            });
        }
        HistoryPanel.Visibility = Visibility.Collapsed;
        ScrollToBottom();
        SetStatus($"Đã mở phiên: {loaded.Title}");
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e) => await SendPromptAsync();

    private async void PromptBox_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            await SendPromptAsync();
        }
    }

    private void CopyLastBtn_Click(object sender, RoutedEventArgs e)
    {
        string? lastReply = _currentSession.Messages
            .LastOrDefault(m => m.Role == "assistant")?.Content;

        if (!string.IsNullOrEmpty(lastReply))
        {
            WpfClipboard.SetText(lastReply);
            SetStatus("Đã sao chép câu trả lời cuối vào clipboard.");
        }
        else
        {
            SetStatus("Chưa có câu trả lời để sao chép.");
        }
    }

    private async void AutoTypeLastBtn_Click(object sender, RoutedEventArgs e) =>
        await AutoTypeLastAssistantMessageAsync();

    private void AutoTypeDelaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializingUi || DelayLabel is null) return;
        DelayLabel.Text = $"Auto-type delay: {(int)e.NewValue} ms";
    }

    private void JpegQualitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializingUi || JpegLabel is null) return;
        JpegLabel.Text = $"JPEG Quality: {(int)e.NewValue}";
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializingUi || OpacityLabel is null) return;
        OpacityLabel.Text = $"Độ mờ: {(int)(e.NewValue * 100)}%";
        Opacity = e.NewValue;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _llmCts?.Cancel();
        _autoTypeCts?.Cancel();
        UnregisterGlobalHotkeys();
        _hwndSource?.RemoveHook(WndProc);
        _llmClient.Dispose();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
    }
}
