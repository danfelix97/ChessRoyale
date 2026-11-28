using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

// BOT VS BOT control panel
public class BotArena : MonoBehaviour
{
    [Header("What to test")]
    [SerializeField] AiLevel aiLevel = AiLevel.Hard;
    [SerializeField] ArenaOpponent opponent = ArenaOpponent.RandomBot;
    [SerializeField] bool useOpponentModel = true;

    [Header("Run settings")]
    [SerializeField, Min(1)] int games = 50;
    [Tooltip("Time limit per AI move in milliseconds. 0 = the level's normal limit (Hard = 1500, which makes 50 games slow).")]
    [SerializeField] int aiTimeLimitMs = 300;
    [SerializeField] bool alternateSides = true;
    [SerializeField] int seed = 12345;
    [Tooltip("0 = use the turn limit from the menu settings.")]
    [SerializeField] int turnLimitOverride = 0;
    [SerializeField] bool runOnStart = false;
    [SerializeField] string menuSceneName = "MainMenu";

    Task task;
    volatile bool cancel;
    readonly object gate = new object();
    int done, total, aiWins, oppWins, draws;
    string lastLine = "";
    string error;
    ArenaSummary finalSummary;
    bool finishLogged;
    string logDir;

    bool Running => task != null && !task.IsCompleted;

    void Start()
    {
        logDir = Path.Combine(Application.persistentDataPath, "Logs");
        if (runOnStart) StartRun();
    }

    void OnDestroy() { cancel = true; }

    public void StartRun()
    {
        if (Running) return;

        lock (gate)
        {
            done = 0; aiWins = 0; oppWins = 0; draws = 0;
            total = games;
            lastLine = "";
            error = null;
            finalSummary = null;
        }
        finishLogged = false;
        cancel = false;

        var cfg = new ArenaSettings
        {
            Games = games,
            AiLevel = aiLevel,
            AiTimeLimitMs = aiTimeLimitMs,
            UseOpponentModel = useOpponentModel,
            Opponent = opponent,
            AlternateSides = alternateSides,
            Seed = seed,
            TurnLimit = turnLimitOverride > 0 ? turnLimitOverride : GameSettings.TurnLimit,
            Directory = logDir
        };

        task = Task.Run(() =>
        {
            try
            {
                ArenaSummary sum = ArenaRunner.Run(cfg, OnGameFinished, () => cancel);
                lock (gate) finalSummary = sum;
            }
            catch (System.Exception e)
            {
                lock (gate) error = e.ToString();
            }
        });
    }

    void OnGameFinished(ArenaGameResult r, int totalGames)
    {
        lock (gate)
        {
            done++;
            if (r.Result == "AI win") aiWins++;
            else if (r.Result == "Opponent win") oppWins++;
            else draws++;
            lastLine = $"Game {r.Game}: {r.Result} in {r.Rounds} rounds (AI King {r.AiKingHp} HP, opponent King {r.OppKingHp} HP)";
        }
    }

    void Update()
    {
        if (task == null || !task.IsCompleted || finishLogged) return;
        finishLogged = true;
        lock (gate)
        {
            if (error != null) Debug.LogError("Arena failed: " + error);
            else if (finalSummary != null) Debug.Log("Arena finished. " + finalSummary + "\nSaved to: " + logDir);
        }
    }

    void OnGUI()
    {
        float s = Screen.height / 720f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s, H = Screen.height / s;

        int d, t, aw, ow, dr; string last, err; ArenaSummary sum;
        lock (gate) { d = done; t = total; aw = aiWins; ow = oppWins; dr = draws; last = lastLine; err = error; sum = finalSummary; }

        var box = new Rect(W / 2f - 330f, H / 2f - 210f, 660f, 420f);
        GUI.Box(box, "");
        var title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        var body = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };

        GUI.Label(new Rect(box.x, box.y + 8f, box.width, 36f), "BOT VS BOT", title); //text at the top

        string setup = $"AI: Minimax {aiLevel}" + (aiTimeLimitMs > 0 ? $" ({aiTimeLimitMs} ms per move)" : "") +
                       $"   vs   {opponent}\nOpponent model: {(useOpponentModel ? "on" : "off")}   |   {games} games" +
                       (alternateSides ? ", sides alternate" : "");
        GUI.Label(new Rect(box.x + 20f, box.y + 50f, box.width - 40f, 50f), setup, body);

        float y = box.y + 110f;
        if (Running)
        {
            float frac = t > 0 ? (float)d / t : 0f;
            GUI.Label(new Rect(box.x + 20f, y, box.width - 40f, 24f), $"Running: game {d} of {t}", body);
            GUI.DrawTexture(new Rect(box.x + 20f, y + 28f, box.width - 40f, 14f), Texture2D.grayTexture);
            GUI.color = new Color(0.4f, 0.8f, 0.5f);
            GUI.DrawTexture(new Rect(box.x + 20f, y + 28f, (box.width - 40f) * frac, 14f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        else if (err != null)
        {
            GUI.Label(new Rect(box.x + 20f, y, box.width - 40f, 60f), "Error: see the Console.", body);
        }
        else if (sum != null)
        {
            GUI.Label(new Rect(box.x + 20f, y, box.width - 40f, 24f), cancel ? "Stopped." : "Finished.", body);
        }
        else
        {
            GUI.Label(new Rect(box.x + 20f, y, box.width - 40f, 24f), "Click Start to begin.", body);
        }

        GUI.Label(new Rect(box.x + 20f, y + 56f, box.width - 40f, 26f),
            $"AI wins: {aw}     Opponent wins: {ow}     Draws: {dr}", body);
        GUI.Label(new Rect(box.x + 20f, y + 84f, box.width - 40f, 44f), last, body);
        if (sum != null)
            GUI.Label(new Rect(box.x + 20f, y + 128f, box.width - 40f, 70f), sum.ToString(), body);

        float by = box.yMax - 56f; //floating buttons on the bottom of the scene
        if (Running)
        {
            if (GUI.Button(new Rect(box.x + 20f, by, 190f, 38f), "Cancel")) cancel = true;
        }
        else
        {
            if (GUI.Button(new Rect(box.x + 20f, by, 190f, 38f), "Start")) StartRun();
        }
        if (GUI.Button(new Rect(box.x + 235f, by, 190f, 38f), "Open results folder"))
            Application.OpenURL("file:///" + logDir.Replace("\\", "/"));
        if (GUI.Button(new Rect(box.x + 450f, by, 190f, 38f), "Main menu"))
        {
            cancel = true;
            SceneManager.LoadScene(menuSceneName);
        }
    }
}