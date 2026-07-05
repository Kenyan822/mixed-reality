#!/usr/bin/env python3
"""
songforge.py — Room Beats 汎用譜面ジェネレータ
================================================
どんな楽曲(mp3/wav/m4a/flac...)からでも:
  1. AIステム分離 (Demucs htdemucs: drums / bass / vocals / other)
  2. ビート追跡でBPMとビートグリッドを推定
  3. ステムごとのオンセット(音の立ち上がり)検出
     - ドラム: 帯域エネルギーで Kick / Snare / Hat に分類 → パッド0/1/2
     - ベース: オンセット → パッド3
  4. 難易度パラメータ(密度・最小間隔・グリッド量子化)で譜面を自動生成
     - 強いオンセットは「BIGノーツ」(type=1) になる
  5. 演奏パート(drums/bass)のステム音量を下げてエクスポート
     → プレイヤーが叩いて「その楽器の奏者」になる
  6. 曲そのものからパッド用ヒット音(実際のキック/スネア等)をスライス抽出

使い方:
  .venv/bin/python songforge.py song.mp3 --song-id mysong \
      --unity-project ~/RoomBeats --difficulty normal
  # Demucsなしの高速モード(HPSS分離): --no-demucs
"""

import argparse
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
import librosa
import soundfile as sf

SR = 44100

# パッド構成(4パッド固定。検出物体に順に割り当てられる)
PAD_KICK, PAD_SNARE, PAD_HAT, PAD_BASS = 0, 1, 2, 3
PAD_NAMES = ["Kick", "Snare", "Hat", "Bass"]

DIFFICULTY = {
    # (全体の最小間隔s, 同一パッド最小間隔s, 最大ノーツ密度/秒, グリッド分割/拍)
    "easy":   dict(min_gap=0.50, pad_gap=0.90, max_nps=1.0, subdiv=2),
    "normal": dict(min_gap=0.28, pad_gap=0.50, max_nps=1.8, subdiv=2),
    "hard":   dict(min_gap=0.16, pad_gap=0.32, max_nps=3.0, subdiv=4),
}

# 演奏パートのダッキング音量(プレイヤーが叩いて埋める)
STEM_VOLUMES = {
    "drums":  (0.12, True),   # (再生音量, playable=プレイヤー担当)
    "bass":   (0.40, True),
    "vocals": (1.00, False),
    "other":  (1.00, False),
}


def log(msg):
    print(f"[songforge] {msg}", flush=True)


# ---------------------------------------------------------------- separation
def separate_demucs(audio_path: Path, workdir: Path) -> dict:
    """Demucsで4ステム分離。まずMPS(GPU)を試し、ダメならCPU。"""
    for device in ("mps", "cpu"):
        out = workdir / f"demucs_{device}"
        cmd = [sys.executable, "-m", "demucs.separate",
               "-n", "htdemucs", "-d", device, "-o", str(out), str(audio_path)]
        log(f"Demucs 分離開始 (device={device})... 数分かかります")
        r = subprocess.run(cmd, capture_output=True, text=True)
        if r.returncode == 0:
            stem_dir = out / "htdemucs" / audio_path.stem
            stems = {n: stem_dir / f"{n}.wav" for n in STEM_VOLUMES}
            if all(p.exists() for p in stems.values()):
                log(f"Demucs 分離成功 (device={device})")
                return stems
        log(f"device={device} で失敗: {r.stderr[-300:] if r.stderr else '?'}")
    raise RuntimeError("Demucs での分離に失敗しました")


def separate_hpss(y: np.ndarray, workdir: Path) -> dict:
    """フォールバック: HPSS(調波打楽器分離)で2ステム相当を作る。"""
    log("HPSS 分離 (高速フォールバック)")
    y_mono = librosa.to_mono(y)
    harm, perc = librosa.effects.hpss(y_mono, margin=3.0)
    stems = {}
    for name, sig in [("drums", perc), ("bass", harm * 0.0),  # bassは分離不可→無音
                      ("vocals", harm), ("other", harm * 0.0)]:
        p = workdir / f"hpss_{name}.wav"
        sf.write(p, sig, SR, subtype="PCM_16")
        stems[name] = p
    return stems


# ---------------------------------------------------------------- analysis
def band_energy(S: np.ndarray, freqs: np.ndarray, frame: int, lo: float, hi: float) -> float:
    mask = (freqs >= lo) & (freqs < hi)
    frame = min(frame, S.shape[1] - 1)
    return float(S[mask, frame].sum())


def classify_drum_onsets(y: np.ndarray, sr: int, onset_times: np.ndarray) -> list:
    """各ドラムオンセットを Kick / Snare / Hat に帯域エネルギーで分類する。"""
    S = np.abs(librosa.stft(y, n_fft=2048, hop_length=512))
    freqs = librosa.fft_frequencies(sr=sr, n_fft=2048)
    pads = []
    for t in onset_times:
        f = int(librosa.time_to_frames(t, sr=sr, hop_length=512))
        low = band_energy(S, freqs, f, 20, 150)
        mid = band_energy(S, freqs, f, 150, 2000)
        high = band_energy(S, freqs, f, 4000, 16000)
        total = low + mid + high + 1e-9
        if low / total > 0.45:
            pads.append(PAD_KICK)
        elif high / total > 0.55:
            pads.append(PAD_HAT)
        else:
            pads.append(PAD_SNARE)
    return pads


def detect_onsets(y: np.ndarray, sr: int):
    """オンセット時刻と強度(0-1正規化)を返す。"""
    if float(np.abs(y).max() or 0) < 1e-4:
        return np.array([]), np.array([])
    env = librosa.onset.onset_strength(y=y, sr=sr, hop_length=512)
    frames = librosa.onset.onset_detect(
        onset_envelope=env, sr=sr, hop_length=512,
        backtrack=False, delta=0.04, wait=2)
    times = librosa.frames_to_time(frames, sr=sr, hop_length=512)
    strengths = env[frames]
    if len(strengths) > 0 and strengths.max() > 0:
        strengths = strengths / strengths.max()
    return times, strengths


def build_beat_grid(y: np.ndarray, sr: int, subdiv: int):
    """BPM推定 + subdiv分割のビートグリッド(量子化スナップ先)を作る。"""
    tempo, beats = librosa.beat.beat_track(y=librosa.to_mono(y), sr=sr)
    bpm = float(np.atleast_1d(tempo)[0])
    beat_times = librosa.frames_to_time(beats, sr=sr)
    if len(beat_times) < 2:
        return bpm, np.array([])
    grid = []
    for a, b in zip(beat_times[:-1], beat_times[1:]):
        for k in range(subdiv):
            grid.append(a + (b - a) * k / subdiv)
    grid.append(beat_times[-1])
    return bpm, np.array(grid)


def quantize(t: float, grid: np.ndarray, tol: float = 0.07) -> float:
    """グリッドに近ければスナップ(シンコペーションは生かす)。"""
    if len(grid) == 0:
        return t
    i = int(np.argmin(np.abs(grid - t)))
    return float(grid[i]) if abs(grid[i] - t) <= tol else t


# ---------------------------------------------------------------- charting
def build_chart(candidates: list, diff: dict, grid: np.ndarray, lead_in: float = 1.8):
    """
    candidates: [(time, pad, strength)] → 難易度制約を満たす譜面を貪欲選択。
    強いオンセット優先で採用し、間隔・密度制約を守る。上位15%はBIGノーツ。
    """
    quantized = []
    seen = set()
    for t, pad, s in candidates:
        if t < lead_in:
            continue
        qt = quantize(t, grid)
        key = (round(qt, 3), pad)
        if key in seen:
            continue
        seen.add(key)
        quantized.append((qt, pad, s))

    if not quantized:
        return []

    accepted = []  # (time, pad, strength)

    def ok(t, pad):
        window = [a for a in accepted if abs(a[0] - t) < 2.0]
        if len(window) >= diff["max_nps"] * 4.0:
            return False
        for at, apad, _ in accepted:
            if abs(at - t) < diff["min_gap"]:
                return False
            if apad == pad and abs(at - t) < diff["pad_gap"]:
                return False
        return True

    for t, pad, s in sorted(quantized, key=lambda x: -x[2]):
        if ok(t, pad):
            accepted.append((t, pad, s))

    accepted.sort()
    # BIGノーツ = 採用済みノーツの中で強度上位18%(強拍のアクセント)
    big_threshold = np.percentile([s for _, _, s in accepted], 82)
    return [dict(time=round(float(t), 3), pad=int(pad),
                 type=1 if s >= big_threshold else 0)
            for t, pad, s in accepted]


# ---------------------------------------------------------------- hit sounds
def extract_hit_sample(y: np.ndarray, sr: int, onset_times: np.ndarray,
                       strengths: np.ndarray, out_path: Path,
                       dur: float = 0.35) -> bool:
    """孤立した強いオンセットから、その楽器の実音を1発スライスして書き出す。"""
    if len(onset_times) == 0:
        return False
    best, best_score = None, -1.0
    for i, t in enumerate(onset_times):
        # 直後に別のオンセットが被らない「きれいな一発」を探す
        gap_next = (onset_times[i + 1] - t) if i + 1 < len(onset_times) else 9.9
        score = strengths[i] + min(gap_next, 0.5)
        if gap_next > 0.22 and score > best_score:
            best, best_score = t, score
    if best is None:
        best = onset_times[int(np.argmax(strengths))]

    s0 = int(best * sr)
    seg = y[..., s0:s0 + int(dur * sr)]
    if seg.ndim > 1:
        seg = librosa.to_mono(seg)
    if len(seg) < sr // 20:
        return False
    n_fade = min(int(0.10 * sr), len(seg) // 3)
    seg = seg.copy()
    seg[-n_fade:] *= np.linspace(1.0, 0.0, n_fade)
    peak = float(np.abs(seg).max()) or 1.0
    seg = seg / peak * 0.9
    sf.write(out_path, seg, sr, subtype="PCM_16")
    return True


# ---------------------------------------------------------------- main
def main():
    ap = argparse.ArgumentParser(description="Room Beats 譜面ジェネレータ")
    ap.add_argument("audio", help="入力音源 (mp3/wav/m4a/flac...)")
    ap.add_argument("--song-id", required=True, help="曲ID(英数字)")
    ap.add_argument("--song-name", default=None, help="表示名")
    ap.add_argument("--unity-project", default=str(Path.home() / "RoomBeats"))
    ap.add_argument("--difficulty", choices=list(DIFFICULTY), default="normal")
    ap.add_argument("--duration", type=float, default=None, help="先頭から使う秒数(デモ用トリム)")
    ap.add_argument("--no-demucs", action="store_true", help="Demucsを使わず高速HPSS分離")
    args = ap.parse_args()

    audio_path = Path(args.audio).expanduser().resolve()
    unity = Path(args.unity_project).expanduser().resolve()
    res = unity / "Assets" / "Resources"
    song_dir = res / "Songs" / args.song_id
    song_dir.mkdir(parents=True, exist_ok=True)
    (res / "Beatmaps").mkdir(parents=True, exist_ok=True)
    diff = DIFFICULTY[args.difficulty]

    log(f"読み込み: {audio_path.name}")
    y_full, _ = librosa.load(str(audio_path), sr=SR, mono=False)
    if args.duration:
        y_full = y_full[..., : int(args.duration * SR)]
    song_len = y_full.shape[-1] / SR
    log(f"曲の長さ: {song_len:.1f}s / 難易度: {args.difficulty}")

    with tempfile.TemporaryDirectory() as td:
        workdir = Path(td)
        if args.duration:
            # トリム後の音源を一時フォルダに書いてDemucsへ(Resourcesを汚さない)
            trimmed = workdir / f"{args.song_id}_trim.wav"
            sf.write(trimmed, y_full.T if y_full.ndim > 1 else y_full, SR, subtype="PCM_16")
            audio_for_sep = trimmed
        else:
            audio_for_sep = audio_path
        if args.no_demucs:
            stems = separate_hpss(y_full, workdir)
        else:
            # Demucsが環境不整合(torchのバージョン等)で失敗しても、
            # HPSS(高速分離)へ自動フォールバックして必ず譜面を生成する。
            try:
                stems = separate_demucs(audio_for_sep, workdir)
            except Exception as e:
                log(f"Demucs分離に失敗 → HPSS(高速)にフォールバック: {type(e).__name__}")
                stems = separate_hpss(y_full, workdir)

        # --- ビートグリッド(フルミックスから) ---
        bpm, grid = build_beat_grid(y_full, SR, diff["subdiv"])
        log(f"推定BPM: {bpm:.1f} / グリッド点: {len(grid)}")

        # --- ステム読み込み & オンセット解析 ---
        stem_audio = {}
        for name, p in stems.items():
            s, _ = librosa.load(str(p), sr=SR, mono=False)
            stem_audio[name] = s

        candidates = []  # (time, pad, strength)

        drums_mono = librosa.to_mono(stem_audio["drums"])
        d_times, d_str = detect_onsets(drums_mono, SR)
        d_pads = classify_drum_onsets(drums_mono, SR, d_times) if len(d_times) else []
        for t, s, p in zip(d_times, d_str, d_pads):
            candidates.append((float(t), p, float(s)))
        log(f"ドラム オンセット: {len(d_times)}")

        bass_mono = librosa.to_mono(stem_audio["bass"])
        b_times, b_str = detect_onsets(bass_mono, SR)
        for t, s in zip(b_times, b_str):
            candidates.append((float(t), PAD_BASS, float(s) * 0.85))
        log(f"ベース オンセット: {len(b_times)}")

        if not candidates:  # 最後の砦: フルミックスから
            log("ステムからオンセットが取れず → フルミックスで解析")
            m_times, m_str = detect_onsets(librosa.to_mono(y_full), SR)
            pads = classify_drum_onsets(librosa.to_mono(y_full), SR, m_times)
            candidates = [(float(t), p, float(s)) for t, s, p in zip(m_times, m_str, pads)]

        # --- 譜面生成 ---
        notes = build_chart(candidates, diff, grid)
        nps = len(notes) / max(song_len, 1)
        per_pad = {PAD_NAMES[i]: sum(1 for n in notes if n["pad"] == i) for i in range(4)}
        n_big = sum(1 for n in notes if n["type"] == 1)
        log(f"ノーツ: {len(notes)} ({nps:.2f}/秒) BIG: {n_big} 内訳: {per_pad}")

        # --- ヒット音抽出(叩くと曲の実音が鳴る) ---
        hit_sounds = []
        specs = [(drums_mono, d_times, d_str, [i for i, p in enumerate(d_pads) if p == PAD_KICK]),
                 (drums_mono, d_times, d_str, [i for i, p in enumerate(d_pads) if p == PAD_SNARE]),
                 (drums_mono, d_times, d_str, [i for i, p in enumerate(d_pads) if p == PAD_HAT]),
                 (bass_mono, b_times, b_str, list(range(len(b_times))))]
        for pad, (sig, times, strs, idx) in enumerate(specs):
            name = f"hit_pad{pad}"
            ok = False
            if idx:
                ok = extract_hit_sample(sig, SR, times[idx], strs[idx],
                                        song_dir / f"{name}.wav")
            hit_sounds.append(name if ok else "")
            log(f"ヒット音 pad{pad} ({PAD_NAMES[pad]}): {'OK' if ok else 'なし(既定音を使用)'}")

        # --- ステム書き出し ---
        stems_json = []
        for name, (vol, playable) in STEM_VOLUMES.items():
            sig = stem_audio[name]
            if float(np.abs(sig).max() or 0) < 1e-4:
                continue  # 無音ステムは省く
            out = song_dir / f"{name}.wav"
            sf.write(out, sig.T if sig.ndim > 1 else sig, SR, subtype="PCM_16")
            stems_json.append(dict(file=name, volume=vol, playable=playable))
            log(f"ステム書き出し: {name}.wav (音量 {vol}{' / 演奏パート' if playable else ''})")

        # --- 譜面JSON ---
        beatmap = dict(
            songName=args.song_name or audio_path.stem,
            audioClip="",
            bpm=round(bpm, 2),
            offset=0.0,
            approachTime=2.0,
            songFolder=f"Songs/{args.song_id}",
            padNames=PAD_NAMES,
            hitSounds=hit_sounds,
            stems=stems_json,
            notes=notes,
        )
        out_json = res / "Beatmaps" / f"{args.song_id}.json"
        out_json.write_text(json.dumps(beatmap, indent=1, ensure_ascii=False))
        log(f"譜面JSON: {out_json}")

    log("完了! Unityを開けば自動インポートされます。")


if __name__ == "__main__":
    main()
