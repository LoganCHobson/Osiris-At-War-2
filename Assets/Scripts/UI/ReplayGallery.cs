using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public class ReplayGallery : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    public RectTransform content;
    public TMP_Text summary;
    public TMP_Text where;
    public MenuButtonFeel backButton;
    public TextRowView textRowPrefab;
    public ReplayEntryRow entryPrefab;

    private System.Action onClose;

    public static ReplayGallery Open(Transform canvas, System.Action onClose)
    {
        ReplayGallery gallery = UIPrefabs.Spawn<ReplayGallery>("ReplayGallery", canvas);
        if (gallery == null) return null;
        gallery.onClose = onClose;
        gallery.backButton.button.onClick.AddListener(gallery.Close);
        gallery.where.text = $"Saved in {ReplayFile.Folder}   -   Settings > Display > Saved Replays sets how many are kept";
        gallery.Refresh();
        IsOpen = true;
        return gallery;
    }

    public void Close()
    {
        IsOpen = false;
        onClose?.Invoke();
        Destroy(gameObject);
    }

    private void OnDestroy() => IsOpen = false;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private void Refresh()
    {
        foreach (Transform child in content) Destroy(child.gameObject);
        List<ReplayHeader> all = ReplayFile.List();
        long total = all.Sum(h => h.bytes);
        summary.text = $"{all.Count} replays, {total / 1073741824f:0.0} GB";
        if (all.Count == 0)
        {
            Row("", 24f, UIKit.MutedColor, 34f, false);
            TextRowView none = Row("No replays yet. Battles are saved here when they end (Settings > Display > Battle Replays).", 24f, UIKit.MutedColor, 60f, true);
            none.label.alignment = TextAlignmentOptions.Center;
            return;
        }

        Dictionary<string, string> campaignNames = new Dictionary<string, string>();
        foreach (SaveSummary save in SaveSystem.List())
        {
            string id = save.data != null ? save.data.campaignId : null;
            if (!string.IsNullOrEmpty(id) && !campaignNames.ContainsKey(id)) campaignNames[id] = save.data.displayName;
        }

        foreach (var campaign in all.GroupBy(h => h.skirmish ? "skirmish" : h.campaignId ?? "?"))
        {
            ReplayHeader first = campaign.First();
            string name = campaign.Key == "skirmish" ? "SKIRMISHES"
                : campaignNames.TryGetValue(campaign.Key, out string saved) ? $"CAMPAIGN - {saved}"
                : $"CAMPAIGN STARTED {Date(first.campaignStarted)}";
            Heading(name, 30f, UIKit.Accent);
            foreach (var version in campaign.GroupBy(h => h.gameVersion))
            {
                Heading($"Version {version.Key}{(version.Key != Application.version ? "   <size=80%><color=#FF9C5A>(older version - ships may have changed since)</color></size>" : "")}", 22f, UIKit.TextColor);
                foreach (ReplayHeader h in version) Entry(h);
            }
        }
    }

    private TextRowView Row(string text, float size, Color color, float height, bool background)
    {
        TextRowView row = Instantiate(textRowPrefab, content, false);
        row.Set(text, size, color, height, background);
        return row;
    }

    private void Heading(string text, float size, Color color) => Row(text, size, color, size + 22f, false);

    private void Entry(ReplayHeader h)
    {
        ReplayEntryRow row = Instantiate(entryPrefab, content, false);
        string result = string.IsNullOrEmpty(h.winner) ? "" : h.playerWon ? "  <color=#7DFC7D>VICTORY</color>" : "  <color=#FF6161>DEFEAT</color>";
        row.text.text = $"<b>{h.system}</b>{result}\n<size=75%><color=#FFFFFF88>{h.when:d MMM yyyy  HH:mm}   {h.attacker} vs {h.defender}   {Minutes(h.duration)}   {h.bytes / 1048576f:0} MB</color></size>";
        row.keepLabel.text = h.Kept ? "★ KEPT" : "☆ KEEP";
        row.keepLabel.color = h.Kept ? UIKit.Accent : UIKit.TextColor;
        row.delete.onClick.AddListener(() => { ReplayFile.Delete(h); Refresh(); });
        row.keep.onClick.AddListener(() => { ReplayFile.SetKept(h, !h.Kept); Refresh(); });
        row.watch.onClick.AddListener(() => ReplayLaunch.Watch(h));
    }

    private static string Minutes(float seconds)
    {
        int s = Mathf.RoundToInt(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    private static string Date(string iso)
    {
        return System.DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out System.DateTime d)
            ? d.ToString("d MMM yyyy").ToUpperInvariant() : "";
    }
}
