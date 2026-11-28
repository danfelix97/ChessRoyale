using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

// One finished (or abandoned) match, read back from matches.csv.
public class MatchRecord
{
    public string Time;
    public string Mode;       // "VsBot" or "TwoPlayer"
    public string Level;      // Easy / Medium / Hard (bot matches only)
    public string Result;     // P1Wins, P2Wins, Draw, Abandoned
    public int Rounds;
    public int P1KingHp;
    public int P2KingHp;

    public bool VsBot => Mode == "VsBot";
    public bool Finished => Result != "Abandoned";

    // From the human's point of view in a bot match (the human is always Player 1).
    public string Outcome
    {
        get
        {
            switch (Result)
            {
                case "Abandoned": return "Quit";
                case "Draw": return "Draw";
                case "P1Wins": return VsBot ? "Win" : "Player 1 won";
                case "P2Wins": return VsBot ? "Loss" : "Player 2 won";
                default: return Result;
            }
        }
    }
}

public class WinLoss
{
    public int Wins, Losses, Draws;
    public int Played => Wins + Losses + Draws;
    public double WinRate => Played == 0 ? 0 : (double)Wins / Played;
}

// Reads matches.csv (written by MatchRecorder) and summarizes it for the history screen.
public static class MatchHistory
{
    // Newest match first. Returns an empty list if there is no log yet or it can't be read.
    public static List<MatchRecord> Load(string matchesCsvPath)
    {
        var list = new List<MatchRecord>();
        try
        {
            if (!File.Exists(matchesCsvPath)) return list;

            // FileShare.ReadWrite so it still works while the file is open in Excel.
            string[] lines;
            using (var fs = new FileStream(matchesCsvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(fs))
            {
                var all = new List<string>();
                string line;
                while ((line = r.ReadLine()) != null) all.Add(line);
                lines = all.ToArray();
            }
            if (lines.Length < 2) return list;

            var col = new Dictionary<string, int>();
            string[] header = lines[0].Split(',');
            for (int i = 0; i < header.Length; i++) col[header[i].Trim()] = i;

            for (int i = 1; i < lines.Length; i++)
            {
                string[] f = lines[i].Split(',');
                if (f.Length < header.Length) continue;   // skip damaged rows
                list.Add(new MatchRecord
                {
                    Time = Get(f, col, "start_time"),
                    Mode = Get(f, col, "mode"),
                    Level = Get(f, col, "bot_level"),
                    Result = Get(f, col, "result"),
                    Rounds = ToInt(Get(f, col, "rounds")),
                    P1KingHp = ToInt(Get(f, col, "p1_king_hp")),
                    P2KingHp = ToInt(Get(f, col, "p2_king_hp")),
                });
            }
        }
        catch (Exception)
        {
            // A bad or locked file just means no history is shown.
        }
        list.Reverse();
        return list;
    }

    // The human's record in finished matches against the bot (all levels together).
    public static WinLoss Overall(List<MatchRecord> records)
    {
        var total = new WinLoss();
        for (int i = 0; i < records.Count; i++) Add(total, records[i]);
        return total;
    }

    // Record per bot level, in the order Easy, Medium, Hard.
    public static WinLoss ForLevel(List<MatchRecord> records, string level)
    {
        var total = new WinLoss();
        for (int i = 0; i < records.Count; i++)
            if (records[i].Level == level) Add(total, records[i]);
        return total;
    }

    static void Add(WinLoss total, MatchRecord m)
    {
        if (!m.VsBot || !m.Finished) return;
        if (m.Result == "P1Wins") total.Wins++;
        else if (m.Result == "P2Wins") total.Losses++;
        else if (m.Result == "Draw") total.Draws++;
    }

    static string Get(string[] f, Dictionary<string, int> col, string name) =>
        col.ContainsKey(name) ? f[col[name]].Trim() : "";

    static int ToInt(string s)
    {
        int v;
        return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
    }
}