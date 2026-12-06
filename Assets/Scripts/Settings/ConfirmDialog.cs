using TMPro;
using UnityEngine;
using UnityEngine.Events;

public class ConfirmDialog : MonoBehaviour
{
    public TMP_Text question;
    public MenuButtonFeel yes;
    public MenuButtonFeel no;

    public void Ask(string text, UnityAction onYes, UnityAction onNo)
    {
        question.text = text;
        yes.button.onClick.RemoveAllListeners();
        no.button.onClick.RemoveAllListeners();
        if (onYes != null) yes.button.onClick.AddListener(onYes);
        if (onNo != null) no.button.onClick.AddListener(onNo);
        gameObject.SetActive(true);
    }
}
