using TMPro;
using UnityEngine;

public class ResourceBar : MonoBehaviour
{
    public float refreshInterval = 0.25f;
    public TMP_Text label;

    private Faction player;
    private float nextRefreshAt;

    private void Start()
    {
        Refresh();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefreshAt) return;
        Refresh();
    }

    private void Refresh()
    {
        nextRefreshAt = Time.unscaledTime + refreshInterval;
        if (label == null) return;

        if (player == null) player = FindPlayerFaction();
        if (player == null)
        {
            label.text = "";
            return;
        }

        int credits = GalacticState.Instance != null ? GalacticState.Instance.GetCurrency(player) : 0;
        int cap = GalacticState.Instance != null ? GalacticState.Instance.currencyCap : int.MaxValue;
        int income = Income(player);
        float tick = EconomyManager.Instance != null ? EconomyManager.Instance.taxTickInterval : 20f;

        int manpowerUsed = Manpower.Used(player);
        int manpowerCap = Manpower.Cap(player);
        string manpowerColor = manpowerUsed >= manpowerCap ? MapText.Bad : "#FFFFFF";
        string creditsColor = credits >= cap ? MapText.Warning : "#FFFFFF";

        label.text =
            $"{Caption("CREDITS")} <b>{MapText.Tint($"${credits:N0}", creditsColor)}</b> " +
            $"<size=75%>{MapText.Tint($"+{income} / {MapText.RealTime(tick)}", MapText.Good)}</size>" +
            $"      {Caption("MANPOWER")} <b>{MapText.Tint($"{manpowerUsed} / {manpowerCap}", manpowerColor)}</b>";
    }

    private static string Caption(string text)
    {
        return $"<size=65%>{MapText.Tint(text, MapText.Muted)}</size>";
    }

    private static int Income(Faction faction)
    {
        int income = 0;
        foreach (Planet planet in Planet.All)
        {
            if (planet.owner != faction) continue;
            income += Planet.BaseIncome + (planet.hasTaxOffice ? Planet.TaxOfficeIncome : 0);
        }
        return income;
    }

    private static Faction FindPlayerFaction()
    {
        foreach (Planet planet in Planet.All)
        {
            if (Strength.IsPlayer(planet.owner)) return planet.owner;
        }
        foreach (GalacticFleet fleet in GalacticFleet.All)
        {
            if (Strength.IsPlayer(fleet.faction)) return fleet.faction;
        }
        return null;
    }
}
