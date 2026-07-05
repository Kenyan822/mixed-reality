using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// ヒット時の演出(ゲーセン仕様):
///  - パーティクル爆発(判定色)
///  - 拡がる衝撃波リング
///  - パッド位置に浮かぶ判定文字ポップアップ
///  - BIGノーツPerfectで画面シェイク
///  - Perfect画面フラッシュ / 50コンボ毎のマイルストーンバナー
///  - ヒットしたレーンの光線を一瞬強く光らせる
/// </summary>
public class HitEffects : MonoBehaviour
{
    public Camera cam;
    public ParticleSystem burstPrefab;
    public GameObject shockwavePrefab;   // リングスプライトのプレハブ(拡大+フェード)
    public Image flashImage;             // 全画面の白Image(通常alpha0)
    public RectTransform popupLayer;     // 判定ポップアップを置くUIレイヤー
    public TMP_Text bannerText;          // コンボマイルストーン表示
    public LaneHighway lanes;
    [Tooltip("パーティクルを出すカメラからの距離")]
    public float nearZ = 6f;

    private readonly Queue<TMP_Text> _popupPool = new Queue<TMP_Text>();
    private Vector3 _camBasePos;
    private Coroutine _shake;

    void Awake()
    {
        if (cam == null) cam = Camera.main;
        if (cam != null) _camBasePos = cam.transform.localPosition;
    }

    static readonly Color PerfectColor = new Color(1f, 0.85f, 0.2f);
    static readonly Color GreatColor = new Color(0.3f, 0.9f, 1f);
    static readonly Color GoodColor = new Color(0.5f, 1f, 0.6f);
    static readonly Color MissColor = new Color(1f, 0.35f, 0.35f);

    public void Emit(int padIndex, Judgement j, bool big)
    {
        Pad pad = GameManager.Instance != null ? GameManager.Instance.GetPad(padIndex) : null;
        if (pad == null) return;

        Color c = j == Judgement.Perfect ? PerfectColor
                : j == Judgement.Great ? GreatColor
                : j == Judgement.Good ? GoodColor : MissColor;

        Vector3 padScreen = RectTransformUtility.WorldToScreenPoint(null, pad.Rect.position);

        if (j != Judgement.Miss)
        {
            if (cam == null) cam = Camera.main;
            Vector3 world = cam.ScreenToWorldPoint(new Vector3(padScreen.x, padScreen.y, nearZ));

            if (burstPrefab != null)
            {
                var ps = Instantiate(burstPrefab, world, Quaternion.identity);
                var main = ps.main;
                main.startColor = c;
                if (big) { main.startSize = main.startSize.constant * 1.6f; main.startSpeed = 9f; }
                ps.Play();
                Destroy(ps.gameObject, 1.5f);
            }

            if (shockwavePrefab != null)
            {
                var wave = Instantiate(shockwavePrefab, world, Quaternion.identity);
                StartCoroutine(Shockwave(wave, c, big));
            }

            if (lanes != null) lanes.Flash(padIndex);
        }

        ShowPopup(j, padScreen, c);

        if (j == Judgement.Perfect && flashImage != null)
            StartCoroutine(Flash(c));

        if (j == Judgement.Perfect && big)
        {
            if (_shake != null) StopCoroutine(_shake);
            _shake = StartCoroutine(Shake(0.16f, 0.07f));
        }
    }

    /// <summary>50コンボごとのバナー(COMBO 50!!)。</summary>
    public void ComboMilestone(int combo)
    {
        if (bannerText == null) return;
        StartCoroutine(Banner($"{combo} COMBO!!"));
    }

    // ---------- 各演出のコルーチン ----------

    private IEnumerator Shockwave(GameObject wave, Color c, bool big)
    {
        var sr = wave.GetComponentInChildren<SpriteRenderer>();
        float dur = 0.35f, t = 0f;
        float endScale = big ? 4.2f : 2.8f;
        while (t < dur && wave != null)
        {
            t += Time.deltaTime;
            float k = t / dur;
            wave.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, endScale, 1f - (1f - k) * (1f - k));
            if (sr != null) sr.color = new Color(c.r, c.g, c.b, 0.85f * (1f - k));
            yield return null;
        }
        if (wave != null) Destroy(wave);
    }

    private void ShowPopup(Judgement j, Vector3 screenPos, Color c)
    {
        if (popupLayer == null) return;
        TMP_Text txt = _popupPool.Count > 0 ? _popupPool.Dequeue() : CreatePopup();
        txt.gameObject.SetActive(true);
        txt.text = j == Judgement.Perfect ? "PERFECT"
                 : j == Judgement.Great ? "GREAT"
                 : j == Judgement.Good ? "GOOD" : "MISS";
        txt.color = c;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            popupLayer, screenPos, null, out Vector2 local);
        txt.rectTransform.anchoredPosition = local + new Vector2(0f, 90f);
        StartCoroutine(PopupRise(txt));
    }

    private TMP_Text CreatePopup()
    {
        var go = new GameObject("JudgePopup");
        go.transform.SetParent(popupLayer, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = 44;
        t.fontStyle = FontStyles.Bold | FontStyles.Italic;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        t.rectTransform.sizeDelta = new Vector2(360, 70);
        return t;
    }

    private IEnumerator PopupRise(TMP_Text txt)
    {
        float dur = 0.55f, t = 0f;
        Vector2 start = txt.rectTransform.anchoredPosition;
        Color c = txt.color;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = t / dur;
            txt.rectTransform.anchoredPosition = start + new Vector2(0f, 70f * k);
            txt.rectTransform.localScale = Vector3.one * (1f + 0.35f * Mathf.Clamp01(1f - k * 4f));
            c.a = 1f - Mathf.Clamp01((k - 0.45f) / 0.55f);
            txt.color = c;
            yield return null;
        }
        txt.gameObject.SetActive(false);
        _popupPool.Enqueue(txt);
    }

    private IEnumerator Flash(Color c)
    {
        float dur = 0.25f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            Color col = c;
            col.a = 0.25f * (1f - t / dur);
            flashImage.color = col;
            yield return null;
        }
        Color end = c; end.a = 0f;
        flashImage.color = end;
    }

    private IEnumerator Shake(float dur, float magnitude)
    {
        float t = 0f;
        while (t < dur && cam != null)
        {
            t += Time.deltaTime;
            float damper = 1f - t / dur;
            cam.transform.localPosition = _camBasePos +
                (Vector3)(Random.insideUnitCircle * magnitude * damper);
            yield return null;
        }
        if (cam != null) cam.transform.localPosition = _camBasePos;
    }

    private IEnumerator Banner(string msg)
    {
        bannerText.text = msg;
        bannerText.color = new Color(1f, 0.85f, 0.2f, 1f);
        float dur = 1.1f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = t / dur;
            bannerText.transform.localScale = Vector3.one * (1f + 0.5f * Mathf.Clamp01(1f - k * 5f));
            var c = bannerText.color;
            c.a = 1f - Mathf.Clamp01((k - 0.6f) / 0.4f);
            bannerText.color = c;
            yield return null;
        }
        bannerText.text = "";
    }
}
