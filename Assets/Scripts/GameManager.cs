using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 全体の司令塔。
/// 起動時に「画面上の仮想楽器パッド」を自動で並べる。
/// カメラの前で手を振ってパッドを叩くと楽器音が鳴り、
/// スペースキーで曲が始まるとノーツがリズムに合わせて落ちてくる。
/// (手検出＝HandHitDetector。キーボード D/F/J/K はテスト用の予備入力)
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public enum StartMode
    {
        VirtualRow,          // 画面に仮想楽器を横一列で自動配置
        PlaceOnRealObjects,  // ★案Z本命★ カメラ映像の実物をクリックしてパッドを置く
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
    public ObjectDetector objectDetector;

    [Header("譜面")]
    [Tooltip("Resources/Beatmaps/ 内のファイル名(拡張子なし)")]
    public string beatmapName = "demo";

    [Header("仮想楽器の並び")]
    [Tooltip("画面の高さ方向でパッドを置く位置(0=下,1=上)。手が届きやすい下寄りが◎")]
    [Range(0f, 1f)] public float padRowY = 0.35f;

    [Header("楽器音(叩いたとき鳴る音)。パッド0,1,2,...の順で割当")]
    public AudioClip[] instrumentSounds;
    public string[] instrumentNames = { "Drum", "Cymbal", "Piano", "Bass" };

    [Header("入力キー(パッド0,1,2,3 に対応・テスト用の予備)")]
    public KeyCode[] padKeys = { KeyCode.D, KeyCode.F, KeyCode.J, KeyCode.K };

    private readonly List<Pad> _pads = new List<Pad>();
    private bool _playing;

    public int PadCount => _pads.Count;
    public Pad GetPad(int index) =>
        (index >= 0 && index < _pads.Count) ? _pads[index] : null;

    void Awake() { Instance = this; }

    void Start()
    {
        if (startMode == StartMode.VirtualRow)
        {
            BuildVirtualPads();
            ui?.ShowMessage("Press Space to start. Try hands/keys first.");
        }
        else
        {
            PromptNextPlacement();   // 実物をクリックして置いてもらう
        }
    }

    /// <summary>実物配置モードの案内文を出す。</summary>
    private void PromptNextPlacement()
    {
        int placed = _pads.Count;
        int total = instrumentSounds != null ? instrumentSounds.Length : 0;
        if (placed < total)
        {
            string name = placed < instrumentNames.Length ? instrumentNames[placed] : $"Inst{placed}";
            ui?.ShowMessage($"Click the real object to assign {name} ({placed}/{total})");
        }
        else
        {
            ui?.ShowMessage("Setup complete! Press Space to start.");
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

        Pad pad = go.GetComponent<Pad>();
        pad.padIndex = i;
        pad.instrumentSound = instrumentSounds[i];
        pad.instrumentName = i < instrumentNames.Length ? instrumentNames[i] : $"Inst{i}";
        _pads.Add(pad);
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

        Pad pad = go.GetComponent<Pad>();
        pad.padIndex = i;
        pad.instrumentSound = instrumentSounds[i];
        pad.instrumentName = i < instrumentNames.Length ? instrumentNames[i] : $"Inst{i}";
        _pads.Add(pad);
    }

    /// <summary>楽器音の数だけ、画面に横一列で仮想楽器パッドを並べる。</summary>
    private void BuildVirtualPads()
    {
        int n = instrumentSounds != null ? instrumentSounds.Length : 0;
        if (n == 0) { Debug.LogWarning("instrumentSounds が空です。楽器音を割り当ててください。"); return; }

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
            pad.instrumentSound = instrumentSounds[i];
            pad.instrumentName = i < instrumentNames.Length ? instrumentNames[i] : $"Inst{i}";
            _pads.Add(pad);
        }
    }

    void Update()
    {
        // 実物配置モード: 曲開始前はクリックで実物の位置にパッドを置く
               // 実物配置モード: 曲開始前はクリックしたBBOXを楽器として登録する
        if (!_playing && startMode == StartMode.PlaceOnRealObjects &&
            _pads.Count < (instrumentSounds != null ? instrumentSounds.Length : 0) &&
            Input.GetMouseButtonDown(0))
        {
            if (objectDetector != null &&
                objectDetector.TryGetDetectionAtScreenPoint(Input.mousePosition, out ObjectDetector.Detection detection))
            {
                PlacePadAtDetection(detection);
                PromptNextPlacement();
            }
            else
            {
                ui?.ShowMessage("Click inside a detected object box.");
            }
        }

        // 曲を始める前でも、叩けば音は鳴る(楽器のお試し演奏ができる)
        if (!_playing && Input.GetKeyDown(KeyCode.Space) && _pads.Count > 0)
            StartPlaying();

        // 予備入力: キーボードでパッドを叩く(手検出が不調なときの確認用)
        for (int i = 0; i < padKeys.Length && i < _pads.Count; i++)
        {
            if (Input.GetKeyDown(padKeys[i]))
                judge.OnHit(i);
        }
    }

    private void StartPlaying()
    {
        Beatmap map = LoadBeatmap(beatmapName);
        if (map == null) { Debug.LogError("譜面が読み込めません: " + beatmapName); return; }

        conductor.bpm = map.bpm;
        conductor.songOffset = map.offset;
        spawner.Setup(map);

        AudioClip bgm = Resources.Load<AudioClip>("Sounds/" + map.audioClip);
        if (bgm != null) conductor.StartSong(bgm);
        else Debug.LogWarning("BGMが見つかりません: Sounds/" + map.audioClip + "(無音で進行します)");

        ui?.ShowMessage("");   // 案内を消す
        _playing = true;
    }

    private Beatmap LoadBeatmap(string name)
    {
        TextAsset json = Resources.Load<TextAsset>("Beatmaps/" + name);
        if (json == null) return null;
        return JsonUtility.FromJson<Beatmap>(json.text);
    }
}
