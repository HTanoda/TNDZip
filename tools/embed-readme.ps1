# Copyright (c) 2026 HIROKI TANODA (TND). MIT License.
# 開発機だけで走らせる。README.html の data-src が指す画像 (docs/readme/*.png) を、その隣の src / href に埋め込む。
# README.html 1 つだけで表示できるようにするため。docs/readme の画像を替えたら、走らせ直す。
# -Check: 書き換えずに、埋め込みが今の画像と同じかだけを確かめる (違えば終了コード 1)。
param([switch]$Check)
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$html = Join-Path $root 'README.html'
$utf8 = New-Object System.Text.UTF8Encoding $false
$old = [System.IO.File]::ReadAllText($html, $utf8)

$new = [regex]::Replace($old, 'data-src="(docs/readme/[^"]+\.png)" (src|href)="[^"]*"', {
        param($m)
        $file = $m.Groups[1].Value
        $data = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes((Join-Path $root $file)))
        'data-src="{0}" {1}="data:image/png;base64,{2}"' -f $file, $m.Groups[2].Value, $data
    })

$outside = [regex]::Match($new, '(?<!-)\b(?:src|href)="(?!data:|#|https?:)[^"]*"')
if ($outside.Success) {
    Write-Host "README.html に、埋め込まれていない参照があります: $($outside.Value)" -ForegroundColor Red
    exit 1
}
if ($new -ceq $old) {
    Write-Host 'README.html の画像は、docs/readme と同じです。'
}
elseif ($Check) {
    Write-Host 'README.html の画像が、docs/readme と違います。tools\embed-readme.ps1 を走らせてください。' -ForegroundColor Red
    exit 1
}
else {
    [System.IO.File]::WriteAllText($html, $new, $utf8)
    Write-Host 'README.html に画像を埋め込みました。'
}
exit 0
