using System;
using System.Collections.Generic;

/// <summary>
/// 譜面データ。ResourcesフォルダのJSONを JsonUtility で読み込む形。
/// JSON例は Assets/Resources/Beatmaps/demo.json を参照。
/// </summary>
[Serializable]
public class Beatmap
{
    public string songName;
    public string audioClip;      // Resources/Sounds/ 内のBGMファイル名(拡張子なし)
    public float bpm = 120f;
    public float offset = 0f;     // 曲と譜面の微調整(秒)
    public float approachTime = 2.0f; // ノーツが出現してからパッドに着くまでの秒数
    public List<NoteData> notes = new List<NoteData>();
}

[Serializable]
public class NoteData
{
    public float time;   // 叩くべき瞬間(曲の再生秒数)
    public int pad;      // どのパッドか(0始まり)
}
