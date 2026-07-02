using UnityEngine;

public enum Judgement { Perfect, Great, Good, Miss }

/// <summary>
/// ヒット判定とスコア管理。判定を4段階に細分化し、演出(HitEffects)を発火する。
/// 叩かず通り過ぎたノーツは自動でMiss＆コンボ切れにする。
/// </summary>
public class JudgeManager : MonoBehaviour
{
    [Header("判定窓(秒)。狭いほどシビア")]
    public float perfectWindow = 0.045f;
    public float greatWindow = 0.09f;
    public float goodWindow = 0.14f;

    [Header("参照")]
    public NoteSpawner spawner;
    public HitEffects effects;

    public int Score { get; private set; }
    public int Combo { get; private set; }
    public int MaxCombo { get; private set; }

    void Update()
    {
        if (Conductor.Instance == null || spawner == null) return;
        float songPos = Conductor.Instance.SongPositionSec;

        // 見逃し(通り過ぎた)ノーツを Miss にする
        foreach (var n in spawner.ActiveNotes)
        {
            if (n == null || !n.IsAlive || n.Judged) continue;
            if (songPos - n.data.time > goodWindow)
            {
                n.Judged = true;
                RegisterJudgement(Judgement.Miss, n.data.pad, 1);
                n.Kill();
            }
        }
    }

    /// <summary>指定パッドが叩かれたとき呼ぶ(手検出・キー・タップ共通)。</summary>
    public void OnHit(int padIndex)
    {
        float songPos = Conductor.Instance != null ? Conductor.Instance.SongPositionSec : 0f;

        NoteView best = null;
        float bestDiff = float.MaxValue;
        foreach (var n in spawner.ActiveNotes)
        {
            if (n == null || !n.IsAlive || n.Judged) continue;
            if (n.data.pad != padIndex) continue;
            float d = Mathf.Abs(n.data.time - songPos);
            if (d < bestDiff) { bestDiff = d; best = n; }
        }

        // 楽器音は判定に関わらず必ず鳴らす(叩いた感=クロスモーダル)
        Pad pad = GameManager.Instance.GetPad(padIndex);
        if (pad != null) pad.Hit();

        if (best == null || bestDiff > goodWindow)
        {
            RegisterJudgement(Judgement.Miss, padIndex, 0);
            return;
        }

        int timing = (songPos - best.data.time) > 0 ? 1 : -1;   // +1=遅い, -1=早い
        Judgement j = bestDiff <= perfectWindow ? Judgement.Perfect
                    : bestDiff <= greatWindow ? Judgement.Great
                    : Judgement.Good;
        best.Judged = true;
        RegisterJudgement(j, padIndex, j == Judgement.Perfect ? 0 : timing);
        best.Kill();
    }

    private void RegisterJudgement(Judgement j, int padIndex, int timing)
    {
        switch (j)
        {
            case Judgement.Perfect: Score += 300; Combo++; break;
            case Judgement.Great:   Score += 200; Combo++; break;
            case Judgement.Good:    Score += 100; Combo++; break;
            case Judgement.Miss:    Combo = 0;    break;
        }
        if (Combo > MaxCombo) MaxCombo = Combo;

        if (effects != null && j != Judgement.Miss)
            effects.Emit(padIndex, j);

        if (GameManager.Instance != null && GameManager.Instance.ui != null)
            GameManager.Instance.ui.ShowJudgement(j, Combo, Score, timing);
    }
}
