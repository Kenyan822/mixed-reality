using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.InferenceEngine;

/// <summary>
/// ★ワンクリックでシーンを自動構築するエディタツール(3D版)★
///
/// 構成:
///   - Main Camera(透視投影)が3Dノーツを描画
///   - BackgroundCanvas(Screen Space-Camera)にWebカメラ映像(奥)
///   - UICanvas(Overlay)にパッド・スコア・フラッシュ(手前)
///   - Global Volume(Bloom)でノーツが発光
///   - HitBurst(パーティクル)で叩いた瞬間に爆発
///
/// メニュー「RoomBeats → Build Scene (Auto)」で実行。再実行すると作り直す。
/// </summary>
public static class RoomBeatsSceneBuilder
{
    private const string PrefabDir = "Assets/Prefabs";

    [MenuItem("RoomBeats/Build Scene (Auto)")]
    public static void BuildScene()
    {
        // --- 既存の生成物を掃除(再実行できるように) ---
        DestroyIfExists("Canvas");
        DestroyIfExists("UICanvas");
        DestroyIfExists("BackgroundCanvas");
        DestroyIfExists("GameManager");
        DestroyIfExists("Global Volume");
        DestroyIfExists("Notes");

        TrySetInputHandlingToBoth();
        EnsureFolder(PrefabDir);

        // --- Main Camera(透視・3D描画) ---
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            var camGO = new GameObject("Main Camera");
            camGO.tag = "MainCamera";
            mainCam = camGO.AddComponent<Camera>();
        }
        mainCam.orthographic = false;
        mainCam.fieldOfView = 60f;
        mainCam.nearClipPlane = 0.3f;
        mainCam.farClipPlane = 1000f;
        mainCam.clearFlags = CameraClearFlags.SolidColor;
        mainCam.backgroundColor = Color.black;
        mainCam.transform.position = new Vector3(0f, 0f, -10f);
        mainCam.transform.rotation = Quaternion.identity;
        TryEnablePostProcessing(mainCam);

        // --- 背景(Webカメラ映像) Screen Space - Camera ---
        var bgCanvasGO = new GameObject("BackgroundCanvas");
        var bgCanvas = bgCanvasGO.AddComponent<Canvas>();
        bgCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        bgCanvas.worldCamera = mainCam;
        bgCanvas.planeDistance = 80f;
        bgCanvasGO.AddComponent<CanvasScaler>();
        bgCanvasGO.AddComponent<GraphicRaycaster>();

        var bg = NewUIChild("Background", bgCanvasGO.transform);
        var raw = bg.AddComponent<RawImage>();
        Stretch(raw.rectTransform);
        var webcam = bg.AddComponent<WebcamBackground>();

        // --- UI(パッド・スコア・フラッシュ) Screen Space - Overlay ---
        var uiCanvasGO = new GameObject("UICanvas");
        var uiCanvas = uiCanvasGO.AddComponent<Canvas>();
        uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        uiCanvas.sortingOrder = 10;
        var scaler = uiCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        uiCanvasGO.AddComponent<GraphicRaycaster>();

        var padLayer = NewUIChild("PadLayer", uiCanvasGO.transform);
        Stretch(padLayer.GetComponent<RectTransform>());

        // 全画面フラッシュ用Image(通常は透明)
        var flash = NewUIChild("FlashImage", uiCanvasGO.transform);
        var flashImg = flash.AddComponent<Image>();
        Stretch(flashImg.rectTransform);
        flashImg.color = new Color(1f, 1f, 1f, 0f);
        flashImg.raycastTarget = false;

        var scoreText = NewText("ScoreText", uiCanvasGO.transform, "Score: 0",
            new Vector2(0, 1), new Vector2(240, -50), TextAlignmentOptions.TopLeft, 40);
        var comboText = NewText("ComboText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 1), new Vector2(0, -110), TextAlignmentOptions.Top, 52);
        var judgeText = NewText("JudgeText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, 140), TextAlignmentOptions.Center, 90);
        var timingText = NewText("TimingText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, 60), TextAlignmentOptions.Center, 40);

        // --- プレハブ ---
        GameObject padPrefab = BuildPadPrefab();
        GameObject notePrefab = BuildNotePrefab();
        ParticleSystem burstPrefab = BuildBurstPrefab();

        // --- Bloom(発光) ---
        TryBuildBloom();

        // --- マネージャ ---
        var gm = new GameObject("GameManager");
        var conductor = gm.AddComponent<Conductor>();
        var spawner = gm.AddComponent<NoteSpawner>();
        var judge = gm.AddComponent<JudgeManager>();
        var hand = gm.AddComponent<HandHitDetector>();
        var ui = gm.AddComponent<ScoreUI>();
        var hit = gm.AddComponent<HitEffects>();
        var game = gm.AddComponent<GameManager>();

        // --- 参照をつなぐ ---
        ui.scoreText = scoreText; ui.comboText = comboText; ui.judgeText = judgeText; ui.timingText = timingText;

        spawner.notePrefab = notePrefab;
        spawner.cam = mainCam;

        judge.spawner = spawner;
        judge.effects = hit;

        hand.webcam = webcam; hand.judge = judge; hand.game = game;

        hit.cam = mainCam; hit.burstPrefab = burstPrefab; hit.flashImage = flashImg;

        game.conductor = conductor; game.spawner = spawner; game.judge = judge; game.ui = ui;
        game.padLayer = padLayer.GetComponent<RectTransform>();
        game.padPrefab = padPrefab;
        game.beatmapName = "demo";
        game.padRowY = 0.35f;
        game.instrumentNames = new[] { "Drum", "Cymbal", "Piano", "Bass" };
        game.instrumentSounds = new[] { LoadClip("drum"), LoadClip("cymbal"), LoadClip("piano"), LoadClip("bass") };

        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log("<color=cyan>[Room Beats] 3Dシーンを構築しました。▶で実行 → スペースで開始。Cmd+Sで保存を。</color>");
        EditorUtility.DisplayDialog("Room Beats",
            "3D版シーンを構築しました!\n\n▶ で実行 → 手/D F J K で試す → スペースで曲開始。\n\n3Dノーツが飛んできて、ヒット時にパーティクルが弾けます。\n忘れずに Cmd+S で保存してください。",
            "OK");
    }

    [MenuItem("RoomBeats/Add YOLO Detector")]
    public static void AddDetector()
    {
        DestroyIfExists("Detector");

        var go = new GameObject("Detector");
        var det = go.AddComponent<ObjectDetector>();

        det.modelAsset = AssetDatabase.LoadAssetAtPath<ModelAsset>("Assets/AI/yolov8n.onnx");
        det.classesAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/AI/classes.txt");
        det.webcam = Object.FindAnyObjectByType<WebcamBackground>();

        // 固まり回避＆検出確認用のおすすめ設定を自動適用
        det.backend = BackendType.CPU;      // GPUの固まりを回避
        det.runEveryNFrames = 60;           // 1秒に1回くらい
        det.scoreThreshold = 0.3f;          // 検出されやすく
        det.drawDebugBoxes = false;         // まずConsoleのログで確認(軽い)

        string warn = "";
        if (det.modelAsset == null) warn += "\n・yolov8n.onnx が Assets/AI に見つかりません";
        if (det.classesAsset == null) warn += "\n・classes.txt が Assets/AI に見つかりません";
        if (det.webcam == null) warn += "\n・Background(WebcamBackground)が見つかりません。先に Build Scene を実行";
        else det.webcam.mirror = false;   // 検出枠と映像を合わせる

        EditorSceneManager.MarkAllScenesDirty();

        if (warn == "")
        {
            Debug.Log("<color=cyan>[Room Beats] Detector を作成し、model/classes/webcam を割り当てました。▶で検出テスト。</color>");
            EditorUtility.DisplayDialog("Room Beats",
                "Detector を作成し、軽量設定(CPU / 60フレーム毎 / 枠OFF)を適用しました。\n\n▶ で実行 → カメラに人/コップ/本などを大きく映す → Console に\n「[ObjectDetector] ○件検出: ...」が出れば検出成功です。", "OK");
        }
        else
        {
            EditorUtility.DisplayDialog("Room Beats（要確認）",
                "Detector は作成しましたが、以下が未割り当てです:" + warn, "OK");
        }
    }

    // ---------- プレハブ ----------
    private static GameObject BuildPadPrefab()
    {
        var padObj = NewUIChild("Pad", null);
        var img = padObj.AddComponent<Image>();
        img.rectTransform.sizeDelta = new Vector2(220, 220);
        img.color = new Color(1f, 1f, 1f, 0.4f);
        var pad = padObj.AddComponent<Pad>();

        var ring = NewUIChild("Ring", padObj.transform);
        var ringImg = ring.AddComponent<Image>();
        ringImg.rectTransform.sizeDelta = new Vector2(244, 244);
        ringImg.color = new Color(0.3f, 0.8f, 1f, 0.9f);

        var label = NewText("Label", padObj.transform, "", new Vector2(0.5f, 0.5f),
            Vector2.zero, TextAlignmentOptions.Center, 36);
        Stretch(label.rectTransform);

        pad.ring = ringImg;
        pad.label = label;

        var prefab = PrefabUtility.SaveAsPrefabAsset(padObj, PrefabDir + "/Pad.prefab");
        Object.DestroyImmediate(padObj);
        return prefab;
    }

    private static GameObject BuildNotePrefab()
    {
        // 立方体を斜めにして「ジェム(宝石)」風の3Dノーツにする
        var note = GameObject.CreatePrimitive(PrimitiveType.Cube);
        note.name = "Note";
        Object.DestroyImmediate(note.GetComponent<Collider>());
        note.transform.localScale = new Vector3(0.75f, 0.75f, 0.75f);
        note.transform.rotation = Quaternion.Euler(45f, 0f, 45f);

        var mat = MakeMaterial(Color.white);
        note.GetComponent<MeshRenderer>().sharedMaterial = mat;

        // トレイル(軌跡)
        var trail = note.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.startWidth = 0.55f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.material = MakeMaterial(Color.white);
        trail.numCapVertices = 4;

        note.AddComponent<NoteView>();

        var prefab = PrefabUtility.SaveAsPrefabAsset(note, PrefabDir + "/Note.prefab");
        Object.DestroyImmediate(note);
        return prefab;
    }

    private static ParticleSystem BuildBurstPrefab()
    {
        var go = new GameObject("HitBurst");
        var ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.startLifetime = 0.5f;
        main.startSpeed = 6f;
        main.startSize = 0.28f;
        main.maxParticles = 60;
        main.playOnAwake = false;
        main.startColor = Color.white;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 26) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.15f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.material = MakeParticleMaterial();

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/HitBurst.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<ParticleSystem>();
    }

    // ---------- マテリアル ----------
    private static Material MakeMaterial(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    private static Material MakeParticleMaterial()
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        return new Material(sh);
    }

    // ---------- Bloom ----------
    private static void TryBuildBloom()
    {
        try
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, "Assets/RoomBeatsBloom.asset");
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true; bloom.threshold.value = 0.75f;
            bloom.intensity.overrideState = true; bloom.intensity.value = 1.3f;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGO = new GameObject("Global Volume");
            var vol = volGO.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Room Beats] Bloomの設定をスキップ(発光なしでも動作します): " + e.Message);
        }
    }

    private static void TryEnablePostProcessing(Camera cam)
    {
        try
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Room Beats] ポストプロセス有効化をスキップ: " + e.Message);
        }
    }

    // ---------- ヘルパー ----------
    private static void DestroyIfExists(string name)
    {
        var go = GameObject.Find(name);
        while (go != null) { Object.DestroyImmediate(go); go = GameObject.Find(name); }
    }

    private static GameObject NewUIChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static TMP_Text NewText(string name, Transform parent, string text,
        Vector2 anchor, Vector2 anchoredPos, TextAlignmentOptions align, float size)
    {
        var go = NewUIChild(name, parent);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.alignment = align;
        t.fontSize = size;
        t.color = Color.white;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(600, 140);
        rt.anchoredPosition = anchoredPos;
        return t;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    private static AudioClip LoadClip(string n)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Resources/Sounds/{n}.wav");
        if (clip == null) Debug.LogWarning($"[Room Beats] 音が見つかりません: {n}.wav");
        return clip;
    }

    private static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
    }

    private static void TrySetInputHandlingToBoth()
    {
        try
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop != null && prop.intValue != 2)
            {
                prop.intValue = 2;
                so.ApplyModifiedProperties();
                Debug.Log("[Room Beats] Active Input Handling を Both に設定。反映にUnity再起動が必要な場合あり。");
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Room Beats] 入力方式の自動設定に失敗: " + e.Message);
        }
    }
}
