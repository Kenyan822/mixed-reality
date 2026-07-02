using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 画面上の「仮想楽器」1つ。カメラ映像に重なって表示され、
/// その領域で手の動き(モーション)が検出されると鳴る。楽器音を1つ持つ。
/// </summary>
public class Pad : MonoBehaviour
{
    public int padIndex;
    public AudioClip instrumentSound;   // このパッドを叩いたときに鳴る楽器音
    public string instrumentName = "Drum";

    [Header("見た目")]
    public Image ring;                  // パッドの枠(叩くと光らせる用)
    public TMP_Text label;              // 楽器名の表示(任意)

    public RectTransform Rect { get; private set; }

    private AudioSource _audio;

    void Awake()
    {
        Rect = GetComponent<RectTransform>();
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
    }

    void Start()
    {
        if (label != null) label.text = instrumentName;
    }

    /// <summary>叩かれたときに楽器音を鳴らし、枠を光らせる。</summary>
    public void Hit()
    {
        if (instrumentSound != null)
            _audio.PlayOneShot(instrumentSound);
        if (ring != null)
            StartCoroutine(FlashRing());
    }

    /// <summary>
    /// このパッドが画面上で占める領域を、正規化スクリーン座標(0〜1, y上向き)で返す。
    /// 手検出がカメラ映像の対応領域を調べるために使う。
    /// ※Canvas は Screen Space - Overlay 前提。
    /// </summary>
    public Rect GetNormalizedScreenRect()
    {
        Vector3[] c = new Vector3[4];
        Rect.GetWorldCorners(c);   // Overlay ではスクリーン(ピクセル)座標が返る
        float xmin = c[0].x, ymin = c[0].y;
        float xmax = c[2].x, ymax = c[2].y;
        return new Rect(
            xmin / Screen.width,
            ymin / Screen.height,
            (xmax - xmin) / Screen.width,
            (ymax - ymin) / Screen.height);
    }

    private System.Collections.IEnumerator FlashRing()
    {
        Color baseColor = ring.color;
        ring.color = Color.white;
        float t = 0f;
        while (t < 0.15f)
        {
            t += Time.deltaTime;
            ring.color = Color.Lerp(Color.white, baseColor, t / 0.15f);
            yield return null;
        }
        ring.color = baseColor;
    }
}
