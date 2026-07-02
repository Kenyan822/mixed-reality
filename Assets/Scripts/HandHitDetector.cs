using UnityEngine;

/// <summary>
/// ★このゲームの核★ Webカメラ映像から「手の動き(モーション)」を検出し、
/// 仮想楽器パッドの領域で大きな動きがあったら「叩いた」として発火する。
///
/// 仕組み(初心者向け):
///  1) 毎フレーム、カメラ画像の各ピクセルの明るさを取得
///  2) 直前フレームとの「差」を、各パッドが占める領域だけ合計する
///  3) 差(=動き)がしきい値を超えたら、そのパッドを叩いたとみなす
/// 手が速く動くほど差が大きくなるので、パッドの上で手を振り下ろすと発火する。
///
/// フルの手指トラッキング(MediaPipe等)ではないが、外部プラグイン不要で
/// 「叩くと鳴る」体験が成立する。精度を上げたくなったら後で差し替え可能。
/// </summary>
public class HandHitDetector : MonoBehaviour
{
    [Header("参照")]
    public WebcamBackground webcam;
    public JudgeManager judge;
    public GameManager game;

    [Header("検出パラメータ")]
    [Tooltip("この動き量を超えたら『叩いた』とみなす(0〜1、環境に合わせ調整)")]
    public float motionThreshold = 0.06f;
    [Tooltip("同じパッドの連続発火を防ぐ最短間隔(秒)")]
    public float refractorySec = 0.25f;
    [Tooltip("ピクセルを間引く量。大きいほど軽いが粗い(4〜10推奨)")]
    public int sampleStep = 6;
    public bool enableDetection = true;

    private Color32[] _cur;
    private Color32[] _prev;
    private float[] _lastFire;

    void Update()
    {
        if (!enableDetection) return;
        WebCamTexture cam = webcam != null ? webcam.Cam : null;
        if (cam == null || cam.width <= 16 || !cam.didUpdateThisFrame) return;

        int w = cam.width, h = cam.height;

        // 初回、またはサイズが変わったらバッファを確保(GC削減のため使い回す)
        if (_cur == null || _cur.Length != w * h)
        {
            _cur = new Color32[w * h];
            _prev = new Color32[w * h];
            cam.GetPixels32(_prev);
            return;   // 1フレーム目は比較対象がないのでスキップ
        }

        cam.GetPixels32(_cur);

        int n = game.PadCount;
        if (_lastFire == null || _lastFire.Length < n)
            _lastFire = new float[Mathf.Max(n, 1)];

        for (int p = 0; p < n; p++)
        {
            Pad pad = game.GetPad(p);
            if (pad == null) continue;

            float motion = RegionMotion(pad.GetNormalizedScreenRect(), w, h);
            if (motion > motionThreshold && Time.time - _lastFire[p] > refractorySec)
            {
                _lastFire[p] = Time.time;
                judge.OnHit(p);
            }
        }

        // 今フレームを次回の「直前フレーム」にする(参照を入れ替えるだけ=軽い)
        var tmp = _prev; _prev = _cur; _cur = tmp;
    }

    /// <summary>
    /// 指定領域(正規化スクリーン座標)内の、直前フレームとの平均明るさ差(0〜1)を返す。
    /// 背景は鏡像表示なので x を反転してテクスチャ座標に対応させる。
    /// </summary>
    private float RegionMotion(Rect nrect, int w, int h)
    {
        bool mirror = webcam.mirror;
        // 鏡像なら、画面右端(x=1)はテクスチャ左端(u=0)に対応
        float uMin = mirror ? 1f - nrect.xMax : nrect.xMin;
        float uMax = mirror ? 1f - nrect.xMin : nrect.xMax;

        int x0 = Mathf.Clamp(Mathf.RoundToInt(uMin * w), 0, w - 1);
        int x1 = Mathf.Clamp(Mathf.RoundToInt(uMax * w), 0, w - 1);
        int y0 = Mathf.Clamp(Mathf.RoundToInt(nrect.yMin * h), 0, h - 1);
        int y1 = Mathf.Clamp(Mathf.RoundToInt(nrect.yMax * h), 0, h - 1);

        long sum = 0; int count = 0;
        for (int y = y0; y <= y1; y += sampleStep)
        {
            int rowBase = y * w;
            for (int x = x0; x <= x1; x += sampleStep)
            {
                int i = rowBase + x;
                int lumCur = (_cur[i].r + _cur[i].g + _cur[i].b) / 3;
                int lumPrev = (_prev[i].r + _prev[i].g + _prev[i].b) / 3;
                sum += Mathf.Abs(lumCur - lumPrev);
                count++;
            }
        }
        return count > 0 ? (sum / (float)count) / 255f : 0f;
    }
}
