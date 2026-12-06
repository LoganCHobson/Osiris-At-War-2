using System.Linq;
using TMPro;
using UnityEngine;

public class RivalsPanel : MonoBehaviour
{
    public static bool IsOpen => instance != null && instance.window != null && instance.window.gameObject.activeSelf;
    private static RivalsPanel instance;

    public MenuButtonFeel rivalsButton;
    public RectTransform window;
    public RectTransform list;
    public TMP_Text footnote;
    public MenuButtonFeel closeButton;
    public RivalRow rowPrefab;

    private void Awake() => instance = this;

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Start()
    {
        rivalsButton.button.onClick.AddListener(Toggle);
        closeButton.button.onClick.AddListener(Close);
        window.parent.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F2)) Toggle();
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    private void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    private void Close()
    {
        window.parent.gameObject.SetActive(false);
    }

    private void Open()
    {
        for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        foreach (RivalAdmiral rival in RivalAdmiral.All)
        {
            Row(Instantiate(rowPrefab, list, false), rival);
        }
        footnote.text = Difficulty.Current == DifficultyLevel.GrandAdmiral
            ? "At Grand Admiral the warlords' fleets are commanded by the learning AI, which adapts its tactics to how you fight."
            : "Each admiral remembers your battles against them. At Grand Admiral difficulty they also adapt their tactics to you.";
        window.parent.gameObject.SetActive(true);
    }

    private static void Row(RivalRow row, RivalAdmiral rival)
    {
        Rivals.Dossier d = Rivals.Of(rival);
        Faction faction = SaveRegistry.Factions.FirstOrDefault(f => f != null && f.factionName == rival.faction);
        string colour = faction != null ? ColorUtility.ToHtmlStringRGB(Color.Lerp(faction.color, Color.white, 0.25f)) : "FFFFFF";
        string muted = ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor);

        row.name = rival.name;
        row.stripe.color = faction != null ? faction.color : UIKit.Accent;

        row.who.text = ($"<b>{rival.FullName}</b>  <size=75%><color=#{colour}>{rival.faction.ToUpperInvariant()}</color></size>\n"
                                       + $"<size=70%><color=#{muted}>{rival.epithet}</color></size>");

        string body;
        if (d.battles == 0)
        {
            body = $"<color=#{muted}>Has not faced you yet.</color>";
        }
        else
        {
            var noticed = Rivals.Tendencies(d);
            string seen = noticed.Count == 0 ? "Still studying you." : "Has noticed: " + string.Join("; ", noticed.Take(3).Select(t => Rivals.Describe(t).ToLowerInvariant()));
            string last = string.IsNullOrEmpty(d.lastLine) ? "" : $"\n<i><color=#{muted}>\"{d.lastLine}\"</color></i>";
            body = $"<b>{Rivals.Record(d)}</b>\n<size=85%>{seen}</size>{last}";
        }
        row.info.text = body;
    }
}
