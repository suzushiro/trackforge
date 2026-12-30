# TrackForge

DJ向けのWindows用音源管理アプリです。複数のファイルを一覧で整理し、選択した曲を16 bit / 44.1 kHzのPCM WAVに変換できます。

## 動作環境

- Windows 10 / 11（64ビット）、.NET Framework 4.8
- Python 3.10以上、FFmpeg

PowerShellで `python --version` と `ffmpeg -version` を実行できるように、両方をPATHに追加してください。

## 使い方

配布用の `TrackForge-Windows.zip` を展開し、`TrackForge.exe` を起動します。`TrackForgeTags.pyz` はEXEと同じフォルダに置いてください。

1. ファイルやフォルダをドラッグ＆ドロップします。サブフォルダも読み込みます。
2. ファイル名を変更する場合は拡張子を除いた名前を入力し、「名前の変更を適用」を押します。
3. アーティスト名、曲名、アルバム名を編集して「タグを保存」を押すと、元ファイルのタグが更新されます。
4. 一覧右端の「WAV 変換」列で曲を選び、「WAV に変換」を押します。見出しのチェックで変換可能な曲を全選択できます。完了後、元の曲は「出力あり」と表示され、新しいWAVが「変換済み」として一覧に加わります。

変換には保存済みの名前とタグを使います。出力先は元の曲と同じフォルダで、ファイル名は `曲名_16bit44100khz.wav` です。同名の出力がある場合はスキップします。

| 形式 | タグ編集 | WAV変換 |
| --- | --- | --- |
| WAV | 対応 | 16 bitまたは44.1 kHzを超える場合 |
| FLAC・AAC・M4A | 対応 | 対応 |
| MP3 | 対応 | 対象外 |

## ソースからビルド

上記の環境でリポジトリのルートから実行します。初回はpipで依存パッケージを取得するため、インターネット接続が必要です。

```powershell
python build.py
```

Windows付属の.NET Framework C#コンパイラを使用します。実行ファイル、タグ編集ヘルパー、配布用ZIPは `outputs` に生成されます。

## 使用ライブラリ

タグ編集ヘルパーには[Mutagen](https://github.com/quodlibet/mutagen)（GPL-2.0-or-later）のPythonソースとライセンスを収録しています。`TrackForgeTags.pyz` はZIP形式で展開できます。音声変換には別途インストールした[FFmpeg](https://ffmpeg.org/)を使用します。
