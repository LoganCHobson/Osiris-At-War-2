using TMPro;
using UnityEngine;

public class CreditsPanel : MonoBehaviour
{
    public TMP_Text text;
    public MenuButtonFeel backButton;

    private System.Action onClose;

    public static bool IsOpen { get; private set; }

    public static CreditsPanel Open(Transform canvas, System.Action onClose)
    {
        CreditsPanel panel = UIPrefabs.Spawn<CreditsPanel>("CreditsPanel", canvas);
        if (panel == null) return null;
        panel.onClose = onClose;
        panel.text.text = CreditsText();
        panel.backButton.button.onClick.AddListener(panel.Close);
        IsOpen = true;
        return panel;
    }

    public void Close()
    {
        IsOpen = false;
        onClose?.Invoke();
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        IsOpen = false;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private static string CreditsText()
    {
        string accent = "#" + ColorUtility.ToHtmlStringRGB(UIKit.Accent);
        string muted = "#" + ColorUtility.ToHtmlStringRGB(UIKit.MutedColor);

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.AppendLine($"<size=130%><b>{Application.productName}</b></size>");
        text.AppendLine($"<color={muted}>Created by Logan Hobson</color>");
        text.AppendLine();
        text.AppendLine($"<color={accent}><b>MUSIC</b></color>");

        MusicLibrary library = Resources.Load<MusicLibrary>("Music/MusicLibrary");
        if (library != null)
        {
            foreach (MusicLibrary.Track track in library.AllTracks())
            {
                text.AppendLine($"<b>\"{track.title}\"</b> by {track.artist}");
                text.AppendLine($"<color={muted}>{track.license}  ·  {track.source}</color>");
                text.AppendLine();
            }
        }

        text.AppendLine($"<color={accent}><b>SOUND EFFECTS</b></color>");
        text.AppendLine("Kenney  ·  Sci-Fi Sounds and Impact Sounds");
        text.AppendLine($"<color={muted}>CC0  ·  kenney.nl</color>");
        text.AppendLine();
        text.AppendLine("dimapain  ·  Avanti laser cannon");
        text.AppendLine($"<color={muted}>CC0  ·  freesound.org</color>");
        text.AppendLine();

        text.AppendLine($"<color={accent}><b>BUILT WITH</b></color>");
        text.AppendLine("Unity");
        return text.ToString();
    }
}
