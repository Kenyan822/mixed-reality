using UnityEngine;

/// <summary>
/// 1つの3Dノーツ。3D空間を「奥から手前」へ飛んでくる。
/// 遠く(小さい)→近く(大きい)へ動くので、遠近で自然に拡大し立体感が出る。
/// さらに自転してトレイル(軌跡)を引く。
/// </summary>
public class NoteView : MonoBehaviour
{
    public NoteData data;
    public bool IsAlive { get; private set; } = true;
    public bool Judged { get; set; }

    private Vector3 _start, _target;
    private float _approach;
    private Vector3 _spin;

    public void Init(NoteData note, Vector3 startWorld, Vector3 targetWorld, float approach, Vector3 spinDegPerSec)
    {
        data = note;
        _start = startWorld;
        _target = targetWorld;
        _approach = approach;
        _spin = spinDegPerSec;
        transform.position = startWorld;
    }

    void Update()
    {
        if (!IsAlive || Conductor.Instance == null) return;

        float songPos = Conductor.Instance.SongPositionSec;
        // 0=出現, 1=パッド到達
        float progress = 1f - (data.time - songPos) / _approach;
        transform.position = Vector3.LerpUnclamped(_start, _target, progress);
        transform.Rotate(_spin * Time.deltaTime, Space.Self);

        if (progress > 1.5f) Kill();   // 大きく通り過ぎたら消す
    }

    public void Kill()
    {
        IsAlive = false;
        Destroy(gameObject);
    }
}
