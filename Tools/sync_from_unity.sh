#!/bin/bash
# ~/RoomBeats(開発用Unityプロジェクト)→ このgitリポジトリ へ変更を同期する。
# 開発は日本語を含まないパスの ~/RoomBeats で行い、区切りごとにこれを実行してコミットする。
set -euo pipefail

SRC="$HOME/RoomBeats"
DST="$(cd "$(dirname "$0")/.." && pwd)"

echo "sync: $SRC -> $DST"
rsync -a --delete --exclude ".DS_Store" "$SRC/Assets/"          "$DST/Assets/"
rsync -a --delete                        "$SRC/Packages/"        "$DST/Packages/"
rsync -a --delete                        "$SRC/ProjectSettings/" "$DST/ProjectSettings/"
echo "done. git status:"
cd "$DST" && git status --short | head -30
