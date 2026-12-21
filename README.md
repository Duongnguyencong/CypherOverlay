# CypherOverlay (.NET 8 WPF)

Ứng dụng AI overlay cá nhân trên **Windows 10 (2004+) / Windows 11 x64** được xây dựng theo kiến trúc 3 khối tách biệt:

1. **Overlay Win32/WPF** (`WS_EX_TOPMOST | WS_EX_TOOLWINDOW`, tùy chọn `WS_EX_NOACTIVATE` và cờ `WDA_EXCLUDEFROMCAPTURE = 0x11` áp dụng cho chính cửa sổ overlay của bạn).
2. **Capture + Local OCR** (chụp vùng đa màn hình, hỗ trợ DPI scaling, nén JPEG tùy chỉnh chất lượng, OCR ngoại tuyến bằng `Windows.Media.Ocr` WinRT).
3. **BYOK LLM Client** (chuẩn OpenAI-compatible: OpenAI, OpenRouter, Groq, Gemini OpenAI endpoint, Ollama, LM Studio… hỗ trợ SSE streaming & Vision base64 JPEG).

Ngoài ra có sẵn:
- Mã hóa API Key cục bộ bằng **Windows DPAPI** (`ProtectedData.Protect`, `CurrentUser`).
- Lưu lịch sử phiên chat dạng JSON tại `%LocalAppData%\CypherOverlay\sessions\`.
- **Auto-type (`SendInput`)** theo Unicode với độ trễ tùy chỉnh và dừng khẩn cấp bằng phím **ESC**.
- System Tray Icon (khay hệ thống).

> Lưu ý: Cờ `WDA_EXCLUDEFROMCAPTURE` chỉ áp dụng cho chính cửa sổ overlay của ứng dụng này, không can thiệp vào trình duyệt hay phần mềm bên thứ ba.

## Phím tắt toàn cục

| Phím tắt | Chức năng |
|---|---|
| `Alt + Shift + O` | Ẩn / Hiện overlay |
| `Alt + Shift + S` | Chụp vùng màn hình & chạy OCR cục bộ |
| `Alt + Shift + C` | Bật / Tắt `WDA_EXCLUDEFROMCAPTURE` (`0x11`) |
| `Alt + Shift + T` | Tự gõ câu trả lời AI cuối bằng `SendInput` |
| `ESC` | Dừng khẩn cấp khi đang tự gõ / hủy chọn vùng chụp |

## Cấu trúc dự án

```text
CypherOverlay/
├── CypherOverlay.csproj
├── CypherOverlay.sln
├── app.manifest
├── App.xaml / App.xaml.cs
├── Native/
│   └── Win32Interop.cs         # P/Invoke: WDA 0x11, RegisterHotKey, SendInput, GetAsyncKeyState
├── Models/
│   ├── AppSettings.cs
│   └── ChatModels.cs
├── Services/
│   ├── DpapiService.cs         # ProtectedData DPAPI
│   ├── SettingsService.cs      # %LocalAppData%\CypherOverlay\settings.json
│   ├── HistoryService.cs       # %LocalAppData%\CypherOverlay\sessions\*.json
│   ├── ScreenCaptureService.cs # CopyFromScreen + JPEG Encoder.Quality
│   ├── OcrService.cs           # Windows.Media.Ocr (WinRT)
│   ├── LlmClientService.cs     # OpenAI-compatible SSE streaming + Vision
│   └── AutoTypeService.cs      # SendInput Unicode + ESC stop
├── Views/
│   ├── CaptureOverlayWindow.xaml(.cs)
│   └── MainWindow.xaml(.cs)
├── build.ps1
└── .github/workflows/build.yml
```

## Cách build trên Windows

Yêu cầu: **.NET 8 SDK** trên Windows 10 (2004+) hoặc Windows 11.

```powershell
# Build bản nhẹ (cần .NET 8 Desktop Runtime trên máy chạy)
.\build.ps1

# Hoặc build 1 file .exe tự chạy (self-contained, không cần cài runtime)
.\build.ps1 -SelfContained
```

Hoặc chạy trực tiếp trong Visual Studio / terminal:

```powershell
dotnet run
```

Nếu không có máy Windows để build cục bộ, đẩy thư mục lên GitHub — workflow `.github/workflows/build.yml` sẽ tự build `CypherOverlay.exe` trên runner `windows-latest` và xuất artifact.

## Cấu hình BYOK mẫu

Mở biểu tượng `⚙` trên thanh tiêu đề:

- **OpenAI**: Base URL `https://api.openai.com/v1`, Model `gpt-4o-mini`
- **OpenRouter**: Base URL `https://openrouter.ai/api/v1`, Model `google/gemini-2.0-flash-001`
- **Groq**: Base URL `https://api.groq.com/openai/v1`, Model `llama-3.3-70b-versatile`
- **Google Gemini (OpenAI-compat)**: Base URL `https://generativelanguage.googleapis.com/v1beta/openai`, Model `gemini-2.0-flash`
- **Ollama (local, không cần API key)**: Base URL `http://localhost:11434/v1`, Model `qwen2.5:7b`

## Lưu ý về OCR cục bộ

`Windows.Media.Ocr` dùng gói ngôn ngữ OCR cài sẵn trên Windows. Nếu muốn OCR tiếng Anh/tiếng Việt tốt hơn, vào **Windows Settings → Time & Language → Language & region** và đảm bảo đã cài gói ngôn ngữ tương ứng.
# CypherOverlay
# CypherOverlay
# CypherOverlay
# CypherOverlay
