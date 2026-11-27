; -- setup.iss --
; TNDZip インストーラー (Inno Setup 7)
;
; AppId は 2026-11-24 に 1 回だけ生成した GUID で固定。以後変更しない。
; 変更すると旧版が孤立して二重インストールになる。
;
; 確定方針 (再提案しないこと。詳細は inno-setup-packaging スキル参照):
;   - インストーラー本体 (EXE) は既定の 32-bit のまま (SetupArchitecture は設定しない)。
;   - Inno Setup の商用ライセンスは購入しない。
;
; ビルド: powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
;   (テスト → publish → 同梱確認 → ISCC を一括で行う)

#define MyAppName       "TNDZip"
#define MyAppSlug       "tndzip"
#define MyAppVersion    "0.1.4"
#define MyAppPublisher  "HIROKI TANODA (TND)"
#define MyAppCopyright  "Copyright (c) 2026 HIROKI TANODA (TND)"
#define MyAppExeName    "TndZip.exe"

[Setup]
; 以後変更しない。{{ は Inno Setup で波括弧 1 個を表す (実値は {C5B4C2CC-D725-4869-8A19-EDF68C3A3952})。
AppId={{C5B4C2CC-D725-4869-8A19-EDF68C3A3952}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppCopyright={#MyAppCopyright}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename={#MyAppSlug}-setup-{#MyAppVersion}
SetupIconFile=..\src\TndZip.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
; 右クリックのメニューをレジストリに登録するので、入れた後・消した後に Explorer へ知らせる。
ChangesAssociations=yes
Compression=lzma2
SolidCompression=yes
; x64 (および x64 互換の Arm64) Windows のみ。インストーラー本体は 32-bit のまま。
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
WizardStyle=modern
; 同梱している Microsoft の部品の条項は、利用者の同意を求めている。インストールの前に、条件を見せて同意を取る。
LicenseFile=license-agreement.txt

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成"; GroupDescription: "追加アイコン:"; Flags: unchecked

[Files]
; dotnet publish (Release, win-x64, self-contained) の出力一式。7zip\7z.exe と 7z.dll もここに入っている。
; 同梱漏れは build.ps1 が ISCC の前に確かめる。
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
; アプリの「ライセンスを開く」が最初に見る場所。
Source: "..\vendor\7zip\License.txt"; DestDir: "{app}\licenses"; DestName: "7-Zip-License.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

; 右クリックのメニュー (設計書 9.1 節)。根は HKA (PrivilegesRequired=lowest では HKCU)。
; uninsdeletekey は、TNDZip が作った鍵 (shell\TNDZip.*) だけに付ける。
; *、Directory、SystemFileAssociations\<拡張子> などの親の鍵には付けない (ほかのアプリの登録を消さないため)。
[Registry]
; --- 圧縮: すべてのファイルとフォルダー ---
Root: HKA; Subkey: "Software\Classes\*\shell\TNDZip.Create"; ValueType: string; ValueName: ""; ValueData: "TNDZip: パスワード付きで圧縮..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\*\shell\TNDZip.Create"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\*\shell\TNDZip.Create"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\*\shell\TNDZip.Create\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" create ""%1"""
Root: HKA; Subkey: "Software\Classes\Directory\shell\TNDZip.Create"; ValueType: string; ValueName: ""; ValueData: "TNDZip: パスワード付きで圧縮..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Directory\shell\TNDZip.Create"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\Directory\shell\TNDZip.Create"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\Directory\shell\TNDZip.Create\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" create ""%1"""

; --- 展開: .zip ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .7z ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .rar ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .tar ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .gz ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .tgz ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .bz2 ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .xz ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .lzh ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.lzh\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""

; --- 展開: .cab ---
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.Extract"; ValueType: string; ValueName: ""; ValueData: "TNDZip: フォルダーを作って展開"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.Extract"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.Extract\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract ""%1"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: ""; ValueData: "TNDZip: 展開先を選んで展開..."; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.ExtractTo"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\TndZip.exe"""
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.cab\shell\TNDZip.ExtractTo\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TndZip.exe"" extract-to ""%1"""
