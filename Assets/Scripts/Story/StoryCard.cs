using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class StoryCard : MonoBehaviour
{
    public const float FadeTime = 1.2f;
    public const float TitleAt = 0.8f;
    public const float CaptionAt = 1.8f;
    public const float TextFade = 1.4f;
    public const float MoteRise = 22f;

    public GameObject root;
    public CanvasGroup group;
    public RawImage[] layers;
    public TMP_Text title;
    public TMP_Text caption;
    public TMP_Text skipHint;
    public Image[] motes;
    public AudioSource voice;

    private StoryCards.Card card;
    private Vector2[] moteHome;
    private float[] moteSeed;
    private float startedAt;
    private float length;
    private float closingAt = -1f;
    private bool wasSuspended;

    public bool Showing { get; private set; }

    private float Now => Time.unscaledTime - startedAt;

    private void Awake()
    {
        if (root != null) root.SetActive(false);
        if (motes == null) return;
        moteHome = new Vector2[motes.Length];
        moteSeed = new float[motes.Length];
    }

    public void Show(StoryCards.Card next)
    {
        card = next;
        Showing = true;
        closingAt = -1f;
        startedAt = Time.unscaledTime;
        root.SetActive(true);
        group.alpha = 0f;
        title.text = card.title ?? "";
        caption.text = card.caption ?? "";
        title.alpha = 0f;
        caption.alpha = 0f;

        for (int i = 0; i < layers.Length; i++)
        {
            StoryCards.Layer layer = i < card.layers.Count ? card.layers[i] : null;
            layers[i].gameObject.SetActive(layer != null);
            if (layer == null) continue;
            Texture2D texture = string.IsNullOrEmpty(layer.image) ? null : Resources.Load<Texture2D>(layer.image);
            layers[i].texture = texture;
            layers[i].color = texture != null ? Color.white : StoryCards.ParseColor(layer.color, Color.black);
        }

        for (int i = 0; i < motes.Length; i++)
        {
            bool on = i < card.motes;
            motes[i].gameObject.SetActive(on);
            moteSeed[i] = Random.value * 100f;
            moteHome[i] = new Vector2(Random.Range(-900f, 900f), Random.Range(-560f, 560f));
        }

        AudioClip clip = string.IsNullOrEmpty(card.voice) ? null : Resources.Load<AudioClip>(card.voice);
        length = Mathf.Max(card.duration, clip != null ? clip.length + 1f : 0f) + FadeTime;
        if (voice != null)
        {
            voice.Stop();
            voice.clip = clip;
            voice.ignoreListenerVolume = true;
            voice.volume = GameSettings.VoiceOutput;
            if (clip != null) voice.Play();
        }

        wasSuspended = GameSpeed.Suspended;
        GameSpeed.SetSuspended(true);
        UIBits.ModalOpen = true;
        Animate();
    }

    private void Update()
    {
        if (!Showing) return;
        if (closingAt < 0f && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space)))
        {
            UIBits.EscapeConsumedFrame = Time.frameCount;
            closingAt = Now;
        }
        if (closingAt < 0f && Now >= length) closingAt = Now;
        if (voice != null && voice.isPlaying) voice.volume = GameSettings.VoiceOutput;
        Animate();
        if (closingAt >= 0f && Now - closingAt >= FadeTime) Close();
    }

    private void Animate()
    {
        float t = Now;
        float fadeIn = Mathf.Clamp01(t / FadeTime);
        float fadeOut = closingAt >= 0f ? 1f - Mathf.Clamp01((t - closingAt) / FadeTime) : 1f;
        group.alpha = Mathf.Min(fadeIn, fadeOut);
        if (voice != null && closingAt >= 0f) voice.volume = GameSettings.VoiceOutput * fadeOut;

        float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(1f, length)));
        for (int i = 0; i < layers.Length && i < card.layers.Count; i++)
        {
            StoryCards.Layer layer = card.layers[i];
            RectTransform rect = layers[i].rectTransform;
            rect.anchoredPosition = Vector2.Lerp(layer.from, layer.to, progress);
            rect.localScale = Vector3.one * Mathf.Lerp(layer.zoomFrom, layer.zoomTo, progress);
        }

        title.alpha = Mathf.Clamp01((t - TitleAt) / TextFade);
        caption.alpha = Mathf.Clamp01((t - CaptionAt) / TextFade);
        if (skipHint != null) skipHint.alpha = Mathf.Clamp01((t - CaptionAt) / TextFade) * 0.6f;

        for (int i = 0; i < motes.Length; i++)
        {
            if (!motes[i].gameObject.activeSelf) continue;
            float s = moteSeed[i];
            Vector2 drift = new Vector2(Mathf.Sin(t * 0.4f + s) * 18f, t * MoteRise * (0.5f + Mathf.PerlinNoise(s, 0f)));
            motes[i].rectTransform.anchoredPosition = moteHome[i] + drift;
            Color color = motes[i].color;
            color.a = (0.25f + 0.35f * Mathf.PerlinNoise(s, t * 0.8f)) * Mathf.Clamp01(t / 2f);
            motes[i].color = color;
        }
    }

    private void Close()
    {
        Showing = false;
        root.SetActive(false);
        if (voice != null) voice.Stop();
        UIBits.ModalOpen = false;
        GameSpeed.SetSuspended(wasSuspended);
        StoryCards.Next();
    }

    private void OnDestroy()
    {
        if (!Showing) return;
        UIBits.ModalOpen = false;
        GameSpeed.SetSuspended(wasSuspended);
    }
}
