# Room Beats 超詳細セットアップ手順書(Unity初心者向け)

Unityエディタを入れた直後から、**手を振って楽器が鳴り→リズムに合わせて演奏できる**
ところまで、クリック単位で進める手順書。上から順にやればOK。
所要時間の目安: 40〜60分。

> 記号ルール
> - `▸` = クリック/操作
> - `☑ チェックポイント` = ここまでで確認すべきこと(できてなければ次に進まない)
> - Hierarchy = 画面左のオブジェクト一覧 / Inspector = 右の設定パネル /
>   Project = 下のファイル一覧 / Scene = 中央の編集画面 / Game = 実行時の画面

---

## STEP 0. 用語と画面の位置(最初に1分だけ)

Unityの画面は大きく5つ:
- **Hierarchy(左)**: いま画面(シーン)に置いてある部品の一覧。ここに部品を作る。
- **Scene(中央)**: 部品を配置する編集ビュー。
- **Game(中央タブ)**: ▶ 再生したときの実際の見た目。
- **Inspector(右)**: 選んだ部品の設定。ここで数値やスクリプトの参照をつなぐ。
- **Project(下)**: ファイル(スクリプト・音・プレハブ)の一覧。

「スクリプトを部品に貼る(Add Component)」→「Inspectorで参照をドラッグしてつなぐ」
の繰り返しがUnityの基本操作です。

---

## STEP 1. プロジェクトを作る

1. ▸ Unity Hub を開く → 右上 **New project**。
2. ▸ 上のバーで **Unity 6 (6000.x LTS)** のエディタが選ばれているか確認。
3. ▸ テンプレート一覧から **「Universal 2D」**(または「2D」)を選ぶ。
4. ▸ Project name に `RoomBeats`、Location(保存場所)を決める。
   - ⚠️ 日本語や全角スペースを含まないパスが安全(例: `~/Unity/RoomBeats`)。
5. ▸ **Create project**。エディタが開くまで数分待つ。

☑ チェックポイント: Unityエディタが開き、中央にからっぽのSceneが表示されている。

---

## STEP 2. スターター(スクリプトと音)を取り込む

1. Finderで、いま作った Unity プロジェクトの **`Assets` フォルダ**を開く。
   (例: `~/Unity/RoomBeats/Assets`)
2. このスターターフォルダ
   `Desktop/慶應/2026春/複合現実感/RoomBeats/Assets/` の中の
   **`Scripts` フォルダ**と **`Resources` フォルダ**を、上記の `Assets` へ
   **ドラッグしてコピー**する(2つのフォルダごと入れる)。
3. Unityエディタに戻ると、自動で読み込み(コンパイル)が走る。
   右下でくるくる回るのが止まるまで待つ。

☑ チェックポイント:
- Projectウィンドウの `Assets/Scripts` に .cs が10個ほど、
  `Assets/Resources/Sounds` に drum/cymbal/piano/bass/demo_song の音、
  `Assets/Resources/Beatmaps` に demo が見える。
- 画面右下(Console)に**赤いエラーが出ていない**。
  → もし赤エラーが出たら STEP 3(TMP導入)で直ることが多い。次へ。

---

## STEP 3. TextMeshPro(文字表示)を導入

スコア表示に TextMeshPro を使うので、初回だけ素材を入れる。

1. ▸ 上メニュー **Window → TextMeshPro → Import TMP Essential Resources**。
2. ▸ 出てきたウィンドウで **Import** を押す。
3. 完了したらウィンドウを閉じる。

☑ チェックポイント: Console の赤エラーが消えている(あれば内容を控えておく)。

---

## STEP 4. Canvas と背景カメラを作る

ここから画面(シーン)を組み立てる。

### 4-1. Canvas
1. ▸ Hierarchy の空白を**右クリック → UI → Canvas**。
   - 一緒に `EventSystem` も自動で作られる(そのままでOK)。
2. ▸ Canvas を選び、Inspector の **Canvas Scaler** で
   **UI Scale Mode** を `Scale With Screen Size` に変更。
   Reference Resolution を **X:1920 Y:1080** にする(画面崩れ防止)。

### 4-2. 背景(カメラ映像)
1. ▸ Hierarchy の **Canvas を右クリック → UI → Raw Image**。
2. ▸ 名前を **Background** に変更(ダブルクリックでリネーム)。
3. ▸ Background を選び、Inspector の RectTransform で、
   左上の四角い **Anchor Presets** アイコンをクリック →
   **Alt(Option)を押しながら右下の「stretch-stretch」**を選ぶ
   → 画面いっぱいに広がる。
4. ▸ Inspector 下の **Add Component** → `WebcamBackground` と入力して追加。
   - Mirror にチェックが入っていればOK(鏡像表示)。

☑ チェックポイント: Hierarchy が
`Canvas > Background` / `EventSystem` の形。Background は画面全面。

---

## STEP 5. レイヤー(透明パネル)を2つ作る

パッドとノーツを置くための、透明な全画面パネル。

1. ▸ Canvas を右クリック → **UI → Panel**。名前を **PadLayer** に。
2. ▸ PadLayer を選び、Inspector の **Image コンポーネント**の
   右上「⋮(または歯車)→ Remove Component」で Image を削除(透明化)。
   - Panel は最初から全画面 stretch なので位置調整は不要。
3. ▸ 同じ手順でもう1つ Panel を作り **NoteLayer** に。Image を削除。
4. ▸ Hierarchy 上の**並び順**を上から
   `Background → PadLayer → NoteLayer` になるようドラッグ。
   (下にあるほど手前に描画される=ノーツが一番手前)

☑ チェックポイント: Canvas の子が `Background / PadLayer / NoteLayer` の順。

---

## STEP 6. Pad(仮想楽器)プレハブを作る

叩く対象のパッド。1個作ってプレハブ化すれば、実行時に自動で並ぶ。

1. ▸ Canvas を右クリック → **UI → Image**。名前を **Pad** に。
2. ▸ Pad の RectTransform で **Width 220 / Height 220**(大きめが当てやすい)。
3. ▸ Inspector の Image の **Source Image** 右の◎をクリック → `Knob`
   を選ぶ(丸い形。無ければそのままの四角でOK)。Color を少し半透明に。
4. ▸ **Add Component → `Pad`** を追加。
5. **枠(光る用)を作る**:
   - ▸ Pad を右クリック → UI → Image。名前 **Ring**。
   - ▸ Ring も Source Image を Knob 等に。Color を目立つ色(例: 水色)に。
   - ▸ RectTransform を Pad と同じか少し大きめ(240×240)、Anchor は center。
6. **楽器名ラベル(任意)**:
   - ▸ Pad を右クリック → UI → **Text - TextMeshPro**。名前 **Label**。
   - ▸ 中央に配置、文字サイズ適当に。
7. **参照をつなぐ**: ▸ Pad 本体を選び、Inspector の Pad(Script)欄で
   - **Ring** に、子の Ring をドラッグ
   - **Label** に、子の Label をドラッグ(作った場合)
8. **プレハブ化**: ▸ Hierarchy の **Pad を Project の `Assets` へドラッグ**。
   青くなればプレハブ完成。
9. ▸ Hierarchy に残った元の Pad は**右クリック → Delete**(プレハブが残る)。

☑ チェックポイント: Project に青い **Pad** プレハブがある。Hierarchyには無い。

---

## STEP 7. Note(音符)プレハブを作る

1. ▸ Canvas を右クリック → UI → Image。名前 **Note**。
2. ▸ Width 120 / Height 120 くらい。Color を目立つ色に。
3. ▸ **Add Component → `NoteView`**。
4. ▸ Note を Project の `Assets` へドラッグしてプレハブ化。
5. ▸ Hierarchy の元 Note を Delete。

☑ チェックポイント: Project に青い **Note** プレハブがある。

---

## STEP 8. マネージャ(頭脳)を作る

ゲームを動かすスクリプトをまとめて1つの部品に貼る。

1. ▸ Hierarchy の空白を右クリック → **Create Empty**。名前 **GameManager**。
2. ▸ GameManager を選び、**Add Component** で次を**1つずつ**追加(名前を入力して選ぶ):
   - `Conductor`（追加すると AudioSource も自動で付く）
   - `NoteSpawner`
   - `JudgeManager`
   - `HandHitDetector`
   - `ScoreUI`
   - `GameManager`

☑ チェックポイント: GameManager の Inspector に上記6つ(+AudioSource)が並ぶ。

---

## STEP 9. スコア表示のテキストを3つ作る

1. ▸ Canvas を右クリック → UI → **Text - TextMeshPro** を3つ作る。
   名前を **ScoreText / ComboText / JudgeText** に。
2. ▸ それぞれ画面の見やすい位置へ(Scoreは左上、Comboは中央上、Judgeは中央など)。
   文字サイズ・色は好みで(JudgeTextは大きめが映える)。
3. ▸ GameManager を選び、Inspector の **ScoreUI(Script)** 欄で:
   - **Score Text** に ScoreText をドラッグ
   - **Combo Text** に ComboText をドラッグ
   - **Judge Text** に JudgeText をドラッグ

☑ チェックポイント: ScoreUI の3欄が全部埋まっている(None が無い)。

---

## STEP 10. 参照を全部つなぐ(最重要)

GameManager を選んだまま、Inspector で各スクリプトの空欄(None)を埋める。
**空欄に、Hierarchy や Project から対応する部品をドラッグ**するだけ。

### GameManager(Script)
- **Conductor** → 同じGameManagerの Conductor(自分自身の欄にドラッグ)
- **Spawner** → 同上の NoteSpawner
- **Judge** → 同上の JudgeManager
- **Ui** → 同上の ScoreUI
- **Pad Layer** → Hierarchy の **PadLayer**
- **Pad Prefab** → Project の **Pad** プレハブ
- **Beatmap Name** → `demo`(文字で入力)
- **Pad Row Y** → `0.35`
- **Instrument Sounds** → サイズを **4** にして、要素0〜3に
  Project の `Resources/Sounds` から **drum / cymbal / piano / bass** をドラッグ
  （この順番=パッドの左から順)
- **Instrument Names** → サイズ4、`Drum / Cymbal / Piano / Bass` と入力(任意)
- **Pad Keys** → 既定の D/F/J/K のままでOK

### NoteSpawner(Script)
- **Note Layer** → Hierarchy の **NoteLayer**
- **Note Prefab** → Project の **Note** プレハブ
- **Spawn Height Ratio** → 0.55 のまま

### JudgeManager(Script)
- **Spawner** → 同じGameManagerの NoteSpawner
- Perfect/Good Window は既定のまま(後で調整)

### HandHitDetector(Script)
- **Webcam** → Hierarchy の **Background**(WebcamBackgroundが付いている)
- **Judge** → 同じGameManagerの JudgeManager
- **Game** → 同じGameManagerの GameManager(自分自身)
- Motion Threshold=0.06 / Refractory=0.25 / Sample Step=6 / Enable Detection=✓

☑ チェックポイント: GameManager の各スクリプトに **None(空欄)が1つも無い**。
（Instrument Sounds の4要素も埋まっていること）

---

## STEP 11. カメラの権限(Mac)

初回実行時、Macがカメラ使用を確認する。
- 何も映らない場合: ▸ システム設定 → プライバシーとセキュリティ → カメラ で
  Unity(または Unity Hub / Unity Editor)を **ON** にする。

---

## STEP 12. 実行してみる

1. ▸ 中央上の **▶(Play)** ボタンを押す。Game画面に切り替わる。
2. カメラ映像が鏡像で背景に出て、**パッドが横一列に4つ**並ぶはず。
3. カメラの前で、いずれかのパッドの位置に **手を振り下ろす** → その楽器が鳴る。
   - まず鳴らない/鳴りすぎる場合は STEP 13 で感度調整。
   - キーボード **D / F / J / K** でも各パッドを鳴らせる(動作確認用)。
4. ▸ **スペースキー** を押す → BGMが流れ、ノーツが各パッドへ落ちてくる。
5. ノーツがパッドに重なる瞬間に手で叩く → **PERFECT / GOOD / MISS** と
   スコア・コンボが表示される。

☑ ゴール: 手を振ると楽器が鳴り、スペース後はリズムに合わせて判定が出る。

---

## STEP 13. 感度・タイミングの調整(うまくいかない時)

再生中でも Inspector の値は変えられる(※再生を止めると戻るので、
良い値が決まったら**再生を止めてから**同じ値を入れ直す)。

- **手を振っても鳴らない** → HandHitDetector の **Motion Threshold を下げる**
  (0.06 → 0.03 など)。パッドを大きくするのも有効。
- **勝手に鳴る/鳴りすぎる** → Motion Threshold を上げる(0.06 → 0.10)。
  背景が動く物(窓の外など)を避け、明るく静かな場所で。
- **同じ手振りで連発する** → Refractory Sec を上げる(0.25 → 0.35)。
- **動作が重い/カクつく** → Sample Step を上げる(6 → 10)。
- **判定が渋い/ズレる** → JudgeManager の Good Window を広げる(0.12 → 0.18)。
  それでもズレるなら Conductor の Song Offset を ±0.05 ずつ調整。
- **パッドの数を変えたい** → GameManager の Instrument Sounds の要素数を増減。
  (音の数=パッドの数。増やすなら Sounds に音を足す)

---

## STEP 14. シーンを保存

1. ▸ **Cmd + S** でシーンを保存(初回は名前を聞かれる→ `Main` などで保存)。
2. 次回このシーンを開けば続きから遊べる。

---

## つまづいたら
- Console(下)に**赤エラー**が出たら、その文言を控えて質問してください。
- 「どこかの欄が None のまま」→ STEP 10 に戻って埋める(未接続が原因の大半)。
- カメラが映らない → STEP 11 の権限を確認。
