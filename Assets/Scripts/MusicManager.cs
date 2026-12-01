using UnityEngine;

public class MusicManager : MonoBehaviour
{
    [FMODUnity.ParamRef, SerializeField] private string MusicVolumeParam;
    [FMODUnity.ParamRef, SerializeField] private string MasterVolumeParam;
    [FMODUnity.ParamRef, SerializeField] private string SoundEffectsVolumeParam;

    public static MusicManager Instance { get; private set; }
    public float MasterVolume { get; private set; }
    public float MusicVolume { get; private set; }
    public float SoundEffectsVolume { get; private set; }
    private AudioSource effects;

    private void Awake()
    {
        if (Instance && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        effects = gameObject.AddComponent<AudioSource>();
        effects.playOnAwake = false;
        MasterVolume = Read("Master");
        MusicVolume = Read("Music");
        SoundEffectsVolume = Read("Effects");
        AudioListener.volume = MasterVolume;
        effects.volume = SoundEffectsVolume;
    }

    private void Start()
    {
        if (Instance != this) return;
        ApplyBus("bus:/", MasterVolumeParam, MasterVolume);
        ApplyBus("bus:/Music", MusicVolumeParam, MusicVolume);
        ApplyBus("bus:/Sound Effects", SoundEffectsVolumeParam, SoundEffectsVolume);
    }

    private static float Read(string name) => Mathf.Clamp01(PlayerPrefs.GetFloat("Cardo.Audio." + name, 1f));

    private static void ApplyBus(string path, string fallbackParameter, float gain)
    {
        var studio = FMODUnity.RuntimeManager.StudioSystem;
        if (studio.getBus(path, out var bus) == FMOD.RESULT.OK)
            bus.setVolume(gain);
        else if (!string.IsNullOrEmpty(fallbackParameter))
            studio.setParameterByName(fallbackParameter, gain);
    }

    public void SetMasterVolume(float volume)
    {
        MasterVolume = Mathf.Clamp01(volume);
        AudioListener.volume = MasterVolume;
        ApplyBus("bus:/", MasterVolumeParam, MasterVolume);
        PlayerPrefs.SetFloat("Cardo.Audio.Master", MasterVolume);
    }

    public void SetMusicVolume(float volume)
    {
        MusicVolume = Mathf.Clamp01(volume);
        ApplyBus("bus:/Music", MusicVolumeParam, MusicVolume);
        PlayerPrefs.SetFloat("Cardo.Audio.Music", MusicVolume);
    }

    public void SetSoundEffectsVolume(float volume)
    {
        SoundEffectsVolume = Mathf.Clamp01(volume);
        effects.volume = SoundEffectsVolume;
        ApplyBus("bus:/Sound Effects", SoundEffectsVolumeParam, SoundEffectsVolume);
        PlayerPrefs.SetFloat("Cardo.Audio.Effects", SoundEffectsVolume);
    }

    public void PlayEffect(AudioClip recording, float gain)
    {
        if (recording && SoundEffectsVolume > 0 && MasterVolume > 0)
            effects.PlayOneShot(recording, gain);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}