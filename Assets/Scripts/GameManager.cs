using System.Collections.Generic;
using System.Linq;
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
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public enum StartMode
    {
        VirtualRow,          // 画面に仮想楽器を横一列で自動配置
        PlaceOnRealObjects,  // カメラ映像の実物をクリックしてパッドを置く
        DetectObjects,       // ★M2★ AIが検出した実物に [Enter] でパッドを確定配置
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

    private readonly List<Pad> _pads = new List<Pad>();
    private Beatmap _map;
    private AudioClip[] _padSounds;    // 実際にパッドへ割り当てる音(曲由来 or 既定)
    private string[] _padNames;
    private bool _playing;
    private bool _ended;

    public int PadCount => _pads.Count;
    public Pad GetPad(int index) =>
        (index >= 0 && index < _pads.Count) ? _pads[index] : null;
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
            ui?.ShowMessage("AI is detecting objects... Press [Enter] to place pads (or click a box to assign one)");
        }
        else
        {
            PromptNextPlacement();   // 実物をクリックして置いてもらう
        }
    }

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

        // 既存パッドがあれば名前と音を差し替える(曲切替時)
        for (int i = 0; i < _pads.Count && i < n; i++)
        {
            _pads[i].instrumentSound = _padSounds[i];
            _pads[i].instrumentName = _padNames[i];
            if (_pads[i].label != null) _pads[i].label.text = _padNames[i];
        }
    }

    private void ShowStartMessage()
    {
        string song = _map != null ? _map.songName : "?";
        ui?.ShowMessage($"♪ {song}   [Space] Start  [Tab] Switch song");
    }

    /// <summary>実物配置モードの案内文を出す。</summary>
    private void PromptNextPlacement()
    {
        int placed = _pads.Count;
        int total = _padSounds != null ? _padSounds.Length : 0;
        if (placed < total)
        {
            string name = placed < _padNames.Length ? _padNames[placed] : $"Inst{placed}";
            ui?.ShowMessage($"Click the real object to assign {name} ({placed}/{total})");
        }
        else
        {
            ShowStartMessage();
        }
    }

    /// <summary>クリックした画面位置(=実物の位置)にパッドを1つ置く。</summary>
    private void PlacePadAtScreen(Vector3 screenPos)
    {
        int i = _pads.Count;
        GameObject go = Instantiate(padPrefab, padLayer);
        RectTransform rect = go.GetComponent<RectTransform>();

        // クリックしたスクリーン座標を padLayer のローカル座標へ変換して配置
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            padLayer, screenPos, null, out Vector2 local);
        rect.anchoredPosition = local;

        SetupPad(go, i);
    }

    /// <summary>クリックされたBBOXの位置とサイズに合わせてパッドを1つ置く。</summary>
    private void PlacePadAtDetection(ObjectDetector.Detection detection)
    {
        int i = _pads.Count;
        GameObject go = Instantiate(padPrefab, padLayer);
        RectTransform rect = go.GetComponent<RectTransform>();

        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            padLayer, detection.screen, null, out Vector2 local);
        rect.anchoredPosition = local;
        rect.sizeDelta = detection.size * 0.75f;

        SetupPad(go, i);
        Pad pad = _pads[_pads.Count - 1];
        pad.instrumentName = $"{detection.label}\n♪{pad.instrumentName}";   // 物体名+楽器名を表示
    }

    /// <summary>
    /// ★M2の確定★ いまAIが検出している物体を(大きい順に)パッドとして採用する。
    /// 人(person)は除外し、重なっている枠はまとめる。全部置けたら推論を止めて演奏を軽くする。
    /// </summary>
    private void ConfirmDetections()
    {
        if (detector == null) detector = FindAnyObjectByType<ObjectDetector>();
        int total = _padSounds != null ? _padSounds.Length : 0;
        int want = total - _pads.Count;
        if (want <= 0) { ShowStartMessage(); return; }
        if (detector == null || detector.Detections.Count == 0)
        {
            ui?.ShowMessage("Nothing detected yet. Show objects to the camera and press [Enter] again.");
            return;
        }

        var picked = new List<ObjectDetector.Detection>();
        foreach (var d in detector.Detections.OrderByDescending(x => x.size.x * x.size.y))
        {
            if (picked.Count >= want) break;
            if (d.label == "person") continue;   // プレイヤー自身は楽器にしない
            bool overlaps = picked.Any(p =>
                Vector2.Distance(p.screen, d.screen) < (p.size.x + d.size.x) * 0.4f);
            if (!overlaps) picked.Add(d);
        }
        if (picked.Count == 0)
        {
            ui?.ShowMessage("No usable objects found (show something other than a person).");
            return;
        }

        var assigned = new List<string>();
        foreach (var d in picked)
        {
            PlacePadAtScreen(new Vector3(d.screen.x, d.screen.y, 0f));
            Pad pad = _pads[_pads.Count - 1];
            pad.instrumentName = $"{d.label}\n♪{pad.instrumentName}";   // 物体名+楽器名を表示
            assigned.Add($"{d.label}→{_padNames[_pads.Count - 1]}");
        }

        if (_pads.Count >= total)
        {
            detector.StopAndHide();   // 全パッド確定 → 推論停止(演奏中は軽く)
            ui?.ShowMessage($"Assigned: {string.Join(" / ", assigned)}   [Space] Start");
        }
        else
        {
            ui?.ShowMessage($"Assigned: {string.Join(" / ", assigned)} ({total - _pads.Count} left: [Enter] again or click)");
        }
    }

    /// <summary>楽器音の数だけ、画面に横一列で仮想楽器パッドを並べる。</summary>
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

            SetupPad(go, i);
        }
    }

    private void SetupPad(GameObject go, int i)
    {
        Pad pad = go.GetComponent<Pad>();
        pad.padIndex = i;
        pad.instrumentSound = _padSounds[i];
        pad.instrumentName = _padNames[i];
        _pads.Add(pad);
    }

    void Update()
    {
        // 実物配置モード(手動クリック/AI検出どちらでも): 曲開始前はクリックで実物の位置にパッドを置ける
        // クリック位置が検出BBOXの中なら、その物体を楽器として登録しパッドをBBOXサイズに合わせる
        bool placement = startMode == StartMode.PlaceOnRealObjects || startMode == StartMode.DetectObjects;
        if (!_playing && placement &&
            _pads.Count < (_padSounds != null ? _padSounds.Length : 0) &&
            Input.GetMouseButtonDown(0))
        {
            if (detector == null) detector = FindAnyObjectByType<ObjectDetector>();
            if (detector != null &&
                detector.TryGetDetectionAtScreenPoint(Input.mousePosition, out ObjectDetector.Detection detection))
            {
                PlacePadAtDetection(detection);
                PromptNextPlacement();
            }
            else if (startMode == StartMode.PlaceOnRealObjects && detector != null)
            {
                // 検出器がある場合、BBOX外のクリックでは割り当てない
                ui?.ShowMessage("Click inside a detected object box.");
            }
            else
            {
                PlacePadAtScreen(Input.mousePosition);
                PromptNextPlacement();
            }
        }

        // ★M2の確定操作★ AI検出モード: Enterでいま検出中の物体をパッドとして確定
        if (!_playing && startMode == StartMode.DetectObjects &&
            (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            ConfirmDetections();
        }

        // 曲切替(開始前のみ)
        if (!_playing && Input.GetKeyDown(KeyCode.Tab))
        {
            beatmapIndex = (beatmapIndex + 1) % beatmapChoices.Length;
            LoadCurrentBeatmap();
            ShowStartMessage();
        }

        // 曲を始める前でも、叩けば音は鳴る(楽器のお試し演奏ができる)
        if (!_playing && Input.GetKeyDown(KeyCode.Space) && _pads.Count > 0)
            StartPlaying();

        // 曲終了 → リザルト
        if (_playing && !_ended && conductor != null && conductor.IsFinished)
            EndSong();

        // R でリトライ(いつでも)
        if (Input.GetKeyDown(KeyCode.R) && (_playing || _ended))
            ResetGame();

        // 予備入力: キーボードでパッドを叩く(手検出が不調なときの確認用)
        for (int i = 0; i < padKeys.Length && i < _pads.Count; i++)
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
