using System.Collections;
using UnityEngine;
using TMPro;

/// <summary>
/// スコア・コンボ・判定・タイミング(早い/遅い)・精度の表示。
/// 判定文字とコンボは弾む(パンチ)演出付き。
/// v2: 曲終了時にランク(SS/S/A/B/C)付きのリザルト画面を出す。
/// </summary>
public class ScoreUI : MonoBehaviour
{
    public TMP_Text scoreText;
    public TMP_Text comboText;
    public TMP_Text judgeText;
    public TMP_Text timingText;   // FAST / SLOW
    public TMP_Text accText;      // 精度%

    [Header("リザルト画面")]
    public GameObject resultPanel;
    public TMP_Text resultRankText;
    public TMP_Text resultStatsText;

    /// <summary>案内メッセージ(消えずに残す)。空文字で消す。</summary>
    public void ShowMessage(string msg)
    {
        StopAllCoroutines();
        if (judgeText) { judgeText.text = msg; judgeText.color = Color.white; judgeText.transform.localScale = Vector3.one; }
        if (timingText) timingText.text = "";
    }

    public void ShowJudgement(Judgement j, int combo, int score, int timing, float acc01)
    {
        StopAllCoroutines();

        if (scoreText) scoreText.text = $"Score: {score}";
        if (accText) accText.text = $"Acc: {acc01 * 100f:F1}%";

        if (comboText)
        {
            comboText.text = combo > 0 ? $"{combo} COMBO" : "";
            if (combo > 0) StartCoroutine(Punch(comboText.transform, 0.3f));
        }

        if (judgeText)
        {
            string t; Color c;
            switch (j)
            {
                case Judgement.Perfect: t = "PERFECT"; c = new Color(1f, 0.85f, 0.2f); break;
                case Judgement.Great:   t = "GREAT";   c = new Color(0.3f, 0.9f, 1f);  break;
                case Judgement.Good:    t = "GOOD";    c = new Color(0.5f, 1f, 0.6f);   break;
                default:                t = "MISS";    c = new Color(1f, 0.3f, 0.3f);   break;
            }
            judgeText.text = t;
            judgeText.color = c;
            StartCoroutine(PunchAndFade(judgeText));
        }

        if (timingText)
        {
            timingText.text = (j == Judgement.Miss || timing == 0) ? ""
                            : timing < 0 ? "FAST" : "SLOW";
            timingText.color = timing < 0 ? new Color(0.5f, 0.7f, 1f) : new Color(1f, 0.7f, 0.5f);
        }
    }

    /// <summary>曲終了時のリザルト。精度からランクを決めて表示する。</summary>
    public void ShowResult(int score, int maxCombo, int perfect, int great, int good, int miss, float acc01)
    {
        if (resultPanel == null) return;
        ShowMessage("");

        string rank = acc01 >= 0.95f ? "SS"
                    : acc01 >= 0.90f ? "S"
                    : acc01 >= 0.80f ? "A"
                    : acc01 >= 0.65f ? "B" : "C";

        resultPanel.SetActive(true);
        if (resultRankText) resultRankText.text = rank;
        if (resultStatsText)
            resultStatsText.text =
                $"Score  {score}\n" +
                $"Accuracy  {acc01 * 100f:F1}%\n" +
                $"Max Combo  {maxCombo}\n\n" +
                $"PERFECT {perfect}   GREAT {great}\n" +
                $"GOOD {good}   MISS {miss}\n\n" +
                "Press R to play again";
        StartCoroutine(ResultIntro());
    }

    public void HideResult()
    {
        if (resultPanel != null) resultPanel.SetActive(false);
    }

    private IEnumerator ResultIntro()
    {
        var cg = resultPanel.GetComponent<CanvasGroup>();
        if (cg == null) cg = resultPanel.AddComponent<CanvasGroup>();
        float dur = 0.5f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            cg.alpha = t / dur;
            if (resultRankText)
                resultRankText.transform.localScale = Vector3.one * (1f + 1.5f * (1f - t / dur));
            yield return null;
        }
        cg.alpha = 1f;
        if (resultRankText) resultRankText.transform.localScale = Vector3.one;
    }

    private IEnumerator Punch(Transform tr, float amount)
    {
        float dur = 0.15f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float s = 1f + amount * (1f - t / dur);
            tr.localScale = Vector3.one * s;
            yield return null;
        }
        tr.localScale = Vector3.one;
    }

    private IEnumerator PunchAndFade(TMP_Text txt)
    {
        Transform tr = txt.transform;
        Color c = txt.color; c.a = 1f; txt.color = c;
        float dur = 0.55f, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float s = 1f + 0.4f * Mathf.Clamp01(1f - t / 0.12f);
            tr.localScale = Vector3.one * s;
            c.a = 1f - Mathf.Clamp01((t - 0.3f) / 0.25f);
            txt.color = c;
            yield return null;
        }
        tr.localScale = Vector3.one;
        c.a = 0f; txt.color = c;
    }
}
