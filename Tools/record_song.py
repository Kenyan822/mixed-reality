#!/usr/bin/env python3
"""
録音 → 譜面化 を1コマンドで。mp3を探さなくても、鳴っている音楽をマイクで録って遊べる。

前提: ffmpeg(macOSの avfoundation を使用)。追加の pip 導入は不要。
場所: このスクリプトは Tools/(songforge.py と同じ場所)に置く。

使い方:
  # 1) 音声デバイス番号を調べる
  ./.venv/bin/python record_song.py --list

  # 2) デバイス0から40秒録音して 'mysong' として譜面化(出力先は既定で ~/RoomBeats)
  ./.venv/bin/python record_song.py mysong --seconds 40 --device 0 --difficulty normal

  # 録音だけしたい(あとで songforge.py に渡す)
  ./.venv/bin/python record_song.py mysong --record-only

録音のコツ:
  - スピーカーで曲を流し、静かな部屋でマイク(既定 device 0)で録る。
  - システム音を綺麗に録りたいなら BlackHole 等のループバックを入れ、その device 番号を指定。
"""
import argparse
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
FFMPEG = shutil.which("ffmpeg") or "/opt/anaconda3/bin/ffmpeg"


def list_devices():
    """avfoundation のデバイス一覧(stderrに出る)を表示する。"""
    p = subprocess.run(
        [FFMPEG, "-f", "avfoundation", "-list_devices", "true", "-i", ""],
        capture_output=True, text=True)
    print(p.stderr)


def record(out_wav: Path, seconds: float, device: int):
    out_wav.parent.mkdir(parents=True, exist_ok=True)
    print(f"● 録音: device[{device}] → {out_wav.name}  ({seconds:.0f}秒)")
    print("  スピーカーで曲を再生してください。3秒後に開始します...")
    for i in (3, 2, 1):
        print(f"  {i}...", flush=True)
        time.sleep(1)
    cmd = [FFMPEG, "-y", "-f", "avfoundation", "-i", f":{device}",
           "-t", str(seconds), "-ar", "44100", "-ac", "2", str(out_wav)]
    r = subprocess.run(cmd)
    if r.returncode != 0 or not out_wav.exists():
        sys.exit("録音に失敗しました。--list でデバイス番号を確認し、マイク権限も確認してください。")
    print(f"✓ 録音完了: {out_wav}")


def forge(wav: Path, song_id, difficulty, duration, unity, no_demucs):
    py = HERE / ".venv" / "bin" / "python"
    py = str(py) if py.exists() else sys.executable
    cmd = [py, str(HERE / "songforge.py"), str(wav),
           "--song-id", song_id, "--difficulty", difficulty,
           "--unity-project", str(unity)]
    if duration:
        cmd += ["--duration", str(duration)]
    if no_demucs:
        cmd += ["--no-demucs"]
    print("♪ 譜面生成:", " ".join(cmd))
    subprocess.run(cmd, check=True)


def check_not_silent(wav: Path):
    """録音が無音(マイク権限が無い/音が鳴っていない)なら、原因を案内して止める。"""
    try:
        import soundfile as sf
        import numpy as np
        y, _ = sf.read(str(wav))
        if getattr(y, "ndim", 1) > 1:
            y = y.mean(axis=1)
        rms = float(np.sqrt(np.mean(y ** 2))) if len(y) else 0.0
    except Exception:
        return  # 判定できなければ黙って通す
    if rms < 1e-4:
        sys.exit(
            "⚠ 録音がほぼ無音でした(音楽を検出できません)。次を確認してください:\n"
            "  ・macOS『システム設定 → プライバシーとセキュリティ → マイク』で、\n"
            "    使用中のターミナルアプリを許可(無許可だとエラーにならず無音で録れます)。\n"
            "  ・スピーカーで曲を十分な音量で流してから録音する。\n"
            "  ・システム音を綺麗に録るなら BlackHole 等のループバックを入れ --device で指定。")


def main():
    ap = argparse.ArgumentParser(
        description="マイク録音 → RoomBeats 譜面化(mp3不要)",
        formatter_class=argparse.RawDescriptionHelpFormatter, epilog=__doc__)
    ap.add_argument("song_id", nargs="?", help="曲ID(英数字)。録音ファイル名/曲名になる")
    ap.add_argument("--list", action="store_true", help="音声デバイス一覧を表示して終了")
    ap.add_argument("--seconds", type=float, default=40, help="録音秒数(既定40)")
    ap.add_argument("--device", type=int, default=0, help="avfoundation 音声デバイス番号(既定0)")
    ap.add_argument("--difficulty", choices=["easy", "normal", "hard"], default="normal")
    ap.add_argument("--duration", type=float, default=None, help="譜面に使う先頭秒数")
    ap.add_argument("--unity-project", default=str(Path.home() / "RoomBeats"))
    ap.add_argument("--demucs", action="store_true",
                    help="AIステム分離(Demucs)を使う。既定は高速なHPSS。録音音源はHPSS推奨")
    ap.add_argument("--record-only", action="store_true", help="録音だけして譜面化しない")
    args = ap.parse_args()

    if not (Path(FFMPEG).exists() or shutil.which("ffmpeg")):
        sys.exit("ffmpeg が見つかりません。`brew install ffmpeg` などで導入してください。")

    if args.list:
        list_devices()
        return
    if not args.song_id:
        ap.error("song_id を指定してください(例: record_song.py mysong)。デバイス一覧は --list")

    wav = HERE / "music" / "recorded" / f"{args.song_id}.wav"
    record(wav, args.seconds, args.device)
    check_not_silent(wav)
    if args.record_only:
        print("録音のみ完了。譜面化は songforge.py にこの wav を渡してください。")
        return
    forge(wav, args.song_id, args.difficulty, args.duration,
          Path(args.unity_project).expanduser(), no_demucs=not args.demucs)
    print(f'\n✅ 完了。Unityで GameManager の Beatmap Choices に "{args.song_id}" を足すか、')
    print("   RoomBeats → Build Scene を再実行すると [Tab] で選べます。")


if __name__ == "__main__":
    main()
