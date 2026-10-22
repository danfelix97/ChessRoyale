using UnityEngine;
using UnityEngine.SceneManagement;

// static scene and transition into game
public static class GameSettings
{
    public static bool HasChoice;   
    public static bool VsBot;
}

public class MainMenu : MonoBehaviour
{
    [SerializeField] string gameSceneName = "SampleScene";  

    public void PlayVsBot()
    {
        GameSettings.HasChoice = true;
        GameSettings.VsBot = true;
        SceneManager.LoadScene(gameSceneName);
    }

    public void PlayTwoPlayers()
    {
        GameSettings.HasChoice = true;
        GameSettings.VsBot = false;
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