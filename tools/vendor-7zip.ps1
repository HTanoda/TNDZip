param(
    [string]$Source = 'C:\Program Files\7-Zip'
)

$ErrorActionPreference = 'Stop'

# Dev-machine only: copy the installed 7-Zip into vendor/7zip. Not shipped, no downloads.
Get-Item -LiteralPath $Source -ErrorAction Stop | Out-Null

$dest = Join-Path (Split-Path -Parent $PSScriptRoot) 'vendor\7zip'
New-Item -ItemType Directory -Force -Path $dest | Out-Null

$files = '7z.exe', '7z.dll', 'License.txt'
foreach ($f in $files) {
    $src = Join-Path $Source $f
    Get-Item -LiteralPath $src -ErrorAction Stop | Out-Null
    Copy-Item -LiteralPath $src -Destination (Join-Path $dest $f) -Force
}

$version = (Get-Item -LiteralPath (Join-Path $dest '7z.exe')).VersionInfo.ProductVersion
$lines = @("7-Zip $version")
foreach ($f in $files) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $dest $f) -Algorithm SHA256).Hash
    $lines += "$f SHA-256 $hash"
}
[System.IO.File]::WriteAllText((Join-Path $dest 'VERSION.txt'), (($lines -join "`r`n") + "`r`n"), (New-Object System.Text.UTF8Encoding $false))
Write-Host ($lines -join "`n")
