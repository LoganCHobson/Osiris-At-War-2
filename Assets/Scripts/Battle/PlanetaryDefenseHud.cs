using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlanetaryDefenseHud : MonoBehaviour
{
    public GameObject panel;
    public TMP_Text title;
    public TMP_Text hint;
    public Button gaussButton;
    public TMP_Text gaussLabel;
    public Button ionButton;
    public TMP_Text ionLabel;

    private void Start()
    {
        if (gaussButton != null) gaussButton.onClick.AddListener(() => PlanetaryDefense.Instance?.BeginTargeting(PlanetaryDefense.Gun.Gauss));
        if (ionButton != null) ionButton.onClick.AddListener(() => PlanetaryDefense.Instance?.BeginTargeting(PlanetaryDefense.Gun.Ion));
        if (panel != null) panel.SetActive(false);
    }

    private void Update()
    {
        PlanetaryDefense defense = PlanetaryDefense.Instance;
        bool show = defense != null && defense.playerControlled && !GameManager.CombatOver;
        if (panel != null && panel.activeSelf != show) panel.SetActive(show);
        if (!show) return;

        if (title != null) title.text = "Surface Defence Battery";
        Label(gaussButton, gaussLabel, defense, PlanetaryDefense.Gun.Gauss, defense.GaussName);
        if (ionButton != null && ionButton.gameObject.activeSelf != defense.HasIon) ionButton.gameObject.SetActive(defense.HasIon);
        if (defense.HasIon) Label(ionButton, ionLabel, defense, PlanetaryDefense.Gun.Ion, defense.IonName);
        if (hint != null)
            hint.text = defense.Targeting == PlanetaryDefense.Gun.Gauss ? "Click an enemy ship for the surface gun. Right-click cancels."
                : defense.Targeting == PlanetaryDefense.Gun.Ion ? "Click an enemy ship: the ion blast drops shields and disables ships nearby. Right-click cancels."
                : "";
    }

    private static void Label(Button button, TMP_Text label, PlanetaryDefense defense, PlanetaryDefense.Gun gun, string name)
    {
        if (button == null) return;
        float cooldown = defense.Cooldown(gun);
        button.interactable = defense.Ready(gun);
        if (label != null) label.text = cooldown > 0f ? $"{name} ({Mathf.CeilToInt(cooldown)}s)" : name;
    }
}
