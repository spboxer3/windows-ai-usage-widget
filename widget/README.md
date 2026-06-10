# AI 用量 — Windows 11 小工具看板版 (Win+W)

真正的 Windows 11 **第三方 Widget Provider**：按 **Win+W** 在小工具看板裡釘選 Codex / Claude / Agy 的用量小工具。
不是獨立視窗 exe，而是符合微軟規格的 MSIX 封裝 + Windows App SDK widget provider。

## 為什麼是這個架構

Win+W 的小工具看板是封閉宿主，第三方只能用：

- **MSIX 封裝 App** + **Windows App SDK** 的 `IWidgetProvider`（out-of-process COM server）
- UI 必須是 **Adaptive Card**（宿主渲染的 JSON，不能塞任意 HTML）
- **勾選與排序由看板原生提供** — 所以本專案把 Codex / Claude / Agy 各做成**獨立 widget**，你在看板「新增小工具」自由挑選、拖曳排序

## 三個 widget

| Widget | 內容 | 來源 |
|--------|------|------|
| Codex 用量 | 5h / 1w 剩餘% + 重置 | `~/.codex/auth.json` token → ChatGPT backend usage API |
| Claude 用量 | 5h / 7d 剩餘% + 重置 | `~/.claude/.credentials.json` token → Anthropic OAuth usage API |
| Agy 用量 | 各 model 剩餘% + 重置 | `~/.antigravity_tools` quota 快取（顯示更新時間） |

- **開啟即更新**：widget 變可見 (`Activate`) 時即時抓取並推送 Adaptive Card；卡片也有「重新整理」鈕。
- 進度條用方塊字元 `█░`（Adaptive Card 無原生進度條），顏色 >40% 綠 / 15–40% 橙 / ≤15% 紅。
- Agy 中尺寸顯示用最兇的前 4 個 model，放大成大尺寸顯示全部。

## 重要實作細節：用 curl.exe 發 HTTP

`chatgpt.com` 的邊緣防護會以 **TLS 指紋 (JA3/JA4)** 擋掉 .NET `HttpClient`（回 **403**），即使 header / UA / HTTP 版本與能成功的 Python、Go 完全一致也擋。
解法：改呼叫 **Windows 內建的 `C:\Windows\System32\curl.exe`**（Win10 1803+ 皆有）發 GET，curl 的指紋可正常通過。
封裝 app 已宣告 `runFullTrust`，可啟動外部程序。詳見 `UsageClient.cs` 的 `CurlGetAsync`。

## 建置與安裝

需求：.NET 8 SDK、Windows App SDK 1.6（NuGet 自動還原）、`Microsoft.Windows.SDK.BuildTools`（提供 signtool）。WebView2/WinAppRuntime 為執行期需求。

```powershell
# 1) 建置 + 簽章（免系統管理員）
powershell -ExecutionPolicy Bypass -File Build-Widget.ps1

# 2) 首次安裝（系統管理員：信任自簽憑證 + 安裝 MSIX）
#    右鍵以系統管理員開 PowerShell：
powershell -ExecutionPolicy Bypass -File Install-Widget.ps1
```

安裝後：**Win+W** → 右上 **＋ 新增小工具** → 找 **Codex 用量 / Claude 用量 / Agy 用量** → 點選釘選 → 拖曳排序。

### 更新（已安裝過、憑證已信任，免系統管理員）

1. 改 `Package.appxmanifest` 的 `Version`（遞增，例如 1.0.1.0 → 1.0.2.0）
2. `Build-Widget.ps1`
3. `Get-Process AiUsageWidget | Stop-Process -Force; Add-AppxPackage -Path <新msix> -ForceUpdateFromAnyVersion`

## 檔案

- `Program.cs` — COM server 註冊 (`CoRegisterClassObject`) + `--probe` 診斷模式
- `FactoryHelper.cs` — `IClassFactory` 把 WinRT provider 交回宿主
- `WidgetProvider.cs` — `IWidgetProvider` 生命週期（Create/Activate/Refresh…）
- `UsageClient.cs` — 三個來源的抓取（curl + JSON），**不依賴 WindowsAppSDK**，可被 `..\build\probe-console` 連結單獨測試
- `CardBuilder.cs` — UsageResult → Adaptive Card JSON
- `Package.appxmanifest` — COM server + widget provider 擴充 + 三個 widget 定義
- CLSID（三處必須一致）：`51646776-672E-450A-BA8B-A8B12470D805`
