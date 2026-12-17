# サードパーティ通知・ライセンス判断

## 外部ライブラリ
- 使っていません(.NET標準ライブラリのみ)。NuGetパッケージ参照もありません。

## ffmpeg / ffprobe(同梱しない判断)
- mp4/mkv等の複数音声トラック解析には、利用者PCに導入済みのffmpeg/ffprobeを
  検出して外部プロセスとして呼び出します。本ソフトウェアには同梱しません。
- 理由: 一般に配布されるffmpegビルドはGPL構成のものが多く、有料版のEULAと
  衝突するためです。既存製品「OBS録画トラック点検工房」と同じ判断です。
- ffmpeg/ffprobeが無い場合、WAVファイルは自前解析で診断でき、
  mp4/mkv等については導入方法(winget install Gyan.FFmpeg等)を画面で案内します。
- ffmpegのライセンスは導入したビルドの条件に従います(公式: https://ffmpeg.org/legal.html )。
