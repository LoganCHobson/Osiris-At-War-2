using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public class SaveLoadPanel : MonoBehaviour
{
    public enum Mode { Save, Load }

    public TMP_Text title;
    public RectTransform list;
    public MenuButtonFeel newSave;
    public GameObject empty;
    public MenuButtonFeel backButton;
    public ConfirmDialog confirm;
    public SaveRowView rowPrefab;

    private Mode mode;
    private bool confirmLoad;
    private System.Action onClose;
    private readonly List<GameObject> rows = new List<GameObject>();

    public static bool IsOpen { get; private set; }

    public static SaveLoadPanel Open(Transform canvas, Mode mode, bool confirmLoad, System.Action onClose)
    {
        SaveLoadPanel panel = UIPrefabs.Spawn<SaveLoadPanel>("SaveLoadPanel", canvas);
        if (panel == null) return null;
        panel.name = mode == Mode.Save ? "SaveGame" : "LoadGame";
        panel.mode = mode;
        panel.confirmLoad = confirmLoad;
        panel.onClose = onClose;
        panel.title.text = mode == Mode.Save ? "SAVE GAME" : "LOAD GAME";
        panel.backButton.button.onClick.AddListener(panel.Close);
        panel.newSave.button.onClick.AddListener(() => panel.SaveTo(SaveSystem.NewSlot(), null));
        panel.confirm.gameObject.SetActive(false);
        panel.Refresh();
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
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (confirm.gameObject.activeSelf) CloseConfirm();
        else Close();
    }

    private void Refresh()
    {
        foreach (GameObject row in rows) Destroy(row);
        rows.Clear();

        newSave.gameObject.SetActive(mode == Mode.Save);
        if (mode == Mode.Save)
        {
            bool canSave = SaveSystem.CanSave(out string reason);
            newSave.SetText(canSave ? "+  NEW SAVE" : reason);
            newSave.SetEnabled(canSave);
        }

        List<SaveSummary> saves = SaveSystem.List();
        empty.SetActive(saves.Count == 0);
        empty.transform.SetAsLastSibling();
        foreach (SaveSummary save in saves) AddRow(save);
    }

    private void AddRow(SaveSummary save)
    {
        SaveRowView row = Instantiate(rowPrefab, list, false);
        row.name = save.slot;
        rows.Add(row.gameObject);

        string label = save.IsQuicksave ? "Quicksave" : save.IsAutosave ? "Autosave" : save.data.displayName;
        row.title.text = $"<b>{label}</b>";
        row.details.text = $"{Difficulty.DisplayName((DifficultyLevel)save.data.difficulty)}   ·   {save.data.playerPlanets} planets   ·   {save.data.playerShips} ships   ·   ${save.data.playerCredits:N0}   ·   {save.savedAt:MMM d, h:mm tt}";

        row.pick.onClick.AddListener(() =>
        {
            if (mode == Mode.Save)
            {
                if (SaveSystem.CanSave(out _)) Confirm($"Overwrite \"{label}\"?", () => SaveTo(save.slot, save.IsAutosave || save.IsQuicksave ? null : save.data.displayName));
            }
            else if (confirmLoad)
            {
                Confirm($"Load \"{label}\"?\nUnsaved progress will be lost.", () => LoadFrom(save.slot));
            }
            else
            {
                LoadFrom(save.slot);
            }
        });

        row.delete.onClick.AddListener(() => Confirm($"Delete \"{label}\"?", () =>
        {
            SaveSystem.Delete(save.slot);
            CloseConfirm();
            Refresh();
        }));
    }

    private void SaveTo(string slot, string displayName)
    {
        CloseConfirm();
        if (SaveSystem.Save(slot, displayName, out string error))
        {
            Toast.Show("Game saved");
            Close();
        }
        else
        {
            Toast.Show(error);
        }
    }

    private void LoadFrom(string slot)
    {
        CloseConfirm();
        if (!SaveSystem.Load(slot, out string error)) Toast.Show(error);
    }

    private void Confirm(string question, UnityAction yes)
    {
        confirm.Ask(question, yes, CloseConfirm);
        confirm.transform.SetAsLastSibling();
    }

    private void CloseConfirm()
    {
        confirm.gameObject.SetActive(false);
    }
}
