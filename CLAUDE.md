# TNDZip

社外へ送るファイルに、パスワードをかけた ZIP / 7z を作るための道具。展開もできる。
グローバルの業務アプリ開発ガイド (`~/.claude/CLAUDE.md`) に従う。

## プロジェクト固有メモ

- プロジェクト名: TNDZip
- 想定利用者: 職場の業務担当者 (社外のベンダーへファイルを送る人)
- 設置先 PC: 職場の Windows 11 PC (オフライン、ランタイム未インストール、x64)
- ランタイム: .NET 10 (self-contained、win-x64 同梱。本番機に .NET は未インストール)
- UI: WPF (Fluent テーマ、ライトモードだけ = `ThemeMode="Light"`。ダークモードには対応しない)
- DB / データ保存: 無し (設定ファイルも持たない。パスワードは保存しない)
- 圧縮・暗号化・展開: 7-Zip 本家の `7z.exe` と `7z.dll` を `vendor/7zip/` に同梱し、子プロセスとして呼ぶ
- 配布: Inno Setup 7 によるインストーラー (.exe)
- ライセンス: MIT (`LICENSE`)。GitHub で公開している (`HTanoda/TNDZip`。2026-11-27 から。インストーラーは Releases に置く)。
  著作権の表記は `Copyright (c) 2026 HIROKI TANODA (TND)`。グローバルのガイド §0 の「All rights reserved.」は、このプロジェクトでは付けない

## 構成

- `src/TndZip.Core` - 7-Zip の呼び出し、作成と展開の手順、パスワード、画面の状態 (ViewModel)。WPF に依存しない
- `src/TndZip.App` - WPF アプリ本体 (AssemblyName は `TndZip`)
- `tests/TndZip.Core.Tests` - xunit。`vendor/7zip/7z.exe` を実際に走らせる
- `vendor/7zip` - 同梱する 7-Zip (`tools/vendor-7zip.ps1` が開発機の 7-Zip からコピーする)
- `vendor/licenses` - 同梱する .NET と CommunityToolkit.Mvvm のライセンスの写し (NuGet のパッケージと `C:\Program Files\dotnet` から写した物)
- `installer` - `setup.iss` と `build.ps1`
- `README.html` - 画面の写しと図の入った使い方。画像 (`docs/readme/` の PNG) は埋め込んであり、`README.html` 1 つだけで表示できる。`TndZip.App.csproj` が `README.html` を出力に入れ、「このアプリについて」の「使い方を開く」が開く

## 文書

- 設計書: `docs/superpowers/specs/2026-11-24-tndzip-design.md`
- 計画書: `docs/superpowers/plans/2026-11-24-tndzip-v0.1.md`
- 引き継ぎ: `HANDOFF.md` (2026-11-27 から git 管理外。最新の物はこの PC にだけ在る。公開のリポジトリに作業の経過を載せないと、ユーザーが決めた。コミットしない。それより前のコミットと `v0.1.4` のタグには、その時点の物が残っている)

## このプロジェクト固有の追加ルール

- パスワードを、コマンドライン引数、ログ、例外のメッセージ、設定ファイルに載せない。7-Zip には標準入力で渡す。
  理由: コマンドライン引数は、同じ PC のほかのプログラムから読める。
- 7-Zip へのパスワードの渡し方は、コマンドごとに違う。作成 (`a`) は `-p` (値なし) を付けて標準入力に 1 行。
  検査・一覧・展開 (`t` / `l` / `x`) は `-p` を付けずに標準入力に 1 行 (`-p` だけを付けると「空のパスワード」の意味になる)。
- 作った書庫は、パスワードで実際に開けることを確かめてから、最終の名前に改名する。確かめる前に「作りました」と出さない。
- 展開は、最終の名前のフォルダーを空で作り、そこへ直接出す。展開した後に、フォルダーを改名・移動しない (設計書 12.6 節)。失敗したら、作ったフォルダーを消す。
  理由: 本番機では、展開したファイルをほかのプログラムが 30 秒を超えて開いていて、改名が拒否された (2026-12-23)。消すのは、パスワードが違うと 7-Zip が 0 バイトのファイルを残すため。
- 「ファイル名を隠す」(ZIP を二重にする) は、AES-256 の ZIP だけで使える。ZipCrypto では使わせない。
  理由: 外の書庫が ZipCrypto の無圧縮になると、中身の ZIP の決まった先頭の値から、既知平文攻撃でパスワードなしに読まれる (設計書 6.2 節)。
- 窓の確認は、`tools/UiShots` (画面外、フォーカスなし、最初に隔離を主張) で PNG に撮って行う。確認のために `TndZip.exe` を起動しない。
- 同梱する 7-Zip を更新したら、設計書 5.2 節の事実 (標準入力でのパスワード、終了コード、出力の文) がテストで通ることを確かめてから配布する。
- 一時フォルダーから最終の場所への改名 (`File.Move` / `Directory.Move`) は、`TempFolder.MoveAsync` を通す (拒否されたら、最大 30 秒やり直す)。
  理由: 本番機では、展開したばかりのファイルをウイルス対策などが開いていて、フォルダーの改名が `Access to the path ... is denied` で拒否された (2026-11-25)。開発機のテストでは起きないので、ファイルを開いたままにする `HoldingRunner` のテストで固定してある。
- 本番機のログや、再現用に受け取った書庫 (`sample/`。git 管理外) の、ファイル名・パス・中身を、文書・テスト・コミットに写さない。
- テストとサンプルのファイル名・中身は、架空の物を作る。
- .NET や NuGet の依存を足したとき、版を上げたときは、`vendor/licenses/` の写しと `THIRD-PARTY-NOTICES.txt` を直す。
  インストーラーが最初に出すライセンスの画面の文 (`installer/license-agreement.txt`) と、`installer\build.ps1` の同梱確認の一覧も、同じ内容にそろえる。
  Microsoft のファイルごとのライセンスは、`dotnet/core` の `license-information-windows.md` で確かめる (全部が MIT ではない)。
  同梱する 7-Zip を更新したら、`THIRD-PARTY-NOTICES.txt` と `README.md` の、ソースコードの場所 (版の番号入り) も直す。
  ライセンスのファイルは、`TndZip.App.csproj` が出力の `licenses\` に入れる (インストーラーは publish の出力をそのまま入れる)。
- `README.html` の画面の写しは、`dotnet run --project tools/UiShots -c Debug -- <出力先> D:\TNDZip-demo` で撮る。
  2 つ目の引数はデータを置くフォルダーで、走りの最後に消える (既にあるフォルダーは断られる)。
  理由: 引数が無いと一時フォルダーを使い、保存先の表示に PC のユーザー名が写る。
- `docs/readme/` の画像を替えたら、`tools\embed-readme.ps1` を走らせて `README.html` に埋め込み直す (`installer\build.ps1` が、最初に一致を確かめる)。
  `README.html` に画像を足すときは、`<img data-src="docs/readme/名前.png" src="" alt="説明">` と書いてから走らせる。
- コミットは、ユーザーの明示の指示があったときだけ行う (包括的な許可は出ていない)。
