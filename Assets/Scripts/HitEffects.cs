using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ヒット時の演出:パーティクル爆発 + 画面フラッシュ。
/// 判定に応じて色を変える。
/// </summary>
public class HitEffects : MonoBehaviour
{
    public Camera cam;
    public ParticleSystem burstPrefab;
    public Image flashImage;        // 全画面の白Image(通常alpha0)
    [Tooltip("パーティクルを出すカメラからの距離")]
    public float nearZ = 6f;

    void Awake() { if (cam == null) cam = Camera.main; }

    public void Emit(int padIndex, Judgement j)
    {
        Pad pad = GameManager.Instance != null ? GameManager.Instance.GetPad(padIndex) : null;
        if (pad == null) return;

        Color c = j == Judgement.Perfect ? new Color(1f, 0.85f, 0.2f)
                : j == Judgement.Great ? new Color(0.3f, 0.9f, 1f)
                : new Color(0.5f, 1f, 0.6f);

        if (burstPrefab != null)
        {
            if (cam == null) cam = Camera.main;
            Vector3 screen = RectTransformUtility.WorldToScreenPoint(null, pad.Rect.position);
            Vector3 world = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, nearZ));

            var ps = Instantiate(burstPrefab, world, Quaternion.identity);
            var main = ps.main;
            main.startColor = c;
            ps.Play();
            Destroy(ps.gameObject, 1.5f);
        }

        if (flashImage != null && j == Judgement.Perfect)
        {
            StopAllCoroutines();
            StartCoroutine(Flash(c));
        }
    }

    private IEnumerator Flash(Color c)
    {
        float dur = 0.25f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            Color col = c;
            col.a = 0.3f * (1f - t / dur);
            flashImage.color = col;
            yield return null;
        }
        Color end = c; end.a = 0f;
        flashImage.color = end;
    }
}
