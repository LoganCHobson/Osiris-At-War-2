using TMPro;
using UnityEngine;

public class Toast : MonoBehaviour
{
    private const float Duration = 2.4f;
    private const float FadeTime = 0.4f;

    private static Toast instance;

    public CanvasGroup group;
    public TMP_Text label;
    private float shownAt = float.NegativeInfinity;

    public static void Show(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (instance == null)
        {
            instance = UIPrefabs.Spawn<Toast>("Toast");
            if (instance == null) return;
            DontDestroyOnLoad(instance.gameObject);
        }
        instance.label.text = message;
        instance.shownAt = Time.unscaledTime;
    }

    private void Update()
    {
        float age = Time.unscaledTime - shownAt;
        float alpha = age < FadeTime ? age / FadeTime : age < Duration ? 1f : 1f - (age - Duration) / FadeTime;
        group.alpha = Mathf.Clamp01(alpha);
    }
}
