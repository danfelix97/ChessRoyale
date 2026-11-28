
using UnityEngine;
using UnityEngine.SceneManagement;

// Static settings shared with the game scene
public static class GameSettings
{
    public static bool HasChoice;
    public static bool VsBot;
    public static int TurnLimit = GameConfig.MaxTurnsPerPlayer;
}

public class MainMenu : MonoBehaviour
{
    [SerializeField] string gameSceneName = "SampleScene";

    [Header("Menu Panels")]
    [SerializeField] GameObject leftMenuPanel;
    [SerializeField] GameObject settingsPanel;

    [SerializeField] private GameObject howToPlayPanel;

    static readonly int[] TurnLimits = { GameConfig.MaxTurnsPerPlayer, 45, 60, 75 };
    bool choosingTurnLimit;
    bool pendingVsBot;

    void Start()
    {
        ShowMainMenu();
    }
        public void ShowHowToPlay()
    {
        leftMenuPanel.SetActive(false);
        settingsPanel.SetActive(false);
        howToPlayPanel.SetActive(true);
    }
    public void ShowSettings()
    {
        leftMenuPanel.SetActive(false);
        settingsPanel.SetActive(true);
        howToPlayPanel.SetActive(false);
    }

    public void ShowMainMenu()
    {
        choosingTurnLimit = false;
        settingsPanel.SetActive(false);
        leftMenuPanel.SetActive(true);
        howToPlayPanel.SetActive(false);
    }

    public void PlayVsBot()
    {
        ShowTurnChoices(true);
    }

    public void PlayTwoPlayers()
    {
        ShowTurnChoices(false);
    }

    void ShowTurnChoices(bool vsBot)
    {
        pendingVsBot = vsBot;
        choosingTurnLimit = true;
        leftMenuPanel.SetActive(false);
    }

    void OnGUI()
    {
        if (!choosingTurnLimit) return;

        const float width = 360f;
        const float height = 250f;
        float scale = Mathf.Min(Screen.width / 400f, Screen.height / 320f, Screen.height / 720f + 0.25f);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float screenWidth = Screen.width / scale;
        float screenHeight = Screen.height / scale;
        float x = (screenWidth - width) / 2f;
        float y = (screenHeight - height) / 2f;

        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0, 0, screenWidth, screenHeight), Texture2D.whiteTexture);
        GUI.color = new Color(0.10f, 0.12f, 0.18f);
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.85f, 0.3f);
        GUI.DrawTexture(new Rect(x, y, width, 3f), Texture2D.whiteTexture);
        GUI.color = previousColor;

        var heading = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 20,
            fontStyle = FontStyle.Bold
        };
        GUI.Label(new Rect(x, y + 18f, width, 40f), "Choose match length", heading);
        int selectedLimit = 0;
        for (int i = 0; i < TurnLimits.Length; i++)
        {
            float buttonX = x + 24f + (i % 2) * 162f;
            float buttonY = y + 72f + (i / 2) * 54f;
            if (GUI.Button(new Rect(buttonX, buttonY, 150f, 42f), $"{TurnLimits[i]} rounds"))
                selectedLimit = TurnLimits[i];
        }
        bool back = GUI.Button(new Rect(x + 105f, y + 194f, 150f, 36f), "Back");
        GUI.matrix = previousMatrix;

        if (back) ShowMainMenu();
        if (selectedLimit != 0) StartMatch(selectedLimit);
    }

    void StartMatch(int turnLimit)
    {
        choosingTurnLimit = false;
        GameSettings.HasChoice = true;
        GameSettings.VsBot = pendingVsBot;
        GameSettings.TurnLimit = turnLimit;
        SceneManager.LoadScene(gameSceneName);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
