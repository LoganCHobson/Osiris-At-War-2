using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class SelectorView : MonoBehaviour
{
    public TMP_Text title;
    public TMP_Text value;
    public Button previous;
    public Button next;

    public List<string> options = new List<string>();
    public int index;
    public UnityAction<int> onChange;

    private bool wired;

    private void Awake() => Wire();

    private void Wire()
    {
        if (wired) return;
        wired = true;
        if (previous != null) previous.onClick.AddListener(() => Step(-1));
        if (next != null) next.onClick.AddListener(() => Step(1));
    }

    public void Bind(IList<string> newOptions, int newIndex, UnityAction<int> changed)
    {
        Wire();
        onChange = changed;
        SetOptions(new List<string>(newOptions), newIndex);
    }

    public void SetTitle(string text)
    {
        if (title != null) title.text = text;
    }

    public void SetOptions(List<string> newOptions, int newIndex)
    {
        options = newOptions;
        index = options.Count == 0 ? 0 : Mathf.Clamp(newIndex, 0, options.Count - 1);
        value.text = options.Count > 0 ? options[index] : "-";
    }

    public void Step(int direction)
    {
        if (options.Count == 0) return;
        index = (index + direction + options.Count) % options.Count;
        value.text = options[index];
        onChange?.Invoke(index);
    }
}
