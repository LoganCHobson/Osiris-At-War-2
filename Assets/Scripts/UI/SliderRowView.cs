using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SliderRowView : MonoBehaviour
{
    public TMP_Text title;
    public Slider slider;
    public TMP_Text readout;

    public void Bind(float min, float max, float value, System.Action<float> onChange, System.Func<float, string> format)
    {
        slider.onValueChanged.RemoveAllListeners();
        slider.minValue = min;
        slider.maxValue = max;
        slider.SetValueWithoutNotify(value);
        readout.text = format(value);
        slider.onValueChanged.AddListener(v =>
        {
            readout.text = format(v);
            onChange(v);
        });
    }
}
