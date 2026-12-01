using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Events;

[Serializable]
public class SliderValueEvent : UnityEvent<float>
{
}

enum VolumeType
{
    BACKGROUND_MUSIC,
    SFX,
    MASTER
}

public class SliderValueUpdater : MonoBehaviour
{
    [SerializeField] private Slider _slider;
    [SerializeField] private TMP_Text _valueText;
    [SerializeField] private VolumeType _volumeType;
    private void OnEnable()
    {
        var mixer = MusicManager.Instance;
        if (!mixer) return;
        switch (_volumeType)
        {
            case VolumeType.BACKGROUND_MUSIC: _slider.SetValueWithoutNotify(mixer.MusicVolume); break;
            case VolumeType.SFX: _slider.SetValueWithoutNotify(mixer.SoundEffectsVolume); break;
            case VolumeType.MASTER: _slider.SetValueWithoutNotify(mixer.MasterVolume); break;
        }
        UpdateLabel(_slider.value);
    }

    public void UpdateLabel(float value)
    {
        float localValue = (value * 100);
        _valueText.text = localValue.ToString("0");
    }
}