# 建置 + 簽章 widget MSIX（不需系統管理員）。
# 首次安裝請接著以系統管理員執行 Install-Widget.ps1（信任憑證 + 安裝）。
# 用法： powershell -ExecutionPolicy Bypass -File Build-Widget.ps1

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$dotnet = "C:\Program Files\dotnet\dotnet.exe"
$subject = "CN=Roland Chien"  # 必須與 Package.appxmanifest Identity Publisher 一致

Write-Host "==> dotnet build (產生 MSIX)" -ForegroundColor Cyan
& $dotnet build -c Release -r win-x64 --nologo (Join-Path $root "AiUsageWidget.csproj")
if ($LASTEXITCODE -ne 0) { throw "build 失敗" }

$msix = Get-ChildItem (Join-Path $root "..\build\widget-pkg") -Recurse -Filter *.msix |
    Where-Object { $_.Name -like "AiUsageWidget_*_x64.msix" } |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host "    MSIX: $($msix.FullName)" -ForegroundColor DarkGray

Write-Host "==> 簽章" -ForegroundColor Cyan
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $subject } | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type Custom -Subject $subject -KeyUsage DigitalSignature `
        -FriendlyName "AI Usage Widget Cert" -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
    Export-Certificate -Cert $cert -FilePath (Join-Path $root "..\build\widget-pkg\AIUsageWidget.cer") -Force | Out-Null
}
$signtool = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } | Select-Object -First 1 -Expand FullName
& $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $msix.FullName
if ($LASTEXITCODE -ne 0) { throw "簽章失敗" }

Write-Host "`n完成。" -ForegroundColor Green
Write-Host "首次安裝：以系統管理員執行 Install-Widget.ps1" -ForegroundColor Yellow
Write-Host "已安裝過（憑證已信任）更新：先 bump Package.appxmanifest 的 Version，再執行：" -ForegroundColor Yellow
Write-Host "  Get-Process AiUsageWidget | Stop-Process -Force; Add-AppxPackage -Path '$($msix.FullName)' -ForceUpdateFromAnyVersion" -ForegroundColor DarkGray
