using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 各パッドの「レーン」= ノーツ出現点からパッドまでの光の道を描く。
/// ゲーセンの筐体のようにプレイフィールドの構造を見せ、拍に合わせて明滅する。
/// ヒット時は Flash() で一瞬強く光る。
/// </summary>
public class LaneHighway : MonoBehaviour
{
    public NoteSpawner spawner;
    [Tooltip("レーンの基本の明るさ(アルファ)")]
    public float baseAlpha = 0.14f;

    private readonly List<LineRenderer> _lines = new List<LineRenderer>();
    private readonly List<float> _flash = new List<float>();
    private Material _mat;

    // 道のグラデーション(遠くから現れ→中間で最も明るく→パッド=実物の直前で消える)を使い回す
    private readonly Gradient _grad = new Gradient();
    private readonly GradientColorKey[] _colorKeys = new GradientColorKey[2];
    private readonly GradientAlphaKey[] _alphaKeys = new GradientAlphaKey[3];

    void Start()
    {
        // ★重要★ 頂点カラーのアルファで「道が消える」ようにするには透明(加算)ブレンドが必須。
        // 既定のままだと不透明になり、アルファ0でも線がベタ塗りで残ってしまう(=先が消えない)。
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _mat = new Material(sh);
        _mat.SetFloat("_Surface", 1f);   // Transparent
        _mat.SetFloat("_Blend", 2f);     // Additive
        _mat.SetOverrideTag("RenderType", "Transparent");
        _mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        _mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        _mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);   // 加算=アルファ0は無色
        _mat.SetInt("_ZWrite", 0);
        _mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    /// <summary>指定レーンを一瞬強く光らせる。</summary>
    public void Flash(int padIndex)
    {
        while (_flash.Count <= padIndex) _flash.Add(0f);
        _flash[padIndex] = 1f;
    }

    void LateUpdate()
    {
        if (spawner == null || GameManager.Instance == null) return;
        int n = GameManager.Instance.PadCount;

        while (_lines.Count < n) _lines.Add(CreateLine(_lines.Count));
        while (_flash.Count < n) _flash.Add(0f);

        float pulse = Conductor.Instance != null && Conductor.Instance.IsPlaying
            ? Mathf.Pow(1f - Conductor.Instance.BeatPhase, 2f) : 0f;

        for (int i = 0; i < _lines.Count; i++)
        {
            bool ok = i < n && spawner.TryGetLane(i, out Vector3 start, out Vector3 target);
            _lines[i].enabled = ok;
            if (!ok) continue;

            spawner.TryGetLane(i, out start, out target);
            _lines[i].SetPosition(0, start);
            _lines[i].SetPosition(1, target);

            _flash[i] = Mathf.Max(0f, _flash[i] - Time.deltaTime * 4f);
            float a = Mathf.Clamp01(Mathf.Max(baseAlpha, 0.28f) * 1.7f * (1f + 0.7f * pulse) + 0.5f * _flash[i]);
            Color c = spawner.GetPadColor(i);

            // 道は「遠く(出現点)=透明 → 上部で最も明るい → 物体のかなり手前で完全に消える」。
            // 叩く場所(物体側)には線を一切残さない=的が見えない。実物の楽器感を保つ。
            // LineRenderer の位置0=出現点(遠)、位置1=パッド(=物体・手前)。
            // t=0.6 以降(物体に近い下側4割)はアルファ0で完全に不可視(最後のキー値が延長される)。
            _colorKeys[0] = new GradientColorKey(c, 0f);
            _colorKeys[1] = new GradientColorKey(c, 1f);
            _alphaKeys[0] = new GradientAlphaKey(0f, 0f);      // 出現点: 透明から現れる
            _alphaKeys[1] = new GradientAlphaKey(a, 0.25f);    // 上の方で最も明るい
            _alphaKeys[2] = new GradientAlphaKey(0f, 0.6f);    // 物体のかなり手前で完全に消える(以降ずっと0)
            _grad.SetKeys(_colorKeys, _alphaKeys);
            _lines[i].colorGradient = _grad;
        }
    }

    private LineRenderer CreateLine(int index)
    {
        var go = new GameObject($"Lane{index}");
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.material = _mat;
        lr.startWidth = 0.15f;   // 遠く(出現点)は細く
        lr.endWidth = 1.1f;      // 手前(パッド)は太く
        lr.numCapVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return lr;
    }
}
