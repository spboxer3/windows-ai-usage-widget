# AI 用量小工具 — 簽章並安裝 MSIX（Win+W 小工具看板）
# 需以「系統管理員」執行（匯入憑證到 LocalMachine 需要）。
# 用法： 右鍵以系統管理員開 PowerShell → powershell -ExecutionPolicy Bypass -File Install-Widget.ps1

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$pkgDir = Join-Path $root "..\build\widget-pkg"
$subject = "CN=Roland Chien"   # 必須與 Package.appxmanifest 的 Identity Publisher 完全一致

# 1) 找最新的 .msix
$msix = Get-ChildItem -Path $pkgDir -Recurse -Filter *.msix -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $msix) { throw "找不到 MSIX，請先執行 build（dotnet build ... /p:GenerateAppxPackageOnBuild=true）" }
Write-Host "MSIX: $($msix.FullName)" -ForegroundColor Cyan

# 2) 取得或建立自簽程式碼簽章憑證（CurrentUser\My）
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $subject } | Select-Object -First 1
if (-not $cert) {
    Write-Host "建立自簽憑證 $subject" -ForegroundColor Cyan
    $cert = New-SelfSignedCertificate -Type Custom -Subject $subject `
        -KeyUsage DigitalSignature -FriendlyName "AI Usage Widget Cert" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
}
$thumb = $cert.Thumbprint
Write-Host "憑證 Thumbprint: $thumb" -ForegroundColor Cyan

# 3) 匯出公鑰並信任（LocalMachine\TrustedPeople + Root）— 讓 MSIX 簽章受信任
$cer = Join-Path $root "AIUsageWidget.cer"
Export-Certificate -Cert $cert -FilePath $cer -Force | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation Cert:\LocalMachine\Root | Out-Null

# 4) 用 signtool 以store 內憑證簽章 MSIX
$signtool = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } | Select-Object -First 1 -Expand FullName
if (-not $signtool) { throw "找不到 signtool.exe（Microsoft.Windows.SDK.BuildTools NuGet）" }
& $signtool sign /fd SHA256 /sha1 $thumb $msix.FullName
if ($LASTEXITCODE -ne 0) { throw "signtool 簽章失敗" }

# 5) 安裝（先關掉執行中的 provider 與 Widgets 宿主，避免檔案鎖定）
Get-Process AiUsageWidget -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Stop-Process -Name "Widgets","WidgetService" -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 1
Add-AppxPackage -Path $msix.FullName -ForceUpdateFromAnyVersion
Write-Host "`n安裝完成。請按 Win+W 開啟小工具看板 → 右上『新增小工具』→ 找 Codex／Claude／Agy 用量。" -ForegroundColor Green
