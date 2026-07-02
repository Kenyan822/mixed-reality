using System.Collections;
using UnityEngine;
using TMPro;

/// <summary>
/// スコア・コンボ・判定・タイミング(早い/遅い)の表示。
/// 判定文字とコンボは弾む(パンチ)演出付き。
/// </summary>
public class ScoreUI : MonoBehaviour
{
    public TMP_Text scoreText;
    public TMP_Text comboText;
    public TMP_Text judgeText;
    public TMP_Text timingText;   // FAST / SLOW

    /// <summary>案内メッセージ(消えずに残す)。空文字で消す。</summary>
    public void ShowMessage(string msg)
    {
        StopAllCoroutines();
        if (judgeText) { judgeText.text = msg; judgeText.color = Color.white; judgeText.transform.localScale = Vector3.one; }
        if (timingText) timingText.text = "";
    }

    public void ShowJudgement(Judgement j, int combo, int score, int timing)
    {
        StopAllCoroutines();

        if (scoreText) scoreText.text = $"Score: {score}";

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
