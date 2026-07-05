using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 全体の司令塔。
/// 起動時に譜面(と曲)を読み込み、「画面上の仮想楽器パッド」を自動で並べる。
/// カメラの前で手を振ってパッドを叩くと楽器音が鳴り、スペースキーで曲開始。
///
/// v2:
///  - songforge.py が生成した譜面はステム分離済み → 演奏パート(drums/bass)は
///    音量を下げて再生し、叩くと曲から抽出した実音が鳴る=プレイヤーが奏者になる
///  - Tabで曲切替、曲が終わるとリザルト、Rでリトライ
///
/// v2.1(楽器選択・部分配置):
///  - パッドは「楽器index(0..n-1)」で管理し、置いていない楽器のスロットは空(null)。
///    → 未配置楽器のノーツは NoteSpawner が自動でスキップ(=使わない楽器は流れない)。
///  - 実物/AI配置モードでは数字キー 1〜n で「次に置く楽器」を選び、
///    物体をクリック(または[Enter])でその楽器を割り当てる。
///  - パッドが1つ以上あれば[Space]で開始できる(4つそろえる必要はない)。
///  - 人(person)は ObjectDetector 側で除外済みなので楽器にならない。
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public enum StartMode
    {
        VirtualRow,          // 画面に仮想楽器を横一列で自動配置
        PlaceOnRealObjects,  // カメラ映像の実物をクリックしてパッドを置く
        DetectObjects,       // ★M2★ AIが検出した実物に [Enter]/クリック でパッドを配置
    }

    [Header("モード")]
    [Tooltip("VirtualRow=仮想楽器を自動配置 / PlaceOnRealObjects=実物の位置にクリックで配置")]
    public StartMode startMode = StartMode.VirtualRow;

    [Header("参照")]
    public Conductor conductor;
    public NoteSpawner spawner;
    public JudgeManager judge;
    public ScoreUI ui;
    public RectTransform padLayer;     // パッドを置く親(Canvas上の全画面パネル)
    public GameObject padPrefab;       // Pad付きプレハブ
    [Tooltip("DetectObjectsモードで使うAI検出器(RoomBeats/Add YOLO Detector で自動設定)")]
    public ObjectDetector detector;

    [Header("譜面")]
    [Tooltip("Resources/Beatmaps/ 内のファイル名(拡張子なし)。Tabで切替")]
    public string[] beatmapChoices = { "funky", "electro", "demo" };
    public int beatmapIndex = 0;

    [Header("仮想楽器の並び")]
    [Tooltip("画面の高さ方向でパッドを置く位置(0=下,1=上)。手が届きやすい下寄りが◎")]
    [Range(0f, 1f)] public float padRowY = 0.35f;

    [Header("既定の楽器音(譜面にヒット音が無いときの予備)")]
    public AudioClip[] instrumentSounds;
    public string[] instrumentNames = { "Drum", "Cymbal", "Piano", "Bass" };

    [Header("入力キー(パッド0,1,2,3 に対応・テスト用の予備)")]
    public KeyCode[] padKeys = { KeyCode.D, KeyCode.F, KeyCode.J, KeyCode.K };

    // 楽器index(0..n-1)→配置済みパッド。置いていない楽器は null。
    private Pad[] _padByInstrument;
    private int _selectedInstrument;   // 次に置く楽器のindex(配置モードで数字キーで選ぶ)
    private Beatmap _map;
    private AudioClip[] _padSounds;    // 実際にパッドへ割り当てる音(曲由来 or 既定)
    private string[] _padNames;
    private bool _playing;
    private bool _ended;

    // 譜面の楽器スロット数(未配置スロットも含む)。各種ループの上限に使う。
    public int PadCount => _padByInstrument != null ? _padByInstrument.Length : 0;

    // 楽器indexでパッドを引く。置いていなければ null(→ノーツも出ない)。
    public Pad GetPad(int index) =>
        (_padByInstrument != null && index >= 0 && index < _padByInstrument.Length)
            ? _padByInstrument[index] : null;

    public float ApproachTime => _map != null ? _map.approachTime : 2f;

    void Awake() { Instance = this; }

    void Start()
    {
        LoadCurrentBeatmap();

        if (startMode == StartMode.VirtualRow)
        {
            BuildVirtualPads();
            ShowStartMessage();
        }
        else if (startMode == StartMode.DetectObjects)
        {
            if (detector == null) detector = FindAnyObjectByType<ObjectDetector>();
            _selectedInstrument = 0;
            ShowPlacementHint("AI detecting... ");
        }
        else // PlaceOnRealObjects
        {
            _selectedInstrument = 0;
            ShowPlacementHint();
        }
    }

    /// <summary>いま配置済みのパッド数。</summary>
    private int PlacedCount()
    {
        if (_padByInstrument == null) return 0;
        int c = 0;
        foreach (var p in _padByInstrument) if (p != null) c++;
        return c;
    }

    private string InstrName(int i) =>
        (_padNames != null && i >= 0 && i < _padNames.Length) ? _padNames[i] : $"Inst{i}";

    /// <summary>譜面を読み込み、パッドの名前と音(曲から抽出したヒット音)を決める。</summary>
    private void LoadCurrentBeatmap()
    {
        string name = beatmapChoices[Mathf.Clamp(beatmapIndex, 0, beatmapChoices.Length - 1)];
        _map = LoadBeatmap(name);
        if (_map == null)
        {
            // 見つからない曲はスキップして demo にフォールバック
            Debug.LogWarning($"譜面が見つかりません: {name} → demo を使います");
            _map = LoadBeatmap("demo");
        }

        int n = Mathf.Max(
            _map != null && _map.padNames != null && _map.padNames.Length > 0
                ? _map.padNames.Length : 0,
            instrumentSounds != null ? instrumentSounds.Length : 0);
        if (n == 0) n = 4;

        _padSounds = new AudioClip[n];
        _padNames = new string[n];
        for (int i = 0; i < n; i++)
        {
            AudioClip clip = null;
            // 曲から抽出した実音(hit_padN)があれば最優先で使う
            if (_map != null && !string.IsNullOrEmpty(_map.songFolder) &&
                _map.hitSounds != null && i < _map.hitSounds.Length &&
                !string.IsNullOrEmpty(_map.hitSounds[i]))
            {
                clip = Resources.Load<AudioClip>(_map.songFolder + "/" + _map.hitSounds[i]);
            }
            if (clip == null && instrumentSounds != null && instrumentSounds.Length > 0)
                clip = instrumentSounds[i % instrumentSounds.Length];
            _padSounds[i] = clip;

            _padNames[i] = _map != null && _map.padNames != null && i < _map.padNames.Length
                ? _map.padNames[i]
                : (i < instrumentNames.Length ? instrumentNames[i] : $"Inst{i}");
        }

        // 楽器スロット配列を用意(曲切替で数が変わっても既存の配置は保つ)
        if (_padByInstrument == null || _padByInstrument.Length != n)
        {
            var old = _padByInstrument;
            _padByInstrument = new Pad[n];
            if (old != null)
                for (int i = 0; i < old.Length && i < n; i++) _padByInstrument[i] = old[i];
        }

        // 既存パッドの音・名前を新しい曲のものへ差し替える(曲切替時)
        for (int i = 0; i < n; i++)
        {
            Pad pad = _padByInstrument[i];
            if (pad == null) continue;
            pad.instrumentSound = _padSounds[i];
            pad.instrumentName = _padNames[i];
            if (pad.label != null) pad.label.text = _padNames[i];
        }
    }

    private void ShowStartMessage()
    {
        string song = _map != null ? _map.songName : "?";
        ui?.ShowMessage($"♪ {song}   [Space] Start  [Tab] Switch song");
    }

    /// <summary>配置モードの案内(選択中の楽器・操作・開始可否)を出す。</summary>
    private void ShowPlacementHint(string prefix = "")
    {
        int n = _padSounds != null ? _padSounds.Length : 0;
        int placed = PlacedCount();
        string sel = InstrName(_selectedInstrument);
        string keys = n > 0 ? $"[1-{n}]" : "";
        string act = startMode == StartMode.DetectObjects ? "click a box or [Enter]" : "click object";
        string canStart = placed > 0 ? "  [Space] Start" : "";
        ui?.ShowMessage($"{prefix}{keys} pick instrument ▶{sel}   ({act} to place)   {placed}/{n} set{canStart}");
    }

    /// <summary>数字キー 1〜n で「次に置く楽器」を選ぶ。</summary>
    private void HandleInstrumentSelectionKeys()
    {
        int n = _padSounds != null ? _padSounds.Length : 0;
        for (int k = 0; k < n && k < 9; k++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k))
            {
                _selectedInstrument = k;
                ShowPlacementHint($"▶ {InstrName(k)} selected. ");
                break;
            }
        }
    }

    /// <summary>次の未配置楽器へ選択を進める(全部置いてあれば据え置き=次クリックで上書き)。</summary>
    private void AdvanceSelectionToUnplaced()
    {
        int n = _padByInstrument != null ? _padByInstrument.Length : 0;
        if (n == 0) return;
        for (int off = 1; off <= n; off++)
        {
            int idx = (_selectedInstrument + off) % n;
            if (_padByInstrument[idx] == null) { _selectedInstrument = idx; return; }
        }
    }

    /// <summary>
    /// 指定した楽器を、画面位置(=実物やクリック位置)に配置する。
    /// 既にその楽器を置いていたら古いパッドを消して置き直す(=楽器を選び直せる)。
    /// size>1 のときはパッドをその大きさ(BBOX)に合わせる。ラベルは楽器名のみ(YOLOの物体名は出さない)。
    /// </summary>
    private Pad PlacePad(int instrument, Vector2 screenPos, Vector2 size)
    {
        if (_padByInstrument == null || instrument < 0 || instrument >= _padByInstrument.Length)
            return null;

        // 同じ楽器が既にあるなら差し替え(古いパッドを破棄)
        if (_padByInstrument[instrument] != null)
        {
            Destroy(_padByInstrument[instrument].gameObject);
            _padByInstrument[instrument] = null;
        }

        GameObject go = Instantiate(padPrefab, padLayer);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            padLayer, screenPos, null, out Vector2 local);
        rect.anchoredPosition = local;
        if (size.x > 1f && size.y > 1f) rect.sizeDelta = size * 0.75f;

        Pad pad = go.GetComponent<Pad>();
        pad.padIndex = instrument;
        pad.instrumentSound = _padSounds[instrument];
        pad.instrumentName = _padNames[instrument];   // 楽器名のみ(YOLOの物体名は出さない)
        if (pad.label != null) pad.label.text = pad.instrumentName;

        _padByInstrument[instrument] = pad;
        return pad;
    }

    /// <summary>
    /// ★AI配置の確定★ [Enter] で、選択中の楽器を「まだパッドが無い一番大きい物体」に割り当てる。
    /// 人(person)は検出器側で除外済み。押すたびに1つずつ置ける(全部そろえなくてよい)。
    /// </summary>
    private void ConfirmDetections()
    {
        if (detector == null) detector = FindAnyObjectByType<ObjectDetector>();
        if (detector == null || detector.Detections.Count == 0)
        {
            ui?.ShowMessage("Nothing detected yet. Show an object to the camera and press [Enter].");
            return;
        }

        ObjectDetector.Detection chosen = default;
        bool found = false;
        float bestArea = -1f;
        foreach (var d in detector.Detections)
        {
            if (d.label == "person") continue;               // 念のため二重で除外
            if (OverlapsExistingPad(d.screen, d.size)) continue; // 既に置いた物体は避ける
            float area = d.size.x * d.size.y;
            if (area > bestArea) { bestArea = area; chosen = d; found = true; }
        }

        if (!found)
        {
            ui?.ShowMessage("No new object to assign (show another object).");
            return;
        }

        int placedInstr = _selectedInstrument;
        PlacePad(_selectedInstrument, chosen.screen, chosen.size);
        AdvanceSelectionToUnplaced();
        ShowPlacementHint($"{InstrName(placedInstr)} placed. ");
    }

    /// <summary>指定位置が、配置済みパッドのどれかと重なっているか。</summary>
    private bool OverlapsExistingPad(Vector2 screen, Vector2 size)
    {
        if (_padByInstrument == null) return false;
        foreach (var pad in _padByInstrument)
        {
            if (pad == null) continue;
            Rect r = pad.GetNormalizedScreenRect();
            Vector2 c = new Vector2((r.xMin + r.xMax) * 0.5f * Screen.width,
                                    (r.yMin + r.yMax) * 0.5f * Screen.height);
            if (Vector2.Distance(c, screen) < Mathf.Max(size.x, size.y) * 0.5f) return true;
        }
        return false;
    }

    /// <summary>楽器音の数だけ、画面に横一列で仮想楽器パッドを並べる(VirtualRowモード)。</summary>
    private void BuildVirtualPads()
    {
        int n = _padSounds != null ? _padSounds.Length : 0;
        if (n == 0) { Debug.LogWarning("パッドに割り当てる音がありません。"); return; }

        for (int i = 0; i < n; i++)
        {
            GameObject go = Instantiate(padPrefab, padLayer);
            RectTransform rect = go.GetComponent<RectTransform>();

            // 正規化位置(横に等間隔、指定の高さ)にアンカーで配置 → 解像度に依存しない
            float nx = (i + 1f) / (n + 1f);
            rect.anchorMin = rect.anchorMax = new Vector2(nx, padRowY);
            rect.anchoredPosition = Vector2.zero;

            Pad pad = go.GetComponent<Pad>();
            pad.padIndex = i;
            pad.instrumentSound = _padSounds[i];
            pad.instrumentName = _padNames[i];
            if (pad.label != null) pad.label.text = _padNames[i];
            _padByInstrument[i] = pad;
        }
    }

    void Update()
    {
        bool placement = startMode == StartMode.PlaceOnRealObjects || startMode == StartMode.DetectObjects;

        // --- 配置モード(曲開始前):楽器選択と配置 ---
        if (!_playing && placement)
        {
            HandleInstrumentSelectionKeys();

            // クリックで、選択中の楽器を配置(検出BBOX内なら物体名も併記)
            if (Input.GetMouseButtonDown(0))
            {
                if (detector == null) detector = FindAnyObjectByType<ObjectDetector>();
                if (detector != null &&
                    detector.TryGetDetectionAtScreenPoint(Input.mousePosition, out ObjectDetector.Detection det))
                {
                    PlacePad(_selectedInstrument, det.screen, det.size);
                    AdvanceSelectionToUnplaced();
                    ShowPlacementHint();
                }
                else if (startMode == StartMode.PlaceOnRealObjects && detector != null)
                {
                    ui?.ShowMessage("Click inside a detected object box.");
                }
                else
                {
                    PlacePad(_selectedInstrument, Input.mousePosition, Vector2.zero);
                    AdvanceSelectionToUnplaced();
                    ShowPlacementHint();
                }
            }

            // [Enter]: 選択中の楽器を一番大きい未使用の検出物体に割り当てる
            if (startMode == StartMode.DetectObjects &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                ConfirmDetections();
            }
        }

        // 曲切替(開始前のみ)
        if (!_playing && Input.GetKeyDown(KeyCode.Tab))
        {
            beatmapIndex = (beatmapIndex + 1) % beatmapChoices.Length;
            LoadCurrentBeatmap();
            if (placement) ShowPlacementHint(); else ShowStartMessage();
        }

        // 曲を始める(パッドが1つ以上あればOK。開始前でも叩けば音は鳴る=お試し演奏)
        if (!_playing && Input.GetKeyDown(KeyCode.Space) && PlacedCount() > 0)
            StartPlaying();

        // 曲終了 → リザルト
        if (_playing && !_ended && conductor != null && conductor.IsFinished)
            EndSong();

        // R でリトライ(いつでも)
        if (Input.GetKeyDown(KeyCode.R) && (_playing || _ended))
            ResetGame();

        // 予備入力: キーボードでパッドを叩く(手検出が不調なときの確認用)
        // padKeys[i] は楽器index i に対応。未配置の楽器は GetPad が null なので何も起きない。
        for (int i = 0; i < padKeys.Length && i < PadCount; i++)
        {
            if (Input.GetKeyDown(padKeys[i]))
                judge.OnHit(i);
        }
    }

    private void StartPlaying()
    {
        if (_map == null) { Debug.LogError("譜面が読み込めていません"); return; }
        if (detector != null) detector.StopAndHide();   // 演奏中は推論を止めてフレームレート確保

        conductor.bpm = _map.bpm;
        conductor.songOffset = _map.offset;
        spawner.Setup(_map);

        // ステムがあれば全部同時に再生(演奏パートは音量ダウン=プレイヤーが埋める)
        var clips = new List<AudioClip>();
        var volumes = new List<float>();
        if (_map.stems != null && _map.stems.Count > 0 && !string.IsNullOrEmpty(_map.songFolder))
        {
            foreach (var stem in _map.stems)
            {
                var clip = Resources.Load<AudioClip>(_map.songFolder + "/" + stem.file);
                if (clip == null) { Debug.LogWarning("ステムが見つかりません: " + stem.file); continue; }
                clips.Add(clip);
                volumes.Add(stem.volume);
            }
        }
        if (clips.Count == 0 && !string.IsNullOrEmpty(_map.audioClip))
        {
            var bgm = Resources.Load<AudioClip>("Sounds/" + _map.audioClip);
            if (bgm != null) { clips.Add(bgm); volumes.Add(1f); }
        }

        if (clips.Count > 0)
            conductor.StartStems(clips.ToArray(), volumes.ToArray());
        else
            Debug.LogWarning("再生できる音がありません(無音で進行します)");

        ui?.ShowMessage("");   // 案内を消す
        _playing = true;
        _ended = false;
    }

    private void EndSong()
    {
        _ended = true;
        _playing = false;
        conductor.StopSong();
        ui?.ShowResult(judge.Score, judge.MaxCombo,
            judge.GetCount(Judgement.Perfect), judge.GetCount(Judgement.Great),
            judge.GetCount(Judgement.Good), judge.GetCount(Judgement.Miss),
            judge.Accuracy01);
    }

    /// <summary>曲・ノーツ・スコアを初期状態に戻す(パッド配置は保持)。</summary>
    private void ResetGame()
    {
        conductor.StopSong();
        spawner.Clear();
        judge.ResetStats();
        ui?.HideResult();
        _playing = false;
        _ended = false;
        ShowStartMessage();
    }

    private Beatmap LoadBeatmap(string name)
    {
        TextAsset json = Resources.Load<TextAsset>("Beatmaps/" + name);
        if (json == null) return null;
        return JsonUtility.FromJson<Beatmap>(json.text);
    }
}
