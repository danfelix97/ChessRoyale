using UnityEngine;
using UnityEngine.UI;
using TMPro;

//Player settings and carry over after quitting game?
public static class SettingsData
{
    const string VolumeKey = "settings.volume";
    const string MeterKey = "settings.useMeter";
    const string FullscreenKey = "settings.fullscreen";
    const string DifficultyKey = "settings.difficulty";
    const string AdaptiveKey = "settings.adaptiveLevel";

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

    // Bot difficulty: 0 = Easy, 1 = Medium, 2 = Hard, 3 = Adaptive (Dynamic)
    public static int Difficulty
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(DifficultyKey, 1), 0, 3);
        set => PlayerPrefs.SetInt(DifficultyKey, Mathf.Clamp(value, 0, 3));
    }

    public static bool IsAdaptive => Difficulty == 3;

    // The bot's current level while Adaptive is chosen: 0 = Easy, 1 = Medium, 2 = Hard
    public static int AdaptiveLevel
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(AdaptiveKey, 1), 0, 2);
        set => PlayerPrefs.SetInt(AdaptiveKey, Mathf.Clamp(value, 0, 2));
    }

    public static AiLevel Level
    {
        get
        {
            switch (Difficulty)
            {
                case 0: return AiLevel.Easy;
                case 2: return AiLevel.Hard;
                case 3: return (AiLevel)AdaptiveLevel;
                default: return AiLevel.Medium;
            }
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

// SLOTS FOR THE INSPECTOR (panel, slider, toggles, difficulty dropdown)
public class SettingsMenu : MonoBehaviour
{
    [SerializeField] GameObject panel;          // the SettingsPanel
    [SerializeField] Slider volumeSlider;       // min 0, max 1
    [SerializeField] Toggle meterToggle;        // turn timer on/off
    [SerializeField] Toggle fullscreenToggle;
    [SerializeField] TMP_Dropdown difficultyDropdown;   // Easy / Medium / Hard / Adaptive

    void Start()
    {
        // show the saved values without firing the change events.
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(SettingsData.Volume);
        if (meterToggle != null) meterToggle.SetIsOnWithoutNotify(SettingsData.UseMeter);
        if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(SettingsData.Fullscreen);
        if (difficultyDropdown != null) difficultyDropdown.SetValueWithoutNotify(SettingsData.Difficulty);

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

    // SLIDER, TOGGLES AND DROPDOWN

    public void OnVolumeChanged(float value) => SettingsData.Volume = value;
    public void OnMeterChanged(bool on) => SettingsData.UseMeter = on;
    public void OnFullscreenChanged(bool on) => SettingsData.Fullscreen = on;
    public void OnDifficultyChanged(int index) => SettingsData.Difficulty = index;
}