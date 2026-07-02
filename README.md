# Room Beats — MR音ゲー(Unityスターター)

Webカメラ映像の上に「仮想楽器パッド」を並べ、**カメラの前で手を振ってパッドを叩くと
楽器音が鳴る**。スペースキーで曲が始まると、太鼓の達人のようにノーツがリズムに合わせて
落ちてくるので、タイミングよく手で叩いて演奏する AR 音ゲー。

授業「複合現実感」プロジェクト案 Z の実装スターター(第1段階:仮想楽器版)。
表示は Video See-Through(Webカメラ・鏡像)、入力は **手の動き検出(HandHitDetector)**。
キーボード D/F/J/K はテスト用の予備入力。将来、仮想楽器→実物への割当や
MediaPipe手指トラッキング、Vuforia registration に発展できる構成。

---

## 0. これは何が入っているか
- `Assets/Scripts/` … ゲームのC#スクリプト一式(下記構成図)
- `Assets/Resources/Beatmaps/demo.json` … サンプル譜面
- `Assets/Resources/Sounds/` … ここに楽器音とBGMを入れる(音源は自分で入手。README下部参照)

> ⚠️ このフォルダは「Unityプロジェクトの中身の一部」です。まずUnity Hubで
> 新規プロジェクトを作り、その `Assets/` に上記を丸ごとコピーして使います(手順は§2)。

---

## 1. Unity のインストール(初めての人向け)

### 1-1. Unity Hub を入れる
1. https://unity.com/download で **Unity Hub** をダウンロード(Mac版)。
2. インストールして起動。無料の **Personal ライセンス** でOK(学生・個人は無料)。
   Unityアカウント(無料)を作ってサインイン。

### 1-2. Unity エディタ本体を入れる
1. Hub左メニュー **Installs → Install Editor**。
2. **LTS版(Long Term Support)** を選ぶ。2025年時点なら **Unity 6 LTS**(6000.x)推奨。
3. モジュール選択で以下にチェック:
   - **Mac Build Support**(標準で入る)
   - スマホでも動かしたいなら **iOS Build Support** / **Android Build Support**
   - まずPCだけなら追加不要。
4. ダウンロード〜インストール(数GB・十数分)。

### 1-3. 新規プロジェクトを作る
1. Hub **Projects → New project**。
2. テンプレートは **「2D (Built-in Render Pipeline)」** か **「Universal 2D」** を選ぶ
   (このゲームはUIベースなので2Dで十分。3Dでも動く)。
3. プロジェクト名 `RoomBeats`、保存場所を決めて **Create project**。

---

## 2. このスターターを取り込む

1. できた `RoomBeats/Assets/` フォルダを Finder で開く。
2. このフォルダの `Assets/Scripts` と `Assets/Resources` を、そこへコピー。
3. Unityに戻ると自動でスクリプトが読み込まれる(コンパイルエラーが出ないか確認)。
4. **TextMeshPro** の導入を求められたら:上部メニュー
   `Window → TextMeshPro → Import TMP Essential Resources` を実行。

---

## 3. シーンの組み立て(GUIでの配線)

Unityは「スクリプトを部品に貼り、インスペクタで参照をつなぐ」のが基本。下記の順で。

### 3-1. Canvas と背景カメラ
1. Hierarchyで右クリック → `UI → Canvas`(自動でEventSystemも作られる)。
2. Canvasを選び、Inspector の Canvas Scaler を
   `Scale With Screen Size`(参照解像度 1920×1080)にすると崩れにくい。
3. Canvasの子に `UI → Raw Image` を作り名前を **Background**。
   画面いっぱいに広げ(Anchor: stretch)、`WebcamBackground.cs` を貼る。

### 3-2. レイヤー(空パネル)を用意
Canvasの子に `UI → Panel` を2つ作り、Panelの Image は削除(透明化)。
どちらも Anchor を stretch にして全画面に広げる:
- **PadLayer**(仮想楽器パッドを自動配置)
- **NoteLayer**(ノーツを流す。Backgroundより手前、PadLayerと同じか手前)

### 3-3. プレハブを作る
**Padプレハブ**:
1. `UI → Image` を作り、円形スプライトに(Knob等)。名前 **Pad**。大きめ(例 220×220)に。
   → 手を振って当てやすいよう、パッドは大きめが良い。
2. `Pad.cs` を貼る。子に枠用の `Image`(ring)を置き、Padの`ring`に割当。
3. 楽器名を出すなら子に `UI → Text - TextMeshPro` を置き、Padの`label`に割当(任意)。
4. Projectウィンドウへドラッグして **プレハブ化**、Hierarchyの元は削除。
   ※位置は GameManager が自動で並べるので、置き場所は気にしなくてよい。

**Noteプレハブ**:
1. `UI → Image`(小さめの円/四角)。名前 **Note**。
2. `NoteView.cs` を貼る。プレハブ化して元は削除。

### 3-4. マネージャ群
空オブジェクト **GameManager** を作り、次を貼る:
- `Conductor.cs`(AudioSourceが自動追加される)
- `NoteSpawner.cs`
- `JudgeManager.cs`
- `HandHitDetector.cs` ← ★手の動きで叩く検出
- `ScoreUI.cs`
- `GameManager.cs`
- (`MicOnsetDetector.cs` は実物打音方式を試すとき用。今回は不要)

### 3-5. スコア表示
Canvasに `UI → Text - TextMeshPro` を3つ(Score / Combo / Judge)。
`ScoreUI` の各欄にドラッグして割当。

### 3-6. インスペクタで参照をつなぐ(重要)
- **GameManager**:
  - conductor / spawner / judge / ui … 同じGameManager上の各コンポーネントをドラッグ
  - padLayer = PadLayer、padPrefab = Padプレハブ
  - instrumentSounds = 楽器音クリップを配列で(0:太鼓 1:シンバル 2:ピアノ 3:ベース 等)
    → **パッドの数はこの配列の要素数で決まる**(4個入れれば4パッド並ぶ)
  - instrumentNames = 表示名(任意)、padRowY = 0.35 くらい(下寄り=手が届く)
  - beatmapName = `demo`
- **NoteSpawner**: noteLayer = NoteLayer、notePrefab = Noteプレハブ
- **JudgeManager**: spawner = NoteSpawner
- **HandHitDetector**: webcam = Background、judge = JudgeManager、game = GameManager
  - `motionThreshold`(既定0.06)= 手を振ったとき反応する感度。誤爆するなら上げる、
    反応しないなら下げる。`sampleStep` は重ければ大きく(6〜10)。

---

## 4. 遊び方(操作)
1. ▶ 再生ボタンでゲーム開始。カメラ映像が鏡像で背景に出て、仮想楽器パッドが横一列に並ぶ。
2. **お試し演奏**: カメラの前でパッドの位置に手を振り下ろす → その楽器音が鳴る
   (曲を始める前でも鳴るので、感度チェックに使える)。
3. **スペースキー** でプレイ開始。ノーツが各パッドへリズムに合わせて落ちてくる。
4. ノーツがパッドに重なる瞬間に、そのパッドの上で手を振って叩く
   → Perfect / Good / Miss とスコア・コンボが出る。
5. 手検出が不調なら **D / F / J / K キー** で叩けるので、まずキーで動作確認 → 感度調整。

---

## 5. 段階的な開発ロードマップ
- **Step1(今ここ)**: 仮想楽器 × 手の動き検出 × リズム。キーボードで動作確認 →
  手検出の `motionThreshold` を調整して「手で叩くと鳴る」を完成させる。
- **Step2(質を上げる)**: パッドを増やす / 曲を有名曲のサビに / 見た目エフェクト強化。
- **Step3(手指トラッキング)**: HandHitDetector を MediaPipe(手の関節検出)に差し替え、
  「指先がパッドに触れたら発火」へ高精度化。
- **Step4(実物へ・Vuforia)**: 仮想パッドを実物(コップ・箱)に割り当て、
  Vuforia registration で実物に追従 → 案Zの「本物の打感」版へ。

### 手の動き検出のしくみ(レポート用の説明)
各パッド領域について、カメラ画像の「直前フレームとの明るさの差(フレーム間差分)」を
合計し、しきい値を超えたら発火する。手が速く動くほど差が大きくなる原理。
講義の Sensing/Registration(Class03/04)の軽量な実装例として説明できる。

---

## 6. 音源の入手(§別紙で詳しく) — Resources/Sounds/ に入れる
- 楽器音(ワンショット): `drum.wav`, `cymbal.wav`, `piano.wav`, `bass.wav` など
- BGM: `demo_song.wav`(または .mp3/.ogg)。demo.json の `audioClip` 名と一致させる。
- 入手先は本回答の「楽器音の入手方法」を参照(freesound / MuseScore / GarageBand 等)。

## 7. よくあるつまづき
- **カメラが映らない**: Mac のシステム設定 → プライバシー → カメラ でUnityを許可。
- **音が遅れる**: JudgeManager の判定窓を広げる / Conductor.songOffset を微調整。
- **TMPエラー**: §2-4 の TMP Essential Resources を import。
