using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Video See-Through(Class02)の実装。
/// PCのWebカメラ映像を画面全体の背景に表示する。この上に仮想楽器とノーツを重ねる。
/// 鏡のように左右反転して表示するので、手を動かした向きと画面が一致する。
/// HandHitDetector がこの Cam を読んで手の動きを検出する。
///
/// カメラ選択:
///  - 既定は内蔵(自分の)カメラ。起動時に全カメラ名を Console に出力。
///  - deviceName に名前を入れるとそれを使う(部分一致可)。preferExternalCamera=ONで外部優先。
///  - ★Play中に [C] キー(cycleCameraKey)で利用可能なカメラを順番に切り替えられる★
///    → Mac内蔵 ⇔ スマホ(Continuity Camera)などを、Inspectorを触らず即切替。
/// </summary>
[RequireComponent(typeof(RawImage))]
public class WebcamBackground : MonoBehaviour
{
    /// <summary>他スクリプト(手検出・物体検出)から参照するカメラテクスチャ。</summary>
    public WebCamTexture Cam { get; private set; }

    [Tooltip("鏡のように左右反転して表示する。前面/内蔵カメラ向け。背面カメラ等はOFF")]
    public bool mirror = true;

    [Header("カメラ選択")]
    [Tooltip("使うカメラ名(部分一致可)。空なら自動選択。起動時にConsoleへ全カメラ名を出力")]
    public string deviceName = "";

    [Tooltip("ONにすると、deviceNameが空のとき内蔵(MacBook/FaceTime等)以外の外部カメラ(スマホ等)を優先。" +
             "既定OFF=自分の内蔵カメラ。Play中は[C]キーでも切り替えられる")]
    public bool preferExternalCamera = false;

    [Tooltip("Play中にこのキーを押すと、利用可能なカメラを順番に切り替える")]
    public KeyCode cycleCameraKey = KeyCode.C;

    [Header("要求解像度・FPS(0なら既定)")]
    public int requestedWidth = 0;
    public int requestedHeight = 0;
    public int requestedFps = 0;

    private RawImage _raw;
    private bool _mirrorApplied;
    private int _deviceIndex = -1;

    void Start()
    {
        _raw = GetComponent<RawImage>();

        var devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            Debug.LogWarning("カメラが見つかりません。背景なしで動作します。");
            return;
        }

        string list = "";
        for (int i = 0; i < devices.Length; i++)
            list += $"\n  [{i}] \"{devices[i].name}\"{(devices[i].isFrontFacing ? " (front)" : "")}";
        Debug.Log($"[WebcamBackground] 利用可能なカメラ {devices.Length}台:{list}" +
                  $"\n → Play中に [{cycleCameraKey}] キーで切り替えできます");

        _deviceIndex = ChooseIndex(devices);
        StartCamera(devices[_deviceIndex].name);
    }

    void Update()
    {
        // Inspectorで mirror を切り替えたら(Play中でも)表示に即反映
        if (Cam != null && mirror != _mirrorApplied) ApplyMirror();

        // [C] などで利用可能なカメラを順に切り替え
        if (Input.GetKeyDown(cycleCameraKey)) CycleCamera();
    }

    /// <summary>deviceName指定 → 外部優先 → 既定(先頭=内蔵) の順で使うカメラのindexを決める。</summary>
    private int ChooseIndex(WebCamDevice[] devices)
    {
        if (!string.IsNullOrEmpty(deviceName))
        {
            for (int i = 0; i < devices.Length; i++)
                if (devices[i].name == deviceName) return i;
            for (int i = 0; i < devices.Length; i++)
                if (devices[i].name.ToLower().Contains(deviceName.ToLower())) return i;
            Debug.LogWarning($"[WebcamBackground] 指定カメラ \"{deviceName}\" が見つかりません。自動選択に切替。");
        }

        if (preferExternalCamera)
        {
            for (int i = 0; i < devices.Length; i++)
            {
                string n = devices[i].name.ToLower();
                bool skip = n.Contains("facetime") || n.Contains("built-in") ||
                            n.Contains("built in") || n.Contains("internal") ||
                            n.Contains("macbook") || n.Contains("imac") ||
                            n.Contains("capture screen") || n.Contains("screen capture");
                if (!skip) return i;
            }
        }

        return 0;   // 先頭(内蔵カメラ)
    }

    /// <summary>Play中に次の利用可能カメラへ切り替える。</summary>
    private void CycleCamera()
    {
        var devices = WebCamTexture.devices;
        if (devices.Length <= 1)
        {
            Debug.Log("[WebcamBackground] 切り替えられるカメラが1台以下です。");
            return;
        }
        _deviceIndex = (_deviceIndex + 1) % devices.Length;
        StartCamera(devices[_deviceIndex].name);
    }

    /// <summary>指定名のカメラを開始する(既存があれば止めてから差し替え)。</summary>
    private void StartCamera(string name)
    {
        if (Cam != null) Cam.Stop();
        Cam = (requestedWidth > 0 && requestedHeight > 0)
            ? new WebCamTexture(name, requestedWidth, requestedHeight, requestedFps > 0 ? requestedFps : 30)
            : new WebCamTexture(name);
        _raw.texture = Cam;
        ApplyMirror();
        Cam.Play();
        Debug.Log($"[WebcamBackground] 使用カメラ: \"{name}\"");
    }

    /// <summary>uvRect で左右反転を適用/解除する(レイアウトに影響を与えずに鏡像化)。</summary>
    private void ApplyMirror()
    {
        if (_raw == null) _raw = GetComponent<RawImage>();
        _raw.uvRect = mirror ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
        _mirrorApplied = mirror;
    }

    void OnDisable()
    {
        if (Cam != null) Cam.Stop();
    }
}
