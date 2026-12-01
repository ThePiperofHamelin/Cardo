using UnityEngine;

public class MusicVolumeSetter : MonoBehaviour
{
    [SerializeField] private AudioClip effectsPreview;
    private float nextPreview;

    public void SetMusicVolume(float volume) => MusicManager.Instance?.SetMusicVolume(volume);
    public void SetMasterVolume(float volume) => MusicManager.Instance?.SetMasterVolume(volume);

    public void SetSoundEffectsVolume(float volume)
    {
        var mixer = MusicManager.Instance;
        if (!mixer) return;
        mixer.SetSoundEffectsVolume(volume);
        if (effectsPreview && volume > 0 && Time.unscaledTime >= nextPreview)
        {
            mixer.PlayEffect(effectsPreview, .45f);
            nextPreview = Time.unscaledTime + .2f;
        }
    }
}