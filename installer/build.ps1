#Requires -Version 5.1
<#
    build.ps1

    TNDZip の配布物 (インストーラー) をビルドする:
      1. vendor\7zip\7z.exe の存在と、README.html に埋め込んだ画像が docs\readme と同じことを確かめる
      2. dotnet test (Release)。落ちたら止まる
      3. dotnet publish (Release, win-x64, self-contained) を dist\publish に出力
      4. 同梱確認: dist\publish に TndZip.exe と 7zip\7z.exe / 7z.dll があること
      5. ISCC (Inno Setup 7) でインストーラーを dist に出力

    開発機でのみ使う。本番機 (オフライン) では実行しない。
    実行: powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
#>

$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$PublishDir = Join-Path $RepoRoot "dist\publish"
$SevenZip = Join-Path $RepoRoot "vendor\7zip\7z.exe"
$SetupIss = Join-Path $PSScriptRoot "setup.iss"
$Iscc = "C:\Program Files\Inno Setup 7\ISCC.exe"

Set-Location -LiteralPath $RepoRoot

Write-Host "=== 1/5: vendor\7zip\7z.exe と README.html の確認 ===" -ForegroundColor Cyan
Get-Item -LiteralPath $SevenZip -ErrorAction Stop | Out-Null
& (Join-Path $RepoRoot "tools\embed-readme.ps1") -Check
if ($LASTEXITCODE -ne 0) {
    Write-Host "README.html の確認に失敗しました。中止します。" -ForegroundColor Red
    exit 1
}

Write-Host "=== 2/5: dotnet test ===" -ForegroundColor Cyan
dotnet test tests/TndZip.Core.Tests -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Host "テストが失敗しました (終了コード $LASTEXITCODE)。中止します。" -ForegroundColor Red
    exit 1
}

Write-Host "=== 3/5: dotnet publish ===" -ForegroundColor Cyan
if (Test-Path -LiteralPath $PublishDir) {
    Remove-Item -LiteralPath $PublishDir -Recurse -Force
}
dotnet publish src/TndZip.App -c Release -r win-x64 --self-contained true -o $PublishDir
if ($LASTEXITCODE -ne 0) {
    Write-Host "dotnet publish が失敗しました (終了コード $LASTEXITCODE)。中止します。" -ForegroundColor Red
    exit 1
}

Write-Host "=== 4/5: 同梱確認 ===" -ForegroundColor Cyan
$required = @("TndZip.exe", "7zip\7z.exe", "7zip\7z.dll",
    "licenses\TNDZip-License.txt", "licenses\THIRD-PARTY-NOTICES.txt", "licenses\LGPL-2.1.txt",
    "licenses\dotnet-LIBRARY-LICENSE.txt", "licenses\dotnet-THIRD-PARTY-NOTICES.txt", "licenses\CommunityToolkit.Mvvm-ThirdPartyNotices.txt",
    "README.html")
$missing = @()
foreach ($name in $required) {
    if (Test-Path -LiteralPath (Join-Path $PublishDir $name) -PathType Leaf) {
        Write-Host "  OK  $name"
    }
    else {
        Write-Host "  NG  $name" -ForegroundColor Red
        $missing += $name
    }
}
if ($missing.Count -gt 0) {
    Write-Host "dist\publish に必要なファイルがありません: $($missing -join ', ')。中止します。" -ForegroundColor Red
    exit 1
}

Write-Host "=== 5/5: ISCC ===" -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $Iscc -PathType Leaf)) {
    Write-Host "ISCC.exe が見つかりません: $Iscc" -ForegroundColor Red
    exit 1
}
& $Iscc $SetupIss
if ($LASTEXITCODE -ne 0) {
    Write-Host "ISCC が失敗しました (終了コード $LASTEXITCODE)。中止します。" -ForegroundColor Red
    exit 1
}

$out = Join-Path $RepoRoot "dist\tndzip-setup-0.1.7.exe"
$item = Get-Item -LiteralPath $out -ErrorAction Stop
Write-Host ("完了: {0} ({1:N0} bytes)" -f $item.FullName, $item.Length) -ForegroundColor Green
