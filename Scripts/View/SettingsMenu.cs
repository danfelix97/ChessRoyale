using UnityEngine;
using UnityEngine.UI;

//Player settings and carry over after quitting game?
public static class SettingsData
{
    const string VolumeKey = "settings.volume";
    const string MeterKey = "settings.useMeter";
    const string FullscreenKey = "settings.fullscreen";

    public static float Volume
    {
        get => PlayerPrefs.GetFloat(VolumeKey, 0.8f);
        set
        {
            float v = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey, v);
            AudioListener.volume = v;   // VOLUME HERE
        }
    }

    public static bool UseMeter
    {
        get => PlayerPrefs.GetInt(MeterKey, 1) == 1;
        set => PlayerPrefs.SetInt(MeterKey, value ? 1 : 0);
    }

    public static bool Fullscreen
    {
        get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
        set
        {
            PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
            Screen.fullScreen = value;
        }
    }

    public static void Save() => PlayerPrefs.Save();

    // SAVE SETTINGS FOR NEXT LAUNCH
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ApplyOnStartup()
    {
        AudioListener.volume = Volume;
#if !UNITY_EDITOR
        Screen.fullScreen = Fullscreen;   // GAME IS FULL SCREEN
#endif
    }
}

// 4 SLOTS FOR THE INSPECTOR (settings, back, slider, toggle)
public class SettingsMenu : MonoBehaviour
{
    [SerializeField] GameObject panel;          // the SettingsPanel
    [SerializeField] Slider volumeSlider;       // min 0, max 1
    [SerializeField] Toggle meterToggle;        // turn timer on/off
    [SerializeField] Toggle fullscreenToggle;

    void Start()
    {
        // show the saved values without firing the change events.
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(SettingsData.Volume);
        if (meterToggle != null) meterToggle.SetIsOnWithoutNotify(SettingsData.UseMeter);
        if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(SettingsData.Fullscreen);

        // settings hidden first
        if (panel != null) panel.SetActive(false);
    }

    // connect the buttons

    public void Open()
    {
        if (panel != null) panel.SetActive(true);
    }

    public void Close()
    {
        SettingsData.Save();
        if (panel != null) panel.SetActive(false);
    }

    // SLIDER AND TOGGLE 

    public void OnVolumeChanged(float value) => SettingsData.Volume = value;
    public void OnMeterChanged(bool on) => SettingsData.UseMeter = on;
    public void OnFullscreenChanged(bool on) => SettingsData.Fullscreen = on;
}