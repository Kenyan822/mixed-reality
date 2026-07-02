using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Video See-Through(Class02)の実装。
/// PCのWebカメラ映像を画面全体の背景に表示する。この上に仮想楽器とノーツを重ねる。
/// 鏡のように左右反転して表示するので、手を動かした向きと画面が一致する。
/// HandHitDetector がこの Cam を読んで手の動きを検出する。
/// </summary>
[RequireComponent(typeof(RawImage))]
public class WebcamBackground : MonoBehaviour
{
    /// <summary>他スクリプト(手検出)から参照するためのカメラテクスチャ。</summary>
    public WebCamTexture Cam { get; private set; }

    [Tooltip("鏡のように左右反転して表示する")]
    public bool mirror = true;

    void Start()
    {
        if (WebCamTexture.devices.Length == 0)
        {
            Debug.LogWarning("カメラが見つかりません。背景なしで動作します。");
            return;
        }
        Cam = new WebCamTexture();
        var raw = GetComponent<RawImage>();
        raw.texture = Cam;
        // uvRect で左右反転(レイアウトに影響を与えずに鏡像化)
        if (mirror) raw.uvRect = new Rect(1f, 0f, -1f, 1f);
        Cam.Play();
    }

    void OnDisable()
    {
        if (Cam != null) Cam.Stop();
    }
}
