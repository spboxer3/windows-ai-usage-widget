# AI 用量小工具（Windows 11 小工具看板 / Win+W）

按 **Win+W** 在 Windows 11 小工具看板裡查看 **Codex / Claude / Agy** 的模型剩餘用量。
真正的第三方 Widget Provider（C# + Windows App SDK + MSIX），不是獨立視窗程式。

## 內容

- **`widget/`** — 完整原始碼、建置／安裝腳本與說明（見 `widget/README.md`）
- **`build/widget-pkg/`** — 產出的 MSIX 安裝包與自簽憑證
- **`build/probe-console/`** — 抓取邏輯的單獨測試工具（連結 `widget/UsageClient.cs`）

## 快速開始

```powershell
cd widget
# 建置 + 簽章（免系統管理員）
powershell -ExecutionPolicy Bypass -File Build-Widget.ps1
# 首次安裝（系統管理員：信任自簽憑證 + 安裝）
powershell -ExecutionPolicy Bypass -File Install-Widget.ps1
```

安裝後：**Win+W** → ＋ 新增小工具 → 釘選 **Codex 用量 / Claude 用量 / Agy 用量**，在看板拖曳排序。

詳細架構、資料來源與已知技術細節（含 chatgpt.com TLS 指紋需用 curl.exe 繞過）見 `widget/README.md`。
