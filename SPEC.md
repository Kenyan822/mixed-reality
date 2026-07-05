# Room Beats 仕様書(SPEC)

慶應「複合現実感」プロジェクト案Z「Room Beats」の実装仕様。
最終更新: 2026-07-04(v2: 楽曲解析パイプライン+リッチ演出+リザルト)

---

## 1. コンセプト
部屋の実物(コップ・箱・本・机)や画面上の仮想楽器に楽器音を割り当て、
太鼓の達人のように流れる**3Dノーツ**に合わせて叩いて演奏するMR音ゲー。
実物を叩けば**本物の打感(実体触覚)**が得られるのが最大の差別化点。

v2の核: **プレイヤーが奏者になる**。AIで楽曲をステム分離し、
演奏パート(drums/bass)の音量を下げて再生。叩くと曲から抽出した実音が鳴るので、
上手く叩けば曲が完成し、ミスすると自分のパートが欠ける。

- 表示: Video See-Through(Webカメラ、鏡像)/ Class02
- registration: 物体へのパッド配置・追従 / Class03・04・07
- クロスモーダル: 打音→楽器音、実体触覚 / Class05

---

## 2. 実装済み機能(2026-07-04 時点)

### 楽曲解析パイプライン(Tools/songforge.py)★v2新規
どんな楽曲(mp3等)からでも全自動で:
1. **Demucs (htdemucs)** で drums/bass/vocals/other の4ステム分離(MPS→CPUフォールバック)
2. **librosa** でBPM推定+ビートグリッド(Funky Chunk: 114.8 BPM検出/実際115)
3. ステム別オンセット検出。ドラムは帯域エネルギーで **Kick/Snare/Hat** に分類→パッド0/1/2、ベース→パッド3
4. 難易度エンジン(easy/normal/hard): グリッド量子化・最小間隔・密度上限で譜面生成。
   強度上位18%は **BIGノーツ**(type=1、スコア2倍)
5. 演奏パートのステムを**ダッキング音量**(drums 12% / bass 40%)でエクスポート
6. 曲の実音から**パッド用ヒット音をスライス抽出**(hit_pad0〜3.wav)

生成済み: `funky`(Funky Chunk, normal, 184ノーツ) / `electro`(Electrodoodle, hard, 289ノーツ)
※楽曲は Kevin MacLeod (CC BY 4.0)。Tools/music/LICENSE.txt 参照。

使い方:
```
cd Tools && ./.venv/bin/python songforge.py 曲.mp3 --song-id 名前 \
    --unity-project ~/RoomBeats --difficulty normal [--duration 100]
```

### 音(v2)
- **マルチステム再生**: Conductor が全ステムを同一dspTimeにPlayScheduled(サンプル精度同期)
- 演奏パートは譜面JSONの volume でダッキング → 叩いて埋める
- パッドのヒット音 = 曲から抽出した実音(なければ既定の合成音)

### 入力(叩く)
- **手の動き検出**(HandHitDetector): フレーム間差分でパッド領域の動きを検出
- **キーボード** D/F/J/K(予備・確実)/ マイク打音検出(コードのみ)
- ノーツから0.3秒以上離れた打撃は自由演奏扱い(誤検出でコンボが切れない)

### モード・操作
- **Virtual Row** / **Place On Real Objects**(クリック配置)
- **[Space]** 曲開始 / **[Tab]** 曲切替(funky→electro→demo)/ **[R]** リトライ

### ノーツ・演出(v2 リッチ化)
- **多層ジェムノーツ**: 発光コア(URP Lit エミッション)+加算グロー殻+トレイル。
  拍に合わせて脈動、到達直前にグロー強調。**BIGノーツ**は1.6倍+高輝度
- **レーンハイウェイ**(LaneHighway): 出現点→パッドの光の道。拍で明滅、ヒットで発光
- **接近リング**: パッド上で次ノーツの残り時間に合わせて縮むリング(タイミング可視化)
- **ヒット演出**: パーティクル爆発+**拡がる衝撃波リング**+判定文字ポップアップ(浮上)
  +Perfect画面フラッシュ+**BIG Perfectで画面シェイク**+50コンボ毎バナー
- パッド・リング等のスプライトはSceneBuilderがプロシージャル生成(Assets/Textures)

### 判定・スコア・リザルト
- PERFECT/GREAT/GOOD/MISS(窓 45/90/140ms)、FAST/SLOW表示
- 精度(Accuracy)% を常時表示。BIGノーツはスコア2倍
- **曲終了でリザルト画面**: ランク SS(95%)/S(90%)/A(80%)/B(65%)/C+スコア+判定内訳

### 開発補助
- **RoomBeats/Build Scene (Auto)**: シーン全体をワンクリック構築(再実行で作り直し)
- **コマンドライン**: `Unity -batchmode -executeMethod RoomBeatsSceneBuilder.BuildSceneBatch -quit`
  (2026-07-04にバッチ構築済み・シーン保存済み・コンパイルエラー0)
- **Add YOLO Detector**: AI検出用Detector自動作成(yolov8n.onnx はDL済み・6.4MB)

---

## 3. AI物体認識(2026-07-04 M2実装済み)
- **M1(検出確認)= 完了**: ObjectDetector で検出→枠+名前表示。鏡像表示でも枠は自動で左右補正。
  Metal(Mac)のGPU読み出し失敗は自動リトライ→3回連続失敗でCPUバックエンドへ自動切替。
- **M2(検出→確定→パッド化)= 実装済み**: StartMode.DetectObjects で
  **枠が出たら [Enter] で確定** → 大きい順に(personを除外・重複枠は統合)パッドを自動配置し、
  ラベルに「物体名+♪楽器名」を表示 → **推論を自動停止**(演奏中は軽い) → [Space] で演奏。
  検出が足りない分はクリックで手動配置可能。
  メニュー **RoomBeats/Add YOLO Detector** が Detector作成+GameManagerをDetectObjectsモードに自動設定。
  ※シーンを Build Scene で作り直した後は Add YOLO Detector も再実行して再接続すること。

---

## 4. アーキテクチャ
1. **背景**: BackgroundCanvas(Screen Space-Camera)にWebカメラ映像(最奥)
2. **3Dノーツ**: Main Camera(透視)が3Dノーツ+レーン光線を描画(中間)
3. **UI**: UICanvas(Overlay)にパッド・スコア・ポップアップ・リザルト(最前面)

主なスクリプト: GameManager(司令塔・曲切替・リザルト) / Conductor(マルチステム同期)
/ NoteSpawner・NoteView(多層ノーツ) / LaneHighway(光の道) / JudgeManager(判定・精度)
/ HitEffects(衝撃波・シェイク・ポップアップ) / ScoreUI(+リザルト) / HandHitDetector
/ ObjectDetector / WebcamBackground / Pad(+接近リング) / Beatmap(+ステム/BIG)。
解析: Tools/songforge.py(Demucs+librosa)。

---

## 5. 発表資料(Presentation/)
- **Google Slides**(英語10枚・3人分担・ネオンアーケードデザイン): 共有リンクは発表チームへ
- `RoomBeats_Slides.html`: バックアップ用スライド(ブラウザで開く。←→操作、Pで印刷=PDF化)
- `Speaker_Scripts.md`: 3人分の英語原稿(各約1分40秒、Q&A想定問答付き)

## 6. 既知の課題 / TODO
- 手検出の感度(Motion Threshold)は環境ごとに要調整
- 実物モードはカメラ/物が動くとパッドがズレる(将来 AI追従 or Vuforia)
- AI検出M2(検出→自動パッド配置)を発表までに載せるかは時間と相談

## 7. 締切
最終発表 7/6・7/13(英語・グループ5〜10分)+レポート。
→ **Virtual Row / Place On Real Objects の動くデモを保険として常に維持**し、AIは上乗せ。
