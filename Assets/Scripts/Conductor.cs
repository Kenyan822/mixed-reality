using UnityEngine;

/// <summary>
/// 曲の再生位置を「正確に」管理するクラス。
/// 音ゲーでは Time.time ではなくオーディオのクロック(dspTime)を使うのが鉄則。
/// これで音とノーツのズレを防ぐ。
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class Conductor : MonoBehaviour
{
    public static Conductor Instance { get; private set; }

    [Header("曲の設定")]
    public float bpm = 120f;
    [Tooltip("曲が実際に鳴り始めるまでの無音や、譜面との微調整(秒)")]
    public float songOffset = 0f;

    private AudioSource _audio;
    private double _dspStartTime;   // 曲を再生開始した瞬間のdspTime
    private bool _isPlaying;

    /// <summary>現在の曲の再生秒数(offset補正済み)。譜面のtimeと比較する基準。</summary>
    public float SongPositionSec { get; private set; }

    void Awake()
    {
        Instance = this;
        _audio = GetComponent<AudioSource>();
    }

    /// <summary>曲を頭から再生開始する。</summary>
    public void StartSong(AudioClip clip)
    {
        _audio.clip = clip;
        _dspStartTime = AudioSettings.dspTime;
        _audio.Play();
        _isPlaying = true;
    }

    void Update()
    {
        if (!_isPlaying) return;
        // dspTime基準で経過秒を計算(フレームレートに依存しない)
        SongPositionSec = (float)(AudioSettings.dspTime - _dspStartTime) - songOffset;
    }
}
