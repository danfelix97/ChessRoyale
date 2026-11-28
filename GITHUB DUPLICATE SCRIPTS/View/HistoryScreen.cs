using System.Collections.Generic;
using UnityEngine;

// Match History overlay for the main menu.
// Setup: add this to the MenuController object, drag LeftMenuPanel into "Menu To Hide",
// and hook a "Match History" button's On Click to HistoryScreen > Open.
public class HistoryScreen : MonoBehaviour
{
    [SerializeField] GameObject menuToHide;    // the panel with the main menu buttons

    bool open;
    bool confirmClear;
    Vector2 scroll;
    List<MatchRecord> records = new List<MatchRecord>();
    WinLoss overall = new WinLoss();
    WinLoss easy = new WinLoss(), medium = new WinLoss(), hard = new WinLoss();

    GUIStyle titleStyle, textStyle, dimStyle, rowStyle;

    static string LogFolder => System.IO.Path.Combine(Application.persistentDataPath, "Logs");
    static string MatchesPath => System.IO.Path.Combine(LogFolder, "matches.csv");

    public void Open()
    {
        records = MatchHistory.Load(MatchesPath);
        overall = MatchHistory.Overall(records);
        easy = MatchHistory.ForLevel(records, "Easy");
        medium = MatchHistory.ForLevel(records, "Medium");
        hard = MatchHistory.ForLevel(records, "Hard");
        scroll = Vector2.zero;
        confirmClear = false;
        open = true;
        if (menuToHide != null) menuToHide.SetActive(false);
    }

    public void Close()
    {
        open = false;
        if (menuToHide != null) menuToHide.SetActive(true);
    }

    void Update()
    {
        if (open && Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    void ClearHistory()
    {
        try
        {
            if (System.IO.File.Exists(MatchesPath)) System.IO.File.Delete(MatchesPath);
            string moves = System.IO.Path.Combine(LogFolder, "moves.csv");
            if (System.IO.File.Exists(moves)) System.IO.File.Delete(moves);
        }
        catch (System.Exception) { }
        Open();
    }

    static void Fill(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    void MakeStyles()
    {
        if (titleStyle != null) return;
        textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
        textStyle.normal.textColor = Color.white;
        dimStyle = new GUIStyle(textStyle);
        dimStyle.normal.textColor = new Color(1f, 1f, 1f, 0.55f);
        titleStyle = new GUIStyle(textStyle) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        titleStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
        rowStyle = new GUIStyle(textStyle) { fontSize = 14 };
    }

    static string Line(string name, WinLoss r) =>
        r.Played == 0 ? name + ":  no games" : $"{name}:  {r.Wins}W  {r.Losses}L  {r.Draws}D";

    void OnGUI()
    {
        if (!open) return;
        MakeStyles();

        float s = Mathf.Clamp(Screen.height / 720f, 0.8f, 2.5f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s;
        float H = Screen.height / s;

        Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.65f));

        float pw = Mathf.Min(760f, W - 40f);
        float ph = Mathf.Min(520f, H - 40f);
        var panel = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Fill(panel, new Color(0.10f, 0.12f, 0.18f, 0.97f));
        Fill(new Rect(panel.x, panel.y, panel.width, 3f), new Color(1f, 0.85f, 0.3f));

        float x = panel.x + 24f;
        float y = panel.y + 14f;
        float w = panel.width - 48f;

        GUI.Label(new Rect(x, y, w, 36f), "MATCH HISTORY", titleStyle);
        y += 44f;

        if (records.Count == 0)
        {
            GUI.Label(new Rect(x, y + 20f, w, 30f), "No matches yet. Play a game and it will show up here.", dimStyle);
        }
        else
        {
            string summary = overall.Played == 0
                ? "No finished games against the bot yet"
                : $"Vs bot:  {overall.Played} played   {overall.Wins} won   {overall.Losses} lost   {overall.Draws} drawn   ({overall.WinRate * 100:F0}% win rate)";
            GUI.Label(new Rect(x, y, w, 26f), summary, textStyle);
            y += 26f;
            GUI.Label(new Rect(x, y, w, 24f), Line("Easy", easy) + "     " + Line("Medium", medium) + "     " + Line("Hard", hard), dimStyle);
            y += 34f;

            GUI.Label(new Rect(x, y, 150, 22f), "Date", dimStyle);
            GUI.Label(new Rect(x + 170f, y, 120, 22f), "Mode", dimStyle);
            GUI.Label(new Rect(x + 300f, y, 120, 22f), "Result", dimStyle);
            GUI.Label(new Rect(x + 430f, y, 80, 22f), "Rounds", dimStyle);
            GUI.Label(new Rect(x + 520f, y, 160, 22f), "King HP (P1 - P2)", dimStyle);
            y += 24f;

            float listH = panel.yMax - y - 70f;
            float rowH = 26f;
            var view = new Rect(x - 6f, y, w + 12f, listH);
            var content = new Rect(0, 0, w - 8f, records.Count * rowH);
            scroll = GUI.BeginScrollView(view, scroll, content);
            for (int i = 0; i < records.Count; i++)
            {
                MatchRecord m = records[i];
                float ry = i * rowH;
                if (i % 2 == 0) Fill(new Rect(0, ry, content.width, rowH), new Color(1f, 1f, 1f, 0.05f));

                Color c = Color.white;
                if (m.Outcome == "Win") c = new Color(0.55f, 0.95f, 0.65f);
                else if (m.Outcome == "Loss") c = new Color(1f, 0.5f, 0.5f);
                else if (m.Outcome == "Quit") c = new Color(1f, 1f, 1f, 0.45f);

                rowStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(6f, ry, 170f, rowH), m.Time, rowStyle);
                GUI.Label(new Rect(176f, ry, 120f, rowH), m.VsBot ? "Bot " + m.Level : "Two players", rowStyle);
                rowStyle.normal.textColor = c;
                GUI.Label(new Rect(306f, ry, 120f, rowH), m.Outcome, rowStyle);
                rowStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(436f, ry, 80f, rowH), m.Rounds.ToString(), rowStyle);
                GUI.Label(new Rect(526f, ry, 160f, rowH), m.P1KingHp + " - " + m.P2KingHp, rowStyle);
            }
            GUI.EndScrollView();
        }

        float by = panel.yMax - 52f;
        if (GUI.Button(new Rect(panel.x + 24f, by, 140f, 34f), confirmClear ? "Click again to erase" : "Clear history"))
        {
            if (confirmClear) ClearHistory();
            else confirmClear = true;
        }
        if (GUI.Button(new Rect(panel.xMax - 164f, by, 140f, 34f), "Back")) Close();
    }
}