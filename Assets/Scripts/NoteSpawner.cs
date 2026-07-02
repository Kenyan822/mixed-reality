using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 譜面を見て3Dノーツを生成する。
/// 各パッドの画面位置を3D空間の座標に変換し、奥から手前(パッド)へ飛ばす。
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

    void Awake() { if (cam == null) cam = Camera.main; }

    public void Setup(Beatmap map)
    {
        _map = map;
        _nextIndex = 0;
        _active.Clear();
    }

    void Update()
    {
        if (_map == null) return;
        if (cam == null) cam = Camera.main;
        float songPos = Conductor.Instance.SongPositionSec;

        while (_nextIndex < _map.notes.Count &&
               songPos >= _map.notes[_nextIndex].time - _map.approachTime)
        {
            Spawn(_map.notes[_nextIndex]);
            _nextIndex++;
        }

        _active.RemoveAll(n => n == null || !n.IsAlive);
    }

    private void Spawn(NoteData note)
    {
        Pad pad = GameManager.Instance.GetPad(note.pad);
        if (pad == null || cam == null) return;

        // パッドの画面位置 → 3Dワールド座標(近距離=到達点, 遠距離=出現点)
        Vector3 padScreen = RectTransformUtility.WorldToScreenPoint(null, pad.Rect.position);
        Vector3 target = cam.ScreenToWorldPoint(new Vector3(padScreen.x, padScreen.y, nearZ));
        Vector3 start = cam.ScreenToWorldPoint(new Vector3(padScreen.x, padScreen.y + spawnScreenYOffset, farZ));

        GameObject go = Instantiate(notePrefab);
        NoteView view = go.GetComponent<NoteView>();
        view.Init(note, start, target, _map.approachTime, spin);

        ApplyColor(go, padColors[note.pad % padColors.Length]);
        _active.Add(view);
    }

    private void ApplyColor(GameObject go, Color c)
    {
        var r = go.GetComponentInChildren<Renderer>();
        if (r != null)
        {
            r.material.color = c;
            if (r.material.HasProperty("_BaseColor")) r.material.SetColor("_BaseColor", c);
        }
        var tr = go.GetComponentInChildren<TrailRenderer>();
        if (tr != null)
        {
            tr.startColor = c;
            tr.endColor = new Color(c.r, c.g, c.b, 0f);
        }
    }
}
