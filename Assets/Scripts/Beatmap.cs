using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 譜面データ。ResourcesフォルダのJSONを JsonUtility で読み込む形。
/// Tools/songforge.py が実際の楽曲から自動生成する(demo.json は手書きの例)。
/// 旧形式(audioClipのみ)とも互換: stems が空なら audioClip を1本再生する。
/// </summary>
[Serializable]
public class Beatmap
{
    public string songName;
    public string audioClip;      // 旧形式: Resources/Sounds/ 内のBGM名(拡張子なし)
    public float bpm = 120f;
    public float offset = 0f;     // 曲と譜面の微調整(秒)
    public float approachTime = 2.0f; // ノーツ出現からパッド到達までの秒数

    [Tooltip("ステムやヒット音が入っているResources内フォルダ(例: Songs/funky)")]
    public string songFolder = "";
    public string[] padNames;     // パッドの楽器名(Kick/Snare/Hat/Bass等)
    public string[] hitSounds;    // パッド毎のヒット音ファイル名(songFolder内、空=既定音)
    public List<StemData> stems = new List<StemData>();
    public List<NoteData> notes = new List<NoteData>();
}

/// <summary>分離済みステム1本。playable=プレイヤーの演奏パート(音量を下げて再生)。</summary>
[Serializable]
public class StemData
{
    public string file;
    public float volume = 1f;
    public bool playable;
}

[Serializable]
public class NoteData
{
    public float time;   // 叩くべき瞬間(曲の再生秒数)
    public int pad;      // どのパッドか(0始まり)
    public int type;     // 0=通常, 1=BIG(強アクセント。スコア2倍・演出強化)
}
