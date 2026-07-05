using UnityEngine;

/// <summary>
/// 1つの3Dノーツ。3D空間を「奥から手前」へ飛んでくる。
/// v3: ファセット(カット面)付きクリスタル + 常にカメラを向く光輪(ハロー)
///     + きらめきパーティクル + トレイルの多層構造。
/// 拍に合わせて脈動し、BIGノーツ(type=1)は大きく・明るく・速く回る。
/// </summary>
public class NoteView : MonoBehaviour
{
    public NoteData data;
    public bool IsAlive { get; private set; } = true;
    public bool Judged { get; set; }

    [Header("プレハブ内の参照(SceneBuilderが設定)")]
    public Transform gem;            // クリスタル本体(Y軸回転)
    public Renderer gemRenderer;
    public Transform halo;           // 光輪(ビルボード)
    public Renderer haloRenderer;
    public TrailRenderer trail;
    public ParticleSystem sparkle;   // きらめき

    private Vector3 _start, _target;
    private float _approach;
    private float _spinSpeed = 140f;
    private float _baseScale = 1f;
    private Color _color = Color.white;
    private bool _big;
    private Camera _cam;

    public void Init(NoteData note, Vector3 startWorld, Vector3 targetWorld, float approach, Vector3 spinDegPerSec)
    {
        data = note;
        _start = startWorld;
        _target = targetWorld;
        _approach = approach;
        _spinSpeed = Mathf.Max(60f, spinDegPerSec.magnitude);
        _cam = Camera.main;
        transform.position = startWorld;
        if (trail != null) trail.Clear();   // 生成位置までの軌跡を消す
    }

    /// <summary>色とBIGフラグを適用。HDR発光色はBloomで光って見える。</summary>
    public void SetVisual(Color c, bool big)
    {
        _color = c;
        _big = big;
        _baseScale = big ? 1.6f : 1f;
        transform.localScale = Vector3.one * _baseScale;

        if (gemRenderer != null)
        {
            var m = gemRenderer.material;
            m.color = c * 0.9f;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c * 0.9f);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * (big ? 4.0f : 2.8f));
        }
        SetHaloColor(big ? 0.75f : 0.55f);
        if (trail != null)
        {
            trail.startColor = new Color(c.r, c.g, c.b, 0.7f);
            trail.endColor = new Color(c.r, c.g, c.b, 0f);
            trail.startWidth = big ? 0.7f : 0.45f;
        }
        if (sparkle != null)
        {
            var main = sparkle.main;
            main.startColor = new Color(c.r, c.g, c.b, 0.9f);
        }
    }

    private void SetHaloColor(float alpha)
    {
        if (haloRenderer == null) return;
        var h = new Color(_color.r, _color.g, _color.b, Mathf.Clamp01(alpha));
        var m = haloRenderer.material;
        m.color = h;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", h);
    }

    void Update()
    {
        if (!IsAlive || Conductor.Instance == null) return;

        float songPos = Conductor.Instance.SongPositionSec;
        // 0=出現, 1=パッド到達
        float progress = 1f - (data.time - songPos) / _approach;
        transform.position = Vector3.LerpUnclamped(_start, _target, progress);

        // クリスタルは宝石らしくY軸回転(BIGは速め)
        if (gem != null)
            gem.Rotate(0f, _spinSpeed * Time.deltaTime * (_big ? 1.5f : 1f), 0f, Space.Self);

        // 光輪は常にカメラ正面を向く(ビルボード)
        if (halo != null)
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam != null) halo.rotation = Quaternion.LookRotation(_cam.transform.forward);
        }

        // 拍頭で膨らむ脈動 + 到達直前の強調
        float pulse = Mathf.Pow(1f - Conductor.Instance.BeatPhase, 3f);
        float nearBoost = Mathf.Clamp01((progress - 0.82f) / 0.18f);
        transform.localScale = Vector3.one * _baseScale * (1f + 0.10f * pulse + 0.15f * nearBoost);
        SetHaloColor((_big ? 0.75f : 0.55f) * (0.8f + 0.5f * pulse) + 0.3f * nearBoost);

        if (progress > 1.5f) Kill();   // 大きく通り過ぎたら消す
    }

    public void Kill()
    {
        IsAlive = false;
        Destroy(gameObject);
    }
}
