using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ReplayHud : MonoBehaviour
{
    public RectTransform panel;
    public RectTransform topBar;
    public RectTransform bottomBar;
    public Slider timeline;
    public TMP_Text clock;
    public TMP_Text playLabel;
    public TMP_Text speedLabel;
    public TMP_Text cameraLabel;
    public TMP_Text shotLabel;
    public Button back30;
    public Button back5;
    public Button playButton;
    public Button forward5;
    public Button forward30;
    public Button slower;
    public Button faster;
    public Button cameraButton;
    public Button nextShot;
    public Button leave;

    private ReplayPlayer player;
    private bool hidden, dragging;
    private float letterbox;

    public void Begin(ReplayPlayer owner)
    {
        player = owner;
        timeline.minValue = player.Start0;
        timeline.maxValue = Mathf.Max(player.Start0 + 0.01f, player.End);
        timeline.SetValueWithoutNotify(player.Now);
        timeline.onValueChanged.AddListener(v => { if (!syncing) player.Seek(v); });
        EventTrigger drag = timeline.GetComponent<EventTrigger>();
        Add(drag, EventTriggerType.PointerDown, () => dragging = true);
        Add(drag, EventTriggerType.PointerUp, () => dragging = false);

        back30.onClick.AddListener(() => player.Skip(-30f));
        back5.onClick.AddListener(() => player.Skip(-5f));
        playButton.onClick.AddListener(() => player.SetPaused(!player.Paused));
        forward5.onClick.AddListener(() => player.Skip(5f));
        forward30.onClick.AddListener(() => player.Skip(30f));
        slower.onClick.AddListener(() => Step(-1));
        faster.onClick.AddListener(() => Step(1));
        cameraButton.onClick.AddListener(() => player.Camera.Toggle());
        nextShot.onClick.AddListener(() => player.Camera.NextShot());
        leave.onClick.AddListener(() => player.Exit());
    }

    private bool syncing;

    private void Step(int direction)
    {
        float[] speeds = ReplayPlayer.Speeds;
        int index = 0;
        for (int i = 0; i < speeds.Length; i++) if (Mathf.Abs(speeds[i] - player.Speed) < Mathf.Abs(speeds[index] - player.Speed)) index = i;
        player.SetSpeed(speeds[Mathf.Clamp(index + direction, 0, speeds.Length - 1)]);
    }

    private void Update()
    {
        if (player == null) return;
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Input.GetKeyDown(KeyCode.Space)) player.SetPaused(!player.Paused);
        if (Input.GetKeyDown(KeyCode.LeftArrow) && player.Camera.CurrentMode == ReplayCamera.Mode.Cinematic) player.Skip(shift ? -30f : -5f);
        if (Input.GetKeyDown(KeyCode.RightArrow) && player.Camera.CurrentMode == ReplayCamera.Mode.Cinematic) player.Skip(shift ? 30f : 5f);
        if (Input.GetKeyDown(KeyCode.LeftBracket)) Step(-1);
        if (Input.GetKeyDown(KeyCode.RightBracket)) Step(1);
        if (Input.GetKeyDown(KeyCode.C)) player.Camera.Toggle();
        if (Input.GetKeyDown(KeyCode.Tab)) player.Camera.NextShot();
        if (Input.GetKeyDown(KeyCode.H)) hidden = !hidden;
        if (Input.GetKeyDown(KeyCode.F8)) Snapshot();
        if (Input.GetKeyDown(KeyCode.Escape)) { player.Exit(); return; }

        panel.gameObject.SetActive(!hidden);
        if (!dragging)
        {
            syncing = true;
            timeline.SetValueWithoutNotify(player.Now);
            syncing = false;
        }
        clock.text = $"{Format(player.Now - player.Start0)} / {Format(player.End - player.Start0)}";
        playLabel.text = player.Paused ? "Play" : "Pause";
        speedLabel.text = player.Speed < 1f ? $"{player.Speed:0.##}x" : $"{player.Speed:0}x";
        bool cinematic = player.Camera.CurrentMode == ReplayCamera.Mode.Cinematic;
        cameraLabel.text = cinematic ? "Camera: Cinematic" : "Camera: Free";
        shotLabel.text = player.Camera.ShotName;

        float target = cinematic ? 1f : 0f;
        letterbox = Mathf.MoveTowards(letterbox, target, Time.unscaledDeltaTime * 2.5f);
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        float bar = Mathf.Max(0f, 1080f * 0.5f * (1f - aspect / 2.35f)) * letterbox;
        topBar.sizeDelta = new Vector2(0f, bar);
        bottomBar.sizeDelta = new Vector2(0f, bar);
    }

    private void Snapshot()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        Camera cam = Camera.main;
        sb.AppendLine($"==== {System.DateTime.Now:HH:mm:ss.fff} frame {Time.frameCount} replay t={player.Now - player.Start0:F2}s speed {player.Speed} paused {player.Paused} mode {player.Camera.CurrentMode}");
        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            sb.AppendLine($"camera {c.name}#{c.GetInstanceID()} on {c.enabled && c.gameObject.activeInHierarchy} main {c == cam} depth {c.depth} fov {c.fieldOfView:F2} pos {c.transform.position} rot {c.transform.eulerAngles} lossy {c.transform.lossyScale} parent {(c.transform.parent != null ? c.transform.parent.name : "-")}");
        Transform stage = player.Stage;
        sb.AppendLine($"stage pos {stage.position} rot {stage.eulerAngles} scale {stage.lossyScale} parent {(stage.parent != null ? stage.parent.name : "-")} children {stage.childCount}");
        int shown = 0, anchorsShown = 0;
        foreach (ReplayItem item in player.Data.items) if (item.ghostOn) shown++;
        foreach (ReplayAnchor a in player.Data.anchors) if (a.shown > 0) anchorsShown++;
        sb.AppendLine($"ghosts on {shown}, anchors drawn {anchorsShown}, ReplayPlayers {FindObjectsByType<ReplayPlayer>(FindObjectsSortMode.None).Length}, stages {GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t => t.name == "ReplayStage")}");
        if (cam != null)
        {
            List<ReplayItem> near = player.Data.items.Where(i => i.ghostOn && i.subject != ReplayKind.Other).OrderBy(i => Vector3.Distance(i.ghostT.position, cam.transform.position)).Take(8).ToList();
            foreach (ReplayItem i in near)
            {
                Renderer r = i.ghost.GetComponent<Renderer>();
                MeshFilter f = i.ghost.GetComponent<MeshFilter>();
                sb.AppendLine($"  {i.label} dist {Vector3.Distance(i.ghostT.position, cam.transform.position):F1} pos {i.ghostT.position} lossy {i.ghostT.lossyScale} anchor {(i.ghostParent != null ? i.ghostParent.name + " " + i.ghostParent.ghost.lossyScale : "-")} mesh {(f != null && f.sharedMesh != null ? f.sharedMesh.name + " v" + f.sharedMesh.vertexCount + " b" + f.sharedMesh.bounds.size : "-")} drawn {(r != null ? r.bounds.size.ToString() : "-")}");
            }
        }
        string path = System.IO.Path.Combine(ReplayFile.Folder, "diagnostics.txt");
        System.IO.Directory.CreateDirectory(ReplayFile.Folder);
        System.IO.File.AppendAllText(path, sb.ToString());
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(ReplayFile.Folder, $"diagnostics_{Time.frameCount}.png"));
        Debug.Log("Replay snapshot written to " + path);
    }

    private static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    private static void Add(EventTrigger trigger, EventTriggerType type, System.Action action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }
}
