using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ThinkingOverlay : MonoBehaviour
{
    public const float RefreshInterval = 0.5f;
    public const float ArrowHeight = 0.3f;
    public const float ArrowArc = 0.15f;
    public const float MaxArc = 2f;

    public GameObject panel;
    public TMP_Text header;
    public TMP_Text body;
    public LineRenderer arrowTemplate;

    private static ThinkingOverlay instance;

    private readonly List<LineRenderer> arrows = new List<LineRenderer>();
    private readonly StringBuilder builder = new StringBuilder();
    private Faction shown;
    private float nextRefreshAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded += (scene, _) => AttachTo(scene);
        AttachTo(SceneManager.GetActiveScene());
    }

    private static void AttachTo(Scene scene)
    {
        if (scene.name != "GalacticMap" || instance != null || Application.isBatchMode) return;
        instance = UIPrefabs.Spawn<ThinkingOverlay>("ThinkingOverlay");
    }

    private void Awake()
    {
        instance = this;
        if (panel != null) panel.SetActive(false);
        if (arrowTemplate != null) arrowTemplate.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        GAThinking.Enabled = false;
    }

    private void Update()
    {
        if (Keybinds.Down(KeyAction.Thinking) && !UIBits.ModalOpen) Cycle();
        if (shown == null || Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    private void Cycle()
    {
        GAThinking.Enabled = true;
        List<Faction> thinkers = Planet.All.Select(p => p != null ? p.owner : null)
            .Where(f => f != null && FactionBrain.IsStrategist(f)).Distinct().OrderBy(f => f.factionName).ToList();
        int index = shown != null ? thinkers.IndexOf(shown) : -1;
        shown = index + 1 < thinkers.Count ? thinkers[index + 1] : null;
        if (shown == null)
        {
            GAThinking.Enabled = false;
            panel.SetActive(false);
            HideArrows(0);
            if (thinkers.Count == 0) Toast.Show("No faction is run by the Grand Admiral network.");
            return;
        }
        panel.SetActive(true);
        nextRefreshAt = 0f;
    }

    private void Refresh()
    {
        IReadOnlyList<GAThinking.Thought> thoughts = GAThinking.Of(shown);
        header.text = $"GRAND ADMIRAL - {MapText.Colored(shown)}";
        builder.Clear();
        if (thoughts.Count == 0) builder.Append(MapText.Tint("Waiting for the next decision tick...", MapText.Muted));
        int arrowCount = 0;
        foreach (GAThinking.Thought thought in thoughts)
        {
            builder.Append("<b>").Append(thought.decision).Append("</b>");
            if (!string.IsNullOrEmpty(thought.subject)) builder.Append("  ").Append(MapText.Tint(thought.subject, MapText.Muted));
            builder.Append('\n');
            foreach ((string label, double probability, bool chosen) in thought.top)
            {
                string line = $"  {(chosen ? ">" : " ")} {probability * 100.0:0}%  {label}";
                builder.Append(chosen ? MapText.Tint(line, MapText.Good) : line).Append('\n');
            }
            if (thought.arrow) SetArrow(arrowCount++, thought.from, thought.to);
        }
        body.text = builder.ToString();
        HideArrows(arrowCount);
    }

    private void SetArrow(int index, Vector3 from, Vector3 to)
    {
        if (arrowTemplate == null) return;
        while (arrows.Count <= index)
        {
            LineRenderer line = Instantiate(arrowTemplate, arrowTemplate.transform.parent);
            arrows.Add(line);
        }
        LineRenderer arrow = arrows[index];
        arrow.gameObject.SetActive(true);
        Vector3 lift = Vector3.up * ArrowHeight;
        Vector3 mid = Vector3.Lerp(from, to, 0.5f) + Vector3.up * Mathf.Min(MaxArc, Vector3.Distance(from, to) * ArrowArc);
        arrow.positionCount = 3;
        arrow.SetPosition(0, from + lift);
        arrow.SetPosition(1, mid + lift);
        arrow.SetPosition(2, to + lift);
        arrow.startColor = shown.color;
        arrow.endColor = Color.white;
    }

    private void HideArrows(int from)
    {
        for (int i = from; i < arrows.Count; i++) arrows[i].gameObject.SetActive(false);
    }
}
