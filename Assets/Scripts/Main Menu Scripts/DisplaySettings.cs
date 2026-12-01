using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class DisplaySettings : MonoBehaviour
{
    [SerializeField] private TMP_Dropdown DisplayModeDropdown;
    [SerializeField] private TMP_Dropdown ResolutionDropdown;

    [SerializeField] private TMP_Text status;
    private static int requestNumber;

    private const string ModeKey = "SAVEDDISPLAYMODE";
    private const string WidthKey = "Cardo.Display.Width";
    private const string HeightKey = "Cardo.Display.Height";
    private static readonly FullScreenMode[] Modes =
        { FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
    private readonly List<Vector2Int> sizes = new List<Vector2Int>();

    private static int ModeIndex(FullScreenMode mode)
    {
        int index = System.Array.IndexOf(Modes, mode);
        return index < 0 ? 1 : index;
    }

    private static bool Available(Vector2Int size)
    {
        if (size.x <= 0 || size.y <= 0) return false;
        if (size == new Vector2Int(Screen.width, Screen.height)) return true;
        foreach (var res in Screen.resolutions)
            if (res.width == size.x && res.height == size.y) return true;
        return size.x <= Display.main.systemWidth && size.y <= Display.main.systemHeight;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RestoreDisplay()
    {
        if (Application.isEditor || !PlayerPrefs.HasKey(ModeKey)) return;
        var fallback = new Vector2Int(Screen.width, Screen.height);
        var size = new Vector2Int(PlayerPrefs.GetInt(WidthKey, fallback.x), PlayerPrefs.GetInt(HeightKey, fallback.y));
        if (!Available(size)) size = fallback;
        int index = Mathf.Clamp(PlayerPrefs.GetInt(ModeKey), 0, Modes.Length - 1);
        Request(size, index, null);
    }

    private void Awake()
    {
        DisplayModeDropdown.ClearOptions();
        DisplayModeDropdown.AddOptions(new List<string> { "Exclusive fullscreen", "Borderless fullscreen", "Windowed" });
        DisplayModeDropdown.onValueChanged.AddListener(SetDisplayMode);
        ResolutionDropdown.onValueChanged.AddListener(ApplyResolution);
    }

    private void OnEnable()
    {
        sizes.Clear();
        foreach (var res in Screen.resolutions) AddSize(new Vector2Int(res.width, res.height));
        var current = new Vector2Int(Screen.width, Screen.height);
        // Windowed players can use sizes the monitor does not advertise as fullscreen modes.
        foreach (var size in new[] { new Vector2Int(800, 600), new Vector2Int(1280, 720), new Vector2Int(1600, 900) })
            if (Available(size)) AddSize(size);
        AddSize(current);
        sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        Populate(current);
    }

    private void Populate(Vector2Int current)
    {
        ResolutionDropdown.ClearOptions();
        ResolutionDropdown.AddOptions(sizes.ConvertAll(s => $"{s.x} × {s.y}"));
        ResolutionDropdown.SetValueWithoutNotify(sizes.IndexOf(current));
        DisplayModeDropdown.SetValueWithoutNotify(ModeIndex(Screen.fullScreenMode));
    }

    private void AddSize(Vector2Int size)
    {
        if (size.x > 0 && size.y > 0 && !sizes.Contains(size)) sizes.Add(size);
    }

    public void ApplyResolution(int index) => Apply(index, DisplayModeDropdown.value);
    public void SetDisplayMode(int index) => Apply(ResolutionDropdown.value, index);

    private void Apply(int resolution, int mode)
    {
        if (resolution < 0 || resolution >= sizes.Count || mode < 0 || mode >= Modes.Length) return;
        var size = sizes[resolution];
        if (status) status.text = "";
        Request(size, mode, this);
    }

    private static async void Request(Vector2Int size, int mode, DisplaySettings view)
    {
        int id = ++requestNumber;
        Screen.SetResolution(size.x, size.y, Modes[mode]);
        if (Application.isEditor)
        {
            if (view && view.status) view.status.text = "Display changes take effect in the Windows player.";
            return;
        }

        // Unity applies this request at the end of the frame. The driver can substitute a supported mode.
        try
        {
            for (int i = 0; i < 4; i++) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
        }
        catch (System.OperationCanceledException) { return; }
        if (id != requestNumber) return;

        var actual = new Vector2Int(Screen.width, Screen.height);
        int actualMode = ModeIndex(Screen.fullScreenMode);
        PlayerPrefs.SetInt(ModeKey, actualMode);
        PlayerPrefs.SetInt(WidthKey, actual.x);
        PlayerPrefs.SetInt(HeightKey, actual.y);
        PlayerPrefs.Save();
        if (!view || !view.isActiveAndEnabled) return;
        view.AddSize(actual);
        view.Populate(actual);
        if (view.status)
        {
            if (actualMode != mode)
                view.status.text = "Mode unavailable. Using " + view.DisplayModeDropdown.options[actualMode].text.ToLowerInvariant() + ".";
            else if (actual != size)
                view.status.text = $"Display is using {actual.x} × {actual.y}.";
        }
    }
}
