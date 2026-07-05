using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 画面上の「仮想楽器」1つ。カメラ映像に重なって表示され、
/// その領域で手の動き(モーション)が検出されると鳴る。楽器音を1つ持つ。
/// v2: 次のノーツに合わせて縮む「接近リング」でタイミングを可視化し、
/// 拍に合わせて全体が軽く脈動する(ゲーセンのレセプタ風)。
/// </summary>
public class Pad : MonoBehaviour
{
    public int padIndex;
    public AudioClip instrumentSound;   // このパッドを叩いたときに鳴る音(曲から抽出した実音)
    public string instrumentName = "Drum";

    [Header("見た目")]
    public Image ring;                  // パッドの枠(叩くと光らせる用)
    public Image approachRing;          // 次ノーツのタイミングで縮むリング
    public TMP_Text label;              // 楽器名の表示(任意)

    [Tooltip("叩く位置の丸い目印(本体・リング・接近リング)を隠す。実物の楽器感を保つため既定でON。" +
             "タイミングは流れてくるノーツと道(レーン)で示す。名前ラベルは残る")]
    public bool hideMarkers = true;

    public RectTransform Rect { get; private set; }

    private AudioSource _audio;
    private Vector3 _baseScale = Vector3.one;
    private Image _body;                 // パッド本体の丸(自分のImage)

    void Awake()
    {
        Rect = GetComponent<RectTransform>();
        _body = GetComponent<Image>();
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _baseScale = transform.localScale;
    }

    void Start()
    {
        if (label != null) label.text = instrumentName;
        if (approachRing != null) approachRing.enabled = false;

        // 丸い目印を隠す(実物の上に円が乗らないようにする)。ラベルは残す。
        if (hideMarkers)
        {
            if (_body != null) _body.enabled = false;
            if (ring != null) ring.enabled = false;
            if (approachRing != null) approachRing.enabled = false;
        }
    }

    void Update()
    {
        var conductor = Conductor.Instance;
        bool playing = conductor != null && conductor.IsPlaying;

        // 拍に同期した軽い脈動
        float pulse = playing ? Mathf.Pow(1f - conductor.BeatPhase, 3f) : 0f;
        transform.localScale = _baseScale * (1f + 0.05f * pulse);

        UpdateApproachRing(playing);
    }

    /// <summary>このパッドに向かう直近ノーツの残り時間でリングを縮める(2.2倍→1.0倍)。</summary>
    private void UpdateApproachRing(bool playing)
    {
        if (approachRing == null || hideMarkers) return;

        NoteView next = null;
        float bestDt = float.MaxValue;
        if (playing && GameManager.Instance != null && GameManager.Instance.spawner != null)
        {
            float songPos = Conductor.Instance.SongPositionSec;
            foreach (var n in GameManager.Instance.spawner.ActiveNotes)
            {
                if (n == null || !n.IsAlive || n.Judged || n.data.pad != padIndex) continue;
                float dt = n.data.time - songPos;
                if (dt > -0.05f && dt < bestDt) { bestDt = dt; next = n; }
            }
        }

        if (next == null)
        {
            approachRing.enabled = false;
            return;
        }

        float t = Mathf.Clamp01(bestDt / Mathf.Max(0.01f, GameManager.Instance.ApproachTime));
        approachRing.enabled = true;
        approachRing.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.0f, 2.2f, t);
        var c = approachRing.color;
        c.a = Mathf.Lerp(0.95f, 0.25f, t);
        approachRing.color = c;
    }

    /// <summary>叩かれたときに楽器音を鳴らし、枠を光らせる。</summary>
    public void Hit()
    {
        if (instrumentSound != null)
            _audio.PlayOneShot(instrumentSound);
        if (ring != null && !hideMarkers)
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
