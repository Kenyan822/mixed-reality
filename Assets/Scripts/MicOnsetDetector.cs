using UnityEngine;

/// <summary>
/// ★差別化の核★ マイクで「実物を叩いた打音」を検出する。
/// 音量(RMS)が急に上がった瞬間(オンセット)を発火とみなす。
///
/// 注意: マイクだけでは「どのパッドを叩いたか」は分からない。
/// そこで「今まさに叩くべき最も近いノーツのパッド」を狙われたとみなして判定する。
/// (静かな環境が前提。誤検出はしきい値と不応時間で抑える)
/// </summary>
public class MicOnsetDetector : MonoBehaviour
{
    [Header("検出パラメータ")]
    [Tooltip("この音量を超えたら打音とみなす(0〜1、環境に合わせ調整)")]
    public float threshold = 0.08f;
    [Tooltip("連続発火を防ぐ最短間隔(秒)")]
    public float refractorySec = 0.12f;

    [Header("参照")]
    public NoteSpawner spawner;
    public JudgeManager judge;
    public bool micEnabled = false;   // インスペクタで切替(まずキーボードで動作確認推奨)

    private AudioClip _micClip;
    private string _device;
    private const int SampleWindow = 256;
    private float _lastFireTime;

    void Start()
    {
        if (!micEnabled) return;
        if (Microphone.devices.Length == 0)
        {
            Debug.LogWarning("マイクが見つかりません。キーボード入力で動作します。");
            micEnabled = false;
            return;
        }
        _device = Microphone.devices[0];
        _micClip = Microphone.Start(_device, true, 1, 44100);
    }

    void Update()
    {
        if (!micEnabled || _micClip == null) return;

        float level = GetMicLevel();
        if (level > threshold && Time.time - _lastFireTime > refractorySec)
        {
            _lastFireTime = Time.time;
            FireNearestNote();
        }
    }

    /// <summary>現在のマイク音量(RMS)を返す。</summary>
    private float GetMicLevel()
    {
        int pos = Microphone.GetPosition(_device) - SampleWindow + 1;
        if (pos < 0) return 0f;

        float[] samples = new float[SampleWindow];
        _micClip.GetData(samples, pos);

        float sum = 0f;
        for (int i = 0; i < SampleWindow; i++)
            sum += samples[i] * samples[i];
        return Mathf.Sqrt(sum / SampleWindow);
    }

    /// <summary>いま時間的に最も近いノーツのパッドを叩いたことにする。</summary>
    private void FireNearestNote()
    {
        float songPos = Conductor.Instance.SongPositionSec;
        int bestPad = -1;
        float bestDiff = float.MaxValue;
        foreach (var note in spawner.ActiveNotes)
        {
            if (note == null || !note.IsAlive) continue;
            float diff = Mathf.Abs(note.data.time - songPos);
            if (diff < bestDiff) { bestDiff = diff; bestPad = note.data.pad; }
        }
        if (bestPad >= 0)
            judge.OnHit(bestPad);
    }
}
