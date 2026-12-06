using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class HeroBar : MonoBehaviour
{
    public const float CardWidth = 230f;
    public const float CardHeight = 74f;
    private const float RefreshInterval = 0.25f;
    private static readonly Color Friendly = new Color(0.35f, 0.8f, 1f);
    private static readonly Color Enemy = new Color(1f, 0.4f, 0.35f);

    public RectTransform row;
    public HeroCard cardPrefab;

    private readonly List<HeroCard> cards = new List<HeroCard>();
    private float nextRefreshAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "BattleScene" || FindFirstObjectByType<HeroBar>() != null) return;
        UIPrefabs.Spawn<HeroBar>("HeroBar");
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;

        bool playerAttacker = GameManager.Instance == null || GameManager.Instance.PlayerIsAttacker;
        int used = 0;
        foreach ((HeroDefinition hero, UnitHealthManager unit, bool attackerSide) in HeroForces.OnField())
        {
            if (!BattleSensors.PlayerCanSee(unit)) continue;
            if (used == cards.Count) cards.Add(CreateCard());
            HeroCard card = cards[used++];
            bool mine = attackerSide == playerAttacker;

            card.gameObject.SetActive(true);
            card.portrait.sprite = hero.Portrait;
            card.portrait.enabled = hero.Portrait != null;
            card.label.text = $"<b>{hero.name}</b>\n<size=12><color=#{ColorUtility.ToHtmlStringRGBA(UIKit.MutedColor)}>{hero.flagshipName}</color></size>";
            card.frame.color = mine ? Friendly : Enemy;
            float hull = unit.maxHealth > 0f ? Mathf.Clamp01(unit.currentHealth / unit.maxHealth) : 1f;
            card.hull.anchorMax = new Vector2(hull, 1f);
            card.unit = unit;
            card.mine = mine;
        }

        for (int i = used; i < cards.Count; i++) cards[i].gameObject.SetActive(false);
    }

    private HeroCard CreateCard() => Instantiate(cardPrefab, row, false);
}
