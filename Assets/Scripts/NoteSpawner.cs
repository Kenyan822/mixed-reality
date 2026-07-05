using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 譜面を見て3Dノーツを生成する。
/// 各パッドの画面位置を3D空間の座標に変換し、奥から手前(パッド)へ飛ばす。
/// レーンの端点(出現点→到達点)は LaneHighway も参照して光の道を描く。
/// </summary>
public class NoteSpawner : MonoBehaviour
{
    [Header("参照")]
    public GameObject notePrefab;   // NoteView付きの3Dプレハブ
    public Camera cam;              // ノーツを写すカメラ(Main Camera)

    [Header("飛び方")]
    [Tooltip("パッド到達時のカメラからの距離(小さいほど大きく見える)")]
    public float nearZ = 6f;
    [Tooltip("出現時のカメラからの距離(大きいほど小さく=遠くから来る)")]
    public float farZ = 42f;
    [Tooltip("出現位置を画面上方向にどれだけずらすか(px)")]
    public float spawnScreenYOffset = 200f;
    public Vector3 spin = new Vector3(60f, 90f, 30f);

    [Header("パッド別の色")]
    public Color[] padColors = {
        new Color(1f, 0.25f, 0.35f),
        new Color(0.25f, 0.8f, 1f),
        new Color(1f, 0.85f, 0.2f),
        new Color(0.4f, 1f, 0.55f),
    };

    private Beatmap _map;
    private int _nextIndex;
    private readonly List<NoteView> _active = new List<NoteView>();

    public IReadOnlyList<NoteView> ActiveNotes => _active;

    public Color GetPadColor(int pad) => padColors[Mathf.Abs(pad) % padColors.Length];

    void Awake() { if (cam == null) cam = Camera.main; }

    public void Setup(Beatmap map)
    {
        _map = map;
        _nextIndex = 0;
        _active.Clear();
    }

    public void Clear()
    {
        foreach (var n in _active) if (n != null) n.Kill();
        _active.Clear();
        _map = null;
    }

    void Update()
    {
        if (_map == null) return;
        if (cam == null) cam = Camera.main;
        if (Conductor.Instance == null) return;   // 曲管理が未初期化の間は何もしない(NRE防止)
        float songPos = Conductor.Instance.SongPositionSec;

        while (_nextIndex < _map.notes.Count &&
               songPos >= _map.notes[_nextIndex].time - _map.approachTime)
        {
            Spawn(_map.notes[_nextIndex]);
            _nextIndex++;
        }

        _active.RemoveAll(n => n == null || !n.IsAlive);
    }

    /// <summary>パッドのレーン端点(遠くの出現点→手前の到達点)をワールド座標で返す。</summary>
    public bool TryGetLane(int padIndex, out Vector3 start, out Vector3 target)
    {
        start = target = Vector3.zero;
        Pad pad = GameManager.Instance != null ? GameManager.Instance.GetPad(padIndex) : null;
        if (pad == null || cam == null) return false;

        Vector3 padScreen = RectTransformUtility.WorldToScreenPoint(null, pad.Rect.position);
        target = cam.ScreenToWorldPoint(new Vector3(padScreen.x, padScreen.y, nearZ));
        start = cam.ScreenToWorldPoint(new Vector3(padScreen.x, padScreen.y + spawnScreenYOffset, farZ));
        return true;
    }

    private void Spawn(NoteData note)
    {
        if (!TryGetLane(note.pad, out Vector3 start, out Vector3 target)) return;

        GameObject go = Instantiate(notePrefab);
        NoteView view = go.GetComponent<NoteView>();
        view.Init(note, start, target, _map.approachTime, spin);
        view.SetVisual(GetPadColor(note.pad), note.type == 1);
        _active.Add(view);
    }
}
