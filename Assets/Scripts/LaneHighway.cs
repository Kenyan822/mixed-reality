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

    void Start()
    {
        // 加算合成のURP Unlitマテリアル(頂点カラーを使うためスプライト系でも可)
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        _mat = new Material(sh);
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
            float a = baseAlpha * (1f + 0.6f * pulse) + 0.45f * _flash[i];
            Color c = spawner.GetPadColor(i);
            _lines[i].startColor = new Color(c.r, c.g, c.b, 0f);          // 遠くは消える
            _lines[i].endColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(a)); // 手前ほど明るい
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
