using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MainMenuView : MonoBehaviour
{
    public Canvas canvas;
    public RawImage backdrop;
    public CanvasGroup menuGroup;
    public TMP_Text title;
    public TMP_Text subtitle;
    public RectTransform buttons;
    public MenuButtonFeel newCampaign;
    public MenuButtonFeel continueGame;
    public MenuButtonFeel loadGame;
    public MenuButtonFeel skirmish;
    public MenuButtonFeel replays;
    public MenuButtonFeel options;
    public MenuButtonFeel credits;
    public MenuButtonFeel quit;
    public TMP_Text version;
    public Image fade;

    [Header("Difficulty")]
    public RectTransform picker;
    public MenuButtonFeel[] difficultyButtons = new MenuButtonFeel[0];
    public TMP_Text[] difficultyNotes = new TMP_Text[0];
    public MenuButtonFeel pickerBack;
}
