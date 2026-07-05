using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.InferenceEngine;

/// <summary>
/// ★ワンクリックでシーンを自動構築するエディタツール(3D版 v2)★
///
/// 構成:
///   - Main Camera(透視投影)が3Dノーツを描画 + Directional Light
///   - BackgroundCanvas(Screen Space-Camera)にWebカメラ映像(奥)
///   - UICanvas(Overlay)にパッド・スコア・精度・リザルト画面(手前)
///   - Global Volume(Bloom)でノーツ・レーンが発光
///   - プレハブ: 多層ノーツ(ジェム+グロー殻+トレイル)/パッド(接近リング付き)
///               /ヒットバースト/衝撃波リング
///
/// メニュー「RoomBeats → Build Scene (Auto)」で実行。再実行すると作り直す。
/// コマンドラインからは -executeMethod RoomBeatsSceneBuilder.BuildSceneBatch。
/// </summary>
public static class RoomBeatsSceneBuilder
{
    private const string PrefabDir = "Assets/Prefabs";
    private const string TextureDir = "Assets/Textures";

    /// <summary>バッチモード用: シーンを開いて構築して保存する。</summary>
    public static void BuildSceneBatch()
    {
        const string scenePath = "Assets/Scenes/SampleScene.unity";
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        BuildScene();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("[Room Beats] Batch build complete.");
    }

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
        DestroyIfExists("RoomBeatsLight");

        TrySetInputHandlingToBoth();
        EnsureFolder(PrefabDir);
        EnsureFolder(TextureDir);

        // --- 素材(プロシージャル生成スプライト) ---
        Sprite ringSprite = MakeRingSprite(TextureDir + "/rb_ring.png");
        Sprite circleSprite = MakeSoftCircleSprite(TextureDir + "/rb_circle.png");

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

        // --- ライト(ジェムの陰影用) ---
        var lightGO = new GameObject("RoomBeatsLight");
        var light = lightGO.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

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

        // 判定ポップアップ用レイヤー(パッドの上に浮かぶ文字)
        var popupLayer = NewUIChild("PopupLayer", uiCanvasGO.transform);
        Stretch(popupLayer.GetComponent<RectTransform>());

        // 全画面フラッシュ用Image(通常は透明)
        var flash = NewUIChild("FlashImage", uiCanvasGO.transform);
        var flashImg = flash.AddComponent<Image>();
        Stretch(flashImg.rectTransform);
        flashImg.color = new Color(1f, 1f, 1f, 0f);
        flashImg.raycastTarget = false;

        var scoreText = NewText("ScoreText", uiCanvasGO.transform, "Score: 0",
            new Vector2(0, 1), new Vector2(240, -50), TextAlignmentOptions.TopLeft, 40);
        var accText = NewText("AccText", uiCanvasGO.transform, "",
            new Vector2(0, 1), new Vector2(240, -105), TextAlignmentOptions.TopLeft, 30);
        var comboText = NewText("ComboText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 1), new Vector2(0, -110), TextAlignmentOptions.Top, 52);
        var judgeText = NewText("JudgeText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, 140), TextAlignmentOptions.Center, 90);
        var timingText = NewText("TimingText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, 60), TextAlignmentOptions.Center, 40);
        var bannerText = NewText("BannerText", uiCanvasGO.transform, "",
            new Vector2(0.5f, 1), new Vector2(0, -220), TextAlignmentOptions.Center, 64);
        bannerText.fontStyle = FontStyles.Bold | FontStyles.Italic;

        // --- リザルト画面(最初は非表示) ---
        var resultGO = NewUIChild("ResultPanel", uiCanvasGO.transform);
        var resultBg = resultGO.AddComponent<Image>();
        Stretch(resultBg.rectTransform);
        resultBg.color = new Color(0f, 0f, 0f, 0.78f);
        var resultTitle = NewText("ResultTitle", resultGO.transform, "RESULT",
            new Vector2(0.5f, 1f), new Vector2(0, -120), TextAlignmentOptions.Center, 56);
        var rankText = NewText("RankText", resultGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, 130), TextAlignmentOptions.Center, 230);
        rankText.color = new Color(1f, 0.85f, 0.2f);
        rankText.fontStyle = FontStyles.Bold;
        var statsText = NewText("StatsText", resultGO.transform, "",
            new Vector2(0.5f, 0.5f), new Vector2(0, -190), TextAlignmentOptions.Center, 40);
        statsText.rectTransform.sizeDelta = new Vector2(900, 420);
        resultGO.SetActive(false);

        // --- プレハブ ---
        GameObject padPrefab = BuildPadPrefab(ringSprite, circleSprite);
        GameObject notePrefab = BuildNotePrefab(ringSprite, circleSprite);
        ParticleSystem burstPrefab = BuildBurstPrefab(circleSprite);
        GameObject shockwavePrefab = BuildShockwavePrefab(ringSprite);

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
        var lanes = gm.AddComponent<LaneHighway>();
        var game = gm.AddComponent<GameManager>();

        // --- 参照をつなぐ ---
        ui.scoreText = scoreText; ui.comboText = comboText; ui.judgeText = judgeText;
        ui.timingText = timingText; ui.accText = accText;
        ui.resultPanel = resultGO; ui.resultRankText = rankText; ui.resultStatsText = statsText;

        spawner.notePrefab = notePrefab;
        spawner.cam = mainCam;

        judge.spawner = spawner;
        judge.effects = hit;

        hand.webcam = webcam; hand.judge = judge; hand.game = game;

        hit.cam = mainCam; hit.burstPrefab = burstPrefab; hit.flashImage = flashImg;
        hit.shockwavePrefab = shockwavePrefab;
        hit.popupLayer = popupLayer.GetComponent<RectTransform>();
        hit.bannerText = bannerText; hit.lanes = lanes;

        lanes.spawner = spawner;

        game.conductor = conductor; game.spawner = spawner; game.judge = judge; game.ui = ui;
        game.padLayer = padLayer.GetComponent<RectTransform>();
        game.padPrefab = padPrefab;
        game.beatmapChoices = AvailableBeatmaps();
        game.beatmapIndex = 0;
        game.padRowY = 0.35f;
        game.instrumentNames = new[] { "Drum", "Cymbal", "Piano", "Bass" };
        game.instrumentSounds = new[] { LoadClip("drum"), LoadClip("cymbal"), LoadClip("piano"), LoadClip("bass") };

        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log("<color=cyan>[Room Beats] 3Dシーン(v2)を構築しました。▶で実行 → スペースで開始。Cmd+Sで保存を。</color>");
        if (!Application.isBatchMode)
            EditorUtility.DisplayDialog("Room Beats",
                "リッチ演出版シーンを構築しました!\n\n▶ で実行 → 手/D F J K で試す → スペースで曲開始。\n[Tab]曲変更 / [R]リトライ。\n\n忘れずに Cmd+S で保存してください。",
                "OK");
    }

    /// <summary>
    /// Resources/Beatmaps にある全譜面(録音・自作曲を含む)を選択肢にする。
    /// 並びは funky→electro を先頭、その他を名前順、demo を最後。
    /// </summary>
    private static string[] AvailableBeatmaps()
    {
        const string dir = "Assets/Resources/Beatmaps";
        var found = new System.Collections.Generic.List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { dir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.EndsWith(".json"))
                found.Add(Path.GetFileNameWithoutExtension(p));
        }
        found.Sort();

        var ordered = new System.Collections.Generic.List<string>();
        foreach (var pref in new[] { "funky", "electro" })
            if (found.Contains(pref)) ordered.Add(pref);
        foreach (var n in found)
            if (n != "demo" && !ordered.Contains(n)) ordered.Add(n);
        if (found.Contains("demo")) ordered.Add("demo");

        if (ordered.Count == 0) ordered.Add("demo");
        return ordered.ToArray();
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

        // Mac向けのおすすめ設定を自動適用
        det.backend = BackendType.CPU;      // MacはCPUが安定(Metalの読み出し失敗を回避)
        det.runEveryNFrames = 60;           // 1秒に1回くらい
        det.scoreThreshold = 0.3f;          // 検出されやすく
        det.drawDebugBoxes = true;          // 枠を見ながら [Enter] で確定する

        // GameManagerをAI配置モードにして接続(検出→Enter確定→パッド化)
        var game = Object.FindAnyObjectByType<GameManager>();
        if (game != null)
        {
            game.detector = det;
            game.startMode = GameManager.StartMode.DetectObjects;
        }

        string warn = "";
        if (det.modelAsset == null) warn += "\n・yolov8n.onnx が Assets/AI に見つかりません";
        if (det.classesAsset == null) warn += "\n・classes.txt が Assets/AI に見つかりません";
        if (det.webcam == null) warn += "\n・Background(WebcamBackground)が見つかりません。先に Build Scene を実行";
        if (game == null) warn += "\n・GameManagerが見つかりません。先に Build Scene を実行";

        EditorSceneManager.MarkAllScenesDirty();

        if (Application.isBatchMode) return;
        if (warn == "")
        {
            EditorUtility.DisplayDialog("Room Beats",
                "Detector を作成し、AI配置モードに設定しました。\n\n▶ 実行 → 物に枠が出たら [Enter] でパッド確定\n→ [Space] で曲スタート(確定後は推論を自動停止)。\n\n枠が足りない時はクリックで手動配置もできます。", "OK");
        }
        else
        {
            EditorUtility.DisplayDialog("Room Beats（要確認）",
                "Detector は作成しましたが、以下が未割り当てです:" + warn, "OK");
        }
    }

    // ---------- プロシージャルスプライト ----------

    /// <summary>中空のリング(枠)スプライトを生成して保存する。</summary>
    private static Sprite MakeRingSprite(string path)
    {
        return MakeSprite(path, d =>
        {
            // 半径0.42を中心に幅0.08のなめらかなリング
            float band = Mathf.Abs(d - 0.42f);
            return Mathf.Clamp01(1f - band / 0.08f);
        });
    }

    /// <summary>ふんわり光る塗り円スプライトを生成して保存する。</summary>
    private static Sprite MakeSoftCircleSprite(string path)
    {
        return MakeSprite(path, d =>
        {
            float core = 1f - Mathf.SmoothStep(0.30f, 0.48f, d);   // 中心は不透明→縁でフェード
            return Mathf.Clamp01(core);
        });
    }

    private static Sprite MakeSprite(string path, System.Func<float, float> alphaByDist)
    {
        const int S = 256;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float dx = (x - S * 0.5f) / (S * 0.5f);
                float dy = (y - S * 0.5f) / (S * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                byte a = (byte)(Mathf.Clamp01(alphaByDist(d)) * 255);
                px[y * S + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ---------- プレハブ ----------
    private static GameObject BuildPadPrefab(Sprite ringSprite, Sprite circleSprite)
    {
        var padObj = NewUIChild("Pad", null);
        var img = padObj.AddComponent<Image>();
        img.rectTransform.sizeDelta = new Vector2(220, 220);
        img.sprite = circleSprite;
        img.color = new Color(1f, 1f, 1f, 0.35f);
        var pad = padObj.AddComponent<Pad>();

        var ring = NewUIChild("Ring", padObj.transform);
        var ringImg = ring.AddComponent<Image>();
        ringImg.rectTransform.sizeDelta = new Vector2(244, 244);
        ringImg.sprite = ringSprite;
        ringImg.color = new Color(0.3f, 0.8f, 1f, 0.9f);
        ringImg.raycastTarget = false;

        // 次のノーツに合わせて縮む接近リング
        var approach = NewUIChild("ApproachRing", padObj.transform);
        var approachImg = approach.AddComponent<Image>();
        approachImg.rectTransform.sizeDelta = new Vector2(244, 244);
        approachImg.sprite = ringSprite;
        approachImg.color = new Color(1f, 1f, 1f, 0.8f);
        approachImg.raycastTarget = false;

        var label = NewText("Label", padObj.transform, "", new Vector2(0.5f, 0.5f),
            Vector2.zero, TextAlignmentOptions.Center, 36);
        Stretch(label.rectTransform);

        pad.ring = ringImg;
        pad.approachRing = approachImg;
        pad.label = label;

        var prefab = PrefabUtility.SaveAsPrefabAsset(padObj, PrefabDir + "/Pad.prefab");
        Object.DestroyImmediate(padObj);
        return prefab;
    }

    private static GameObject BuildNotePrefab(Sprite ringSprite, Sprite circleSprite)
    {
        // 多層構造: ファセット付きクリスタル + ビルボード光輪 + きらめき + トレイル
        var note = new GameObject("Note");

        // クリスタル本体(プロシージャル生成の六角両錐メッシュ=カット面で宝石らしく)
        EnsureFolder("Assets/Models");
        AssetDatabase.DeleteAsset("Assets/Models/rb_gem.asset");
        Mesh gemMesh = BuildGemMesh();
        AssetDatabase.CreateAsset(gemMesh, "Assets/Models/rb_gem.asset");

        var gem = new GameObject("Gem");
        gem.transform.SetParent(note.transform, false);
        gem.transform.localScale = Vector3.one * 1.05f;
        gem.AddComponent<MeshFilter>().sharedMesh = gemMesh;
        var gemRenderer = gem.AddComponent<MeshRenderer>();
        gemRenderer.sharedMaterial = MakeGemMaterial();

        // 光輪(常にカメラを向く加算リング)
        var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        halo.name = "Halo";
        Object.DestroyImmediate(halo.GetComponent<Collider>());
        halo.transform.SetParent(note.transform, false);
        halo.transform.localScale = Vector3.one * 1.9f;
        var haloMat = MakeAdditiveMaterial(new Color(1f, 1f, 1f, 0.55f));
        if (ringSprite != null && haloMat.HasProperty("_BaseMap"))
            haloMat.SetTexture("_BaseMap", ringSprite.texture);
        halo.GetComponent<MeshRenderer>().sharedMaterial = haloMat;

        // きらめきパーティクル(ふわっと漂う光の粒)
        var sparkGO = new GameObject("Sparkle");
        sparkGO.transform.SetParent(note.transform, false);
        var ps = sparkGO.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 0.45f;
        main.startSpeed = 0.6f;
        main.startSize = 0.10f;
        main.maxParticles = 40;
        main.startColor = Color.white;
        var em = ps.emission;
        em.rateOverTime = 14f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.55f;
        var psr = sparkGO.GetComponent<ParticleSystemRenderer>();
        psr.material = MakeAdditiveParticleMaterial(circleSprite != null ? circleSprite.texture : null);

        // トレイル(軌跡)。Sprites/Defaultは頂点カラー(start/endColor)が効く
        var trail = note.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.startWidth = 0.45f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        var trailSh = Shader.Find("Sprites/Default");
        trail.material = trailSh != null ? new Material(trailSh) : MakeAdditiveMaterial(Color.white);
        trail.numCapVertices = 4;

        var view = note.AddComponent<NoteView>();
        view.gem = gem.transform;
        view.gemRenderer = gemRenderer;
        view.halo = halo.transform;
        view.haloRenderer = halo.GetComponent<MeshRenderer>();
        view.trail = trail;
        view.sparkle = ps;

        var prefab = PrefabUtility.SaveAsPrefabAsset(note, PrefabDir + "/Note.prefab");
        Object.DestroyImmediate(note);
        return prefab;
    }

    /// <summary>六角両錐(ダイヤ型)のフラットシェーディングメッシュを生成する。</summary>
    private static Mesh BuildGemMesh()
    {
        const int sides = 6;
        const float radius = 0.5f, half = 0.62f;
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        Vector3 top = new Vector3(0f, half, 0f);
        Vector3 bottom = new Vector3(0f, -half, 0f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.PI * 2f * i / sides;
            float a1 = Mathf.PI * 2f * (i + 1) / sides;
            Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
            Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
            AddTri(verts, tris, top, p1, p0);      // 上半分の面
            AddTri(verts, tris, bottom, p0, p1);   // 下半分の面
        }
        var mesh = new Mesh { name = "rb_gem" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();   // 頂点を面ごとに複製済み→フラットシェーディング
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddTri(System.Collections.Generic.List<Vector3> v,
        System.Collections.Generic.List<int> t, Vector3 a, Vector3 b, Vector3 c)
    {
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(c);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    private static ParticleSystem BuildBurstPrefab(Sprite circleSprite)
    {
        var go = new GameObject("HitBurst");
        var ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.startLifetime = 0.55f;
        main.startSpeed = 7f;
        main.startSize = 0.3f;
        main.maxParticles = 90;
        main.playOnAwake = false;
        main.startColor = Color.white;
        main.gravityModifier = 0.6f;   // 弾けたあと少し落ちる=火花感

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 34) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.15f;

        // 寿命の終わりで縮んで消える
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.material = MakeAdditiveParticleMaterial(circleSprite != null ? circleSprite.texture : null);

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/HitBurst.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<ParticleSystem>();
    }

    /// <summary>ヒット時に拡がる衝撃波リング。</summary>
    private static GameObject BuildShockwavePrefab(Sprite ringSprite)
    {
        var go = new GameObject("Shockwave");
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = ringSprite;
        sr.color = Color.white;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/Shockwave.prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ---------- マテリアル ----------
    private static Material MakeGemMaterial()
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh);
        m.color = Color.white;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.9f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.35f);
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white * 2f);
        return m;
    }

    /// <summary>URP Unlitを加算合成(グロー)にしたマテリアル。</summary>
    private static Material MakeAdditiveMaterial(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        m.SetFloat("_Surface", 1f);   // Transparent
        m.SetFloat("_Blend", 2f);     // Additive
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = (int)RenderQueue.Transparent;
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

    /// <summary>頂点カラー対応の加算パーティクル用マテリアル(柔らかい光の粒)。</summary>
    private static Material MakeAdditiveParticleMaterial(Texture tex)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        m.SetFloat("_Surface", 1f);   // Transparent
        m.SetFloat("_Blend", 2f);     // Additive
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = (int)RenderQueue.Transparent;
        if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        return m;
    }

    // ---------- Bloom ----------
    private static void TryBuildBloom()
    {
        try
        {
            const string path = "Assets/RoomBeatsBloom.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true; bloom.threshold.value = 0.75f;
            bloom.intensity.overrideState = true; bloom.intensity.value = 1.4f;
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
        {
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, leaf);
        }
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
