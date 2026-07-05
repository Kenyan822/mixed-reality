using UnityEngine;

public enum Judgement { Perfect, Great, Good, Miss }

/// <summary>
/// ヒット判定とスコア管理。判定を4段階に細分化し、演出(HitEffects)を発火する。
/// 叩かず通り過ぎたノーツは自動でMiss＆コンボ切れにする。
/// v2: BIGノーツはスコア2倍、精度(Accuracy)と判定内訳を集計してリザルトに渡す。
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

    private readonly int[] _counts = new int[4];   // Perfect/Great/Good/Miss の回数

    public int GetCount(Judgement j) => _counts[(int)j];
    public int TotalJudged => _counts[0] + _counts[1] + _counts[2] + _counts[3];

    /// <summary>重み付き精度 0〜1 (Perfect=1, Great=2/3, Good=1/3, Miss=0)。</summary>
    public float Accuracy01
    {
        get
        {
            int total = TotalJudged;
            if (total == 0) return 1f;
            return (_counts[0] * 3f + _counts[1] * 2f + _counts[2] * 1f) / (total * 3f);
        }
    }

    public void ResetStats()
    {
        Score = 0; Combo = 0; MaxCombo = 0;
        for (int i = 0; i < _counts.Length; i++) _counts[i] = 0;
    }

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
                RegisterJudgement(Judgement.Miss, n.data.pad, 1, n.data.type == 1);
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

        // 曲が始まっていない/近くにノーツがない → お試し演奏(ペナルティなし)
        if (Conductor.Instance == null || !Conductor.Instance.IsPlaying) return;
        if (best == null) return;

        if (bestDiff > 0.30f) return;   // ノーツから遠い打撃は自由演奏(誤検出で罰しない)
        if (bestDiff > goodWindow)
        {
            RegisterJudgement(Judgement.Miss, padIndex, 0, false);
            return;
        }

        int timing = (songPos - best.data.time) > 0 ? 1 : -1;   // +1=遅い, -1=早い
        Judgement j = bestDiff <= perfectWindow ? Judgement.Perfect
                    : bestDiff <= greatWindow ? Judgement.Great
                    : Judgement.Good;
        best.Judged = true;
        RegisterJudgement(j, padIndex, j == Judgement.Perfect ? 0 : timing, best.data.type == 1);
        best.Kill();
    }

    private void RegisterJudgement(Judgement j, int padIndex, int timing, bool big)
    {
        int baseScore = j == Judgement.Perfect ? 300
                      : j == Judgement.Great ? 200
                      : j == Judgement.Good ? 100 : 0;
        Score += baseScore * (big ? 2 : 1);
        if (j == Judgement.Miss) Combo = 0; else Combo++;
        if (Combo > MaxCombo) MaxCombo = Combo;
        _counts[(int)j]++;

        if (effects != null)
        {
            effects.Emit(padIndex, j, big);
            if (Combo > 0 && Combo % 50 == 0)
                effects.ComboMilestone(Combo);
        }

        if (GameManager.Instance != null && GameManager.Instance.ui != null)
            GameManager.Instance.ui.ShowJudgement(j, Combo, Score, timing, Accuracy01);
    }
}
