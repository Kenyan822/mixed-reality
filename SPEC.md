# Room Beats 仕様書(SPEC)

慶應「複合現実感」プロジェクト案Z「Room Beats」の実装仕様。
最終更新: 2026-07-02

---

## 1. コンセプト
部屋の実物(コップ・箱・本・机)や画面上の仮想楽器に楽器音を割り当て、
太鼓の達人のように流れる**3Dノーツ**に合わせて叩いて演奏するMR音ゲー。
実物を叩けば**本物の打感(実体触覚)**が得られるのが最大の差別化点。

- 表示: Video See-Through(Webカメラ、鏡像)/ Class02
- registration: 物体へのパッド配置・追従 / Class03・04・07
- クロスモーダル: 打音→楽器音、実体触覚 / Class05

---

## 2. 実装済み機能(2026-07-02 時点)

### 入力(叩く)
- **手の動き検出**(HandHitDetector): カメラのフレーム間差分でパッド領域の動きを検出して発火
- **キーボード** D/F/J/K(予備・確実)
- **マイク打音検出**(MicOnsetDetector): コードのみ、シーン未配置=オフ

### モード(GameManager.StartMode で切替)
- **Virtual Row**: 楽器数だけパッドを画面に横一列で自動配置
- **Place On Real Objects**: カメラ映像の実物をクリックした位置にパッドを配置

### ノーツ・演出(3D)
- **3Dジェムノーツ**: 立方体を斜めにした宝石型が奥→手前へ遠近拡大＋回転して飛来
- トレイル(軌跡)、Bloom発光、パッド別カラー
- **ヒットパーティクル爆発**、Perfect時の画面フラッシュ、パッド発光

### 判定・スコア
- 4段階判定: PERFECT / GREAT / GOOD / MISS(窓 45/90/140ms)
- 早い/遅い表示(FAST/SLOW)、スコア、コンボ(弾む演出)、最大コンボ、見逃し自動Miss

### 音
- 楽器音4種(drum/cymbal/piano/bass)＋BGM(demo_song)を合成同梱
- 譜面 = Resources/Beatmaps/demo.json(dspTimeで同期)

### 開発補助(エディタメニュー RoomBeats/)
- **Build Scene (Auto)**: 3Dシーン全体をワンクリック構築(再実行で作り直し)
- **Add YOLO Detector**: AI検出用Detectorを自動作成・設定

---

## 3. 進行中:AI物体認識(マイルストーン制)

Unity Inference Engine 2.6.1 + YOLOv8n で一般物体(cup/book/person等)を認識し、
検出した実物にパッドを追従させる計画。

- **M1(検出確認)= 進行中**: ObjectDetector で検出→枠＋名前表示＋Consoleログ。
  非同期推論・CPUバックエンド・低頻度で軽量化済み。**検出成功の確認が未完**。
- **M2(パッド追従)= 未着手**: 検出→パッド配置→検出停止→演奏(演奏中は推論を止めて軽く保つ設計)。

### 使用アセット
- モデル: `Assets/AI/yolov8n.onnx`(unity/inference-engine-yolo、Apache/公式)
- クラス: `Assets/AI/classes.txt`(COCO 80クラス)

---

## 4. アーキテクチャ(3層構成)
1. **背景**: BackgroundCanvas(Screen Space-Camera)にWebカメラ映像(最奥)
2. **3Dノーツ**: Main Camera(透視)が世界座標の3Dノーツを描画(中間)
3. **UI**: UICanvas(Overlay)にパッド・スコア・フラッシュ(最前面)

主なスクリプト: GameManager(司令塔) / Conductor(曲同期) / NoteSpawner・NoteView(3Dノーツ)
/ JudgeManager(判定) / HitEffects(演出) / ScoreUI / HandHitDetector(手検出)
/ ObjectDetector(AI検出) / WebcamBackground / Pad / Beatmap。
エディタ: Editor/RoomBeatsSceneBuilder.cs。

---

## 5. 既知の課題 / TODO
- ⚠️ **3Dシーンでカメラ映像が中央にアップして見える現象を調査中**(2D版では発生せず。原因切り分け中:Unity側 or macOSカメラ)。
- AI検出はMacで重い→常時推論はしない設計(M2で「検出は1回、演奏中は停止」)。
- 手検出の感度(Motion Threshold)は環境ごとに要調整。
- 実物モードはカメラ/物が動くとパッドがズレる(将来 AI追従 or Vuforia で解決)。

### 発展候補
MediaPipe指先トラッキング / マイク打音の統合 / Vuforia registration /
本物の曲の譜面 / 複数人合奏 / 録画シェア。

---

## 6. 締切
最終発表 7/6・7/13(英語・グループ5〜10分)＋レポート。
評価は技術完成度よりコンセプトの独自性重視。
→ **Virtual Row / Place On Real Objects の動くデモを保険として常に維持**し、AIは上乗せ。
