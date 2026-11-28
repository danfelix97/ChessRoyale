
using UnityEngine;
using UnityEngine.SceneManagement;

public class PauseMenu : MonoBehaviour
{
    public GameObject panel;
    public string menuSceneName = "MainMenu";
    public static bool IsPaused { get; private set; }

    // ADDED: Reference to existing settings menu
    public SettingsMenu settingsMenu;
    private bool settingsOpen = false;

    void Awake() { IsPaused = false; Time.timeScale = 1f; }
    void OnDestroy() { IsPaused = false; Time.timeScale = 1f; }

    void Update()
    {
        // ADDED: Return to pause menu if settings are open
        if (Input.GetKeyDown(KeyCode.Escape) && settingsOpen)
        {
            CloseSettings();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!IsPaused);
    }

    public void SetPaused(bool p)
    {
        // ADDED: Close settings before changing pause state
        if (settingsOpen)
        {
            settingsMenu.Close();
            settingsOpen = false;
        }

        IsPaused = p;
        panel.SetActive(p);
        Time.timeScale = p ? 0f : 1f;
    }

    // ADDED: Clickable pause button
    public void Pause()
    {
        SetPaused(true);
    }

    // ADDED: Open settings during gameplay
    public void OpenSettings()
    {
        if (settingsMenu == null) return;

        SetPaused(true);
        panel.SetActive(false);
        settingsMenu.Open();
        settingsOpen = true;
    }

    // ADDED: Return to pause menu from settings
    public void CloseSettings()
    {
        if (settingsMenu == null) return;

        settingsMenu.Close();
        settingsOpen = false;
        panel.SetActive(true);
    }

    public void Resume() { SetPaused(false); }
    public void Restart() { SetPaused(false); SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
    public void ToMenu() { SetPaused(false); SceneManager.LoadScene(menuSceneName); }
    public void Quit()
    {
        SetPaused(false);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
