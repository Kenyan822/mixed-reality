using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 曲の再生位置を「正確に」管理するクラス。
/// 音ゲーでは Time.time ではなくオーディオのクロック(dspTime)を使うのが鉄則。
///
/// v2: 分離済みステム(drums/bass/vocals/other)を複数のAudioSourceで
/// 「同じdspTimeに」PlayScheduledしてサンプル精度で同時再生する。
/// プレイヤーの演奏パート(playableステム)は音量を下げて再生し、
/// 叩いた瞬間にその楽器の実音(ヒット音)が鳴ることで奏者体験を作る。
/// </summary>
public class Conductor : MonoBehaviour
{
    public static Conductor Instance { get; private set; }

    [Header("曲の設定")]
    public float bpm = 120f;
    [Tooltip("曲が実際に鳴り始めるまでの無音や、譜面との微調整(秒)")]
    public float songOffset = 0f;

    private readonly List<AudioSource> _sources = new List<AudioSource>();
    private double _dspStartTime;   // 曲が鳴り始める(た)瞬間のdspTime
    private float _songLength;
    private bool _isPlaying;

    /// <summary>現在の曲の再生秒数(offset補正済み)。譜面のtimeと比較する基準。</summary>
    public float SongPositionSec { get; private set; }

    public bool IsPlaying => _isPlaying;

    /// <summary>1拍の長さ(秒)。</summary>
    public float BeatDuration => 60f / Mathf.Max(bpm, 1f);

    /// <summary>いまの拍の中での位相 0〜1(0=拍頭)。演出のパルスに使う。</summary>
    public float BeatPhase =>
        _isPlaying && SongPositionSec > 0f
            ? Mathf.Repeat(SongPositionSec / BeatDuration, 1f) : 0f;

    /// <summary>曲が最後まで再生し終わったか(リザルト表示のトリガー)。</summary>
    public bool IsFinished => _isPlaying && SongPositionSec > _songLength + 0.8f;

    void Awake() { Instance = this; }

    /// <summary>旧形式: BGM1本で再生開始。</summary>
    public void StartSong(AudioClip clip)
    {
        StartStems(new[] { clip }, new[] { 1f });
    }

    /// <summary>
    /// 複数ステムを同時刻にスケジュール再生する。volumes[i]がダッキング音量。
    /// 少し先の時刻を予約することで全ステムがサンプル精度で揃う。
    /// </summary>
    public void StartStems(AudioClip[] clips, float[] volumes)
    {
        StopSong();

        double startAt = AudioSettings.dspTime + 0.4;   // 0.4秒後に一斉スタート
        _songLength = 0f;
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null) continue;
            AudioSource src = GetSource(i);
            src.clip = clips[i];
            src.volume = volumes != null && i < volumes.Length ? volumes[i] : 1f;
            src.PlayScheduled(startAt);
            _songLength = Mathf.Max(_songLength, clips[i].length);
        }
        _dspStartTime = startAt;
        _isPlaying = true;
        SongPositionSec = -0.4f;
    }

    public void StopSong()
    {
        foreach (var s in _sources) s.Stop();
        _isPlaying = false;
        SongPositionSec = 0f;
    }

    private AudioSource GetSource(int i)
    {
        while (_sources.Count <= i)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            _sources.Add(src);
        }
        return _sources[i];
    }

    void Update()
    {
        if (!_isPlaying) return;
        // dspTime基準で経過秒を計算(フレームレートに依存しない)
        SongPositionSec = (float)(AudioSettings.dspTime - _dspStartTime) - songOffset;
    }
}
