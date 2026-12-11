using UnityEngine;

/// <summary>
/// Đèn chớp: bật sáng rồi tắt dần trong duration giây, xong thì tự xóa cả object.
/// Dùng cho hiệu ứng lóe sáng (cảnh báo đòn không đỡ được...).
/// </summary>
[RequireComponent(typeof(Light))]
public class FadeLight : MonoBehaviour
{
    [Tooltip("Thời gian tắt dần (giây)")]
    public float duration = 0.45f;
    [Tooltip("Xóa object khi tắt hẳn (tắt nếu object còn hiệu ứng khác cần sống lâu hơn)")]
    public bool destroyWhenDone = false;

    Light lt;
    float startIntensity, t;

    void Awake()
    {
        lt = GetComponent<Light>();
        startIntensity = lt.intensity;
    }

    void Update()
    {
        t += Time.deltaTime;
        float k = Mathf.Clamp01(t / Mathf.Max(0.01f, duration));
        lt.intensity = startIntensity * (1f - k) * (1f - k);   // tắt nhanh lúc đầu, chậm dần về sau
        if (k >= 1f)
        {
            lt.enabled = false;
            if (destroyWhenDone) Destroy(gameObject);
            else enabled = false;
        }
    }
}
