using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// ★マイルストーン1★ YOLOでWebカメラ映像から物体を検出する。
/// 検出結果は画面に枠＋名前で表示し、Consoleにもログを出す。
/// (Unity公式 unity/inference-engine-yolo の RunYOLO.cs をベースに、
///  入力をWebカメラに、出力を画面枠＋Detectionsリストに変更)
///
/// 使い方:
///  1) 空のGameObjectを作り、このスクリプトを貼る
///  2) Model Asset に yolov8n、Classes Asset に classes、Webcam に Background を割り当て
///  3) ▶ 実行 → 映った物に枠と名前が出る/Consoleに検出ログ
///  ※ 鏡像表示(Mirror ON)でも枠は自動で左右補正される
/// </summary>
public class ObjectDetector : MonoBehaviour
{
    [Header("必須:Inspectorで割り当て")]
    public ModelAsset modelAsset;      // yolov8n.onnx
    public TextAsset classesAsset;     // classes.txt
    public WebcamBackground webcam;    // 背景のカメラ

    [Header("検出パラメータ")]
    [Range(0f, 1f)] public float scoreThreshold = 0.5f;
    [Range(0f, 1f)] public float iouThreshold = 0.5f;
    [Tooltip("何フレームに1回推論するか(大きいほど軽い)")]
    public int runEveryNFrames = 30;

    [Tooltip("OFFにするとYOLO推論を止める。配置完了後はOFFにする")]
    public bool detectionEnabled = true;

    [Tooltip("人(person)を検出結果から除外する。楽器に割り当てられず、枠も出ない")]
    public bool ignorePerson = true;

    public bool drawDebugBoxes = true;
    [Tooltip("処理方式。重い/固まる時は GPUPixel や CPU に変えて試す")]
    public BackendType backend = BackendType.GPUCompute;

    /// <summary>直近の検出結果(他スクリプトが参照)。screen=画面ピクセル座標(y上向き)。</summary>
    public struct Detection { public Vector2 screen; public Vector2 size; public string label; }
    public List<Detection> Detections { get; private set; } = new List<Detection>();

    /// <summary>
    /// クリックした画面位置が、現在検出されているBBOXの中に入っているか調べる。
    /// 入っていれば、そのDetectionを返す。
    /// </summary>
    public bool TryGetDetectionAtScreenPoint(Vector2 screenPoint, out Detection detection)
    {
        for (int i = 0; i < Detections.Count; i++)
        {
            Detection d = Detections[i];

            float left = d.screen.x - d.size.x * 0.5f;
            float right = d.screen.x + d.size.x * 0.5f;
            float bottom = d.screen.y - d.size.y * 0.5f;
            float top = d.screen.y + d.size.y * 0.5f;

            if (screenPoint.x >= left && screenPoint.x <= right &&
                screenPoint.y >= bottom && screenPoint.y <= top)
            {
                detection = d;
                return true;
            }
        }

        detection = default;
        return false;
    }

    const int W = 640, H = 640;

    private Worker _worker;
    private string[] _labels;
    private RenderTexture _rt;
    private Tensor<float> _centersToCorners;
    private int _frame;

    private RectTransform _debugLayer;
    private readonly List<GameObject> _boxPool = new List<GameObject>();

    // 非同期推論の状態
    private bool _pending;
    private Tensor<float> _coordsOut;
    private Tensor<int> _idsOut;
    private int _readbackFails;   // GPU読み出しの連続失敗回数(3回でCPUへ切替)

    void Start()
    {
        if (modelAsset == null || classesAsset == null)
        {
            Debug.LogError("[ObjectDetector] modelAsset か classesAsset が未設定です。");
            enabled = false;
            return;
        }
        if (webcam == null) webcam = FindAnyObjectByType<WebcamBackground>();

        _labels = classesAsset.text.Split('\n');
        for (int i = 0; i < _labels.Length; i++) _labels[i] = _labels[i].Trim();

        LoadModel();
        _rt = new RenderTexture(W, H, 0);
        if (drawDebugBoxes) CreateDebugLayer();
        Debug.Log("[ObjectDetector] 準備完了。カメラに物を映してください。");
    }

    void LoadModel()
    {
        var model = ModelLoader.Load(modelAsset);

        _centersToCorners?.Dispose();   // バックエンド切替による再ロード時のリーク防止
        _centersToCorners = new Tensor<float>(new TensorShape(4, 4), new float[]
        {
            1, 0, 1, 0,
            0, 1, 0, 1,
            -0.5f, 0, 0.5f, 0,
            0, -0.5f, 0, 0.5f
        });

        var graph = new FunctionalGraph();
        var inputs = graph.AddInputs(model);
        var output = Functional.Forward(model, inputs)[0];          // (1,84,8400)
        var boxCoords = output[0, 0..4, ..].Transpose(0, 1);        // (8400,4)
        var allScores = output[0, 4.., ..];                         // (80,8400)
        var scores = Functional.ReduceMax(allScores, 0);            // (8400)
        var classIDs = Functional.ArgMax(allScores, 0);             // (8400)
        var boxCorners = Functional.MatMul(boxCoords, Functional.Constant(_centersToCorners));
        var indices = Functional.NMS(boxCorners, scores, iouThreshold, scoreThreshold);
        var coords = Functional.IndexSelect(boxCoords, 0, indices); // (N,4)
        var labelIDs = Functional.IndexSelect(classIDs, 0, indices);// (N)

        _worker = new Worker(graph.Compile(coords, labelIDs), backend);
    }

    /// <summary>検出を停止してデバッグ枠も隠す(パッド確定後・演奏中用)。</summary>
    public void StopAndHide()
    {
        enabled = false;
        if (_debugLayer != null) _debugLayer.gameObject.SetActive(false);
    }

    void Update()
    {
        if (!detectionEnabled) return;
        var cam = webcam != null ? webcam.Cam : null;
        if (_worker == null || cam == null || cam.width <= 16) return;

        // 推論中なら、結果が出たか確認するだけ(メインスレッドを止めない)
        if (_pending) { TryFinish(); return; }

        if (!cam.didUpdateThisFrame) return;
        _frame++;
        if (_frame % Mathf.Max(1, runEveryNFrames) != 0) return;

        Schedule(cam);
    }

    /// <summary>推論を投げて、結果は非同期で読み出し要求だけ出す(待たない)。</summary>
    void Schedule(WebCamTexture cam)
    {
        Graphics.Blit(cam, _rt);   // カメラ映像を640x640に

        using Tensor<float> input = new Tensor<float>(new TensorShape(1, 3, H, W));
        TextureConverter.ToTensor(_rt, input, default);
        _worker.Schedule(input);

        _coordsOut = _worker.PeekOutput("output_0") as Tensor<float>;
        _idsOut = _worker.PeekOutput("output_1") as Tensor<int>;
        _coordsOut.ReadbackRequest();
        _idsOut.ReadbackRequest();
        _pending = true;
    }

    /// <summary>読み出しが完了していたら結果を処理する。まだなら何もしない。</summary>
    void TryFinish()
    {
        if (!_coordsOut.IsReadbackRequestDone() || !_idsOut.IsReadbackRequestDone()) return;

        // Metal(Mac)では非同期GPU読み出しが「エラーで完了」することがあり、
        // その場合 ReadbackAndClone が例外を投げる。失敗した回はスキップし、
        // 連続で失敗するならCPUバックエンドに自動で切り替えて続行する。
        Tensor<float> coords;
        Tensor<int> ids;
        try
        {
            coords = _coordsOut.ReadbackAndClone();
            ids = _idsOut.ReadbackAndClone();
            _readbackFails = 0;
        }
        catch (System.Exception e)
        {
            _pending = false;
            _readbackFails++;
            if (backend != BackendType.CPU && _readbackFails >= 3)
            {
                Debug.LogWarning("[ObjectDetector] GPU読み出しに連続失敗 → CPUバックエンドへ自動切替: " + e.Message);
                backend = BackendType.CPU;
                _worker?.Dispose();
                LoadModel();
                _readbackFails = 0;
            }
            else
            {
                Debug.LogWarning($"[ObjectDetector] 結果読み出しに失敗(この回はスキップ {_readbackFails}/3): " + e.Message);
            }
            return;
        }

        _pending = false;
        ProcessResults(coords, ids);
        coords.Dispose();
        ids.Dispose();
    }

    void ProcessResults(Tensor<float> coords, Tensor<int> ids)
    {
        var list = new List<Detection>();
        int n = coords.shape[0];
        // 背景が鏡像表示(Mirror ON)なら、検出座標も左右反転して画面に合わせる
        bool mirror = webcam != null && webcam.mirror;
        for (int i = 0; i < n; i++)
        {
            float cx = coords[i, 0], cy = coords[i, 1], w = coords[i, 2], h = coords[i, 3];
            // モデル640空間 → 画面ピクセル(y上向き)。カメラも画面も全面ストレッチなので比率補正不要
            float sx = cx / W * Screen.width;
            if (mirror) sx = Screen.width - sx;
            float sy = Screen.height - (cy / H * Screen.height);
            float sw = w / W * Screen.width;
            float sh = h / H * Screen.height;
            int id = ids[i];
            string lab = (id >= 0 && id < _labels.Length) ? _labels[id] : "?";
            if (ignorePerson && lab == "person") continue;   // 人は楽器にしない(枠も出さない)
            list.Add(new Detection { screen = new Vector2(sx, sy), size = new Vector2(sw, sh), label = lab });
        }
        Detections = list;

        if (list.Count > 0)
        {
            var names = new List<string>();
            foreach (var d in list) names.Add(d.label);
            Debug.Log($"[ObjectDetector] {list.Count}件検出: {string.Join(", ", names)}");
        }

        if (drawDebugBoxes) DrawBoxes();
    }

    // ---------- デバッグ表示 ----------
    void CreateDebugLayer()
    {
        var go = new GameObject("YOLO_Debug");
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 50;          // 最前面
        go.AddComponent<GraphicRaycaster>();
        _debugLayer = (RectTransform)go.transform;   // ピクセル1:1(スケーラ無し)
    }

    void DrawBoxes()
    {
        // 使わない枠を隠す
        for (int i = Detections.Count; i < _boxPool.Count; i++)
            _boxPool[i].SetActive(false);

        for (int i = 0; i < Detections.Count; i++)
        {
            GameObject box = i < _boxPool.Count ? _boxPool[i] : CreateBox();
            box.SetActive(true);
            var rt = (RectTransform)box.transform;
            rt.anchoredPosition = Detections[i].screen;
            rt.sizeDelta = Detections[i].size;
            box.GetComponentInChildren<TMP_Text>().text = "";   // YOLOの物体名は表示しない
        }
    }

    GameObject CreateBox()
    {
        var box = new GameObject("Box");
        box.transform.SetParent(_debugLayer, false);
        var rt = box.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = Vector2.zero;   // 左下基準=画面ピクセル
        rt.pivot = new Vector2(0.5f, 0.5f);

        // 塗りつぶしではなく「外枠(フレーム)」を4本の辺で作る
        Color line = new Color(1f, 1f, 0f, 0.95f);
        float th = 4f;
        AddEdge(box.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, th), line); // 上
        AddEdge(box.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, th), line); // 下
        AddEdge(box.transform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(th, 0), line); // 左
        AddEdge(box.transform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(th, 0), line); // 右

        var labelGO = new GameObject("Label");
        labelGO.transform.SetParent(box.transform, false);
        var t = labelGO.AddComponent<TextMeshProUGUI>();
        t.text = "";
        t.fontSize = 30;
        t.color = Color.yellow;
        t.alignment = TextAlignmentOptions.TopLeft;
        var lrt = t.rectTransform;
        lrt.anchorMin = new Vector2(0, 1); lrt.anchorMax = new Vector2(0, 1);
        lrt.pivot = new Vector2(0, 0); lrt.anchoredPosition = new Vector2(4, 4);
        lrt.sizeDelta = new Vector2(300, 40);

        _boxPool.Add(box);
        return box;
    }

    /// <summary>枠の1辺(細いImage)を作る。アンカーで親に追従して伸縮する。</summary>
    void AddEdge(Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Color c)
    {
        var e = new GameObject("Edge");
        e.transform.SetParent(parent, false);
        var rt = e.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;       // 0の軸はアンカーで親幅/高さに追従、非0の軸は太さ
        rt.anchoredPosition = Vector2.zero;
        var img = e.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
    }

    void OnDestroy()
    {
        _worker?.Dispose();
        _centersToCorners?.Dispose();
        if (_rt != null) _rt.Release();
    }
}
