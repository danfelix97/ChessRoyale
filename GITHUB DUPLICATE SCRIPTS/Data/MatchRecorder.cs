using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Records every match to two CSV files that open directly in Excel or Google Sheets:
//   matches.csv : one row per match (result, length, king HP, action counts, bot search stats)
//   moves.csv   : one row per move  (who, what, game stage, elixir, king HP, bot search stats, model belief)
// Rows are buffered in memory and written when the match ends (or is abandoned), so a match
// that is quit halfway is stored once, clearly marked "Abandoned".
// Plain C# with no Unity types. Every file operation is wrapped so logging can never crash the game.
public class MatchRecorder
{
    const string MatchHeader =
        "match_id,start_time,mode,bot_level,opponent_model,result,rounds,p1_king_hp,p2_king_hp,p1_piece_value,p2_piece_value," +
        "style_guess,style_confidence,avg_search_depth,avg_search_nodes,avg_search_ms," +
        "p1_deploy,p1_advance,p1_hold,p1_attack,p1_merge,p1_zap,p1_heal,p1_pass," +
        "p2_deploy,p2_advance,p2_hold,p2_attack,p2_merge,p2_zap,p2_heal,p2_pass";

    const string MoveHeader =
        "match_id,move_no,round,player,action_type,stage,move_text,p1_elixir,p2_elixir,p1_king_hp,p2_king_hp,p1_pieces,p2_pieces," +
        "bot_depth,bot_nodes,bot_ms,bot_score,belief_aggressive,belief_defensive,belief_balanced";

    readonly string directory;
    readonly StringBuilder moveRows = new StringBuilder();
    readonly int[,] actionCounts = new int[2, 8];

    string matchId, mode, botLevel;
    bool opponentModelOn;
    DateTime startTime;
    int moveCount;
    bool active;
    GameState lastState;

    int botMoves;
    double sumDepth, sumNodes, sumMs;

    public string Directory => directory;
    public string MatchesPath => Path.Combine(directory, "matches.csv");
    public string MovesPath => Path.Combine(directory, "moves.csv");

    public MatchRecorder(string directory)
    {
        this.directory = directory;
    }

    public void StartMatch(string mode, string botLevel, bool opponentModelOn)
    {
        startTime = DateTime.Now;
        matchId = startTime.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        this.mode = mode;
        this.botLevel = botLevel;
        this.opponentModelOn = opponentModelOn;
        moveCount = 0;
        botMoves = 0;
        sumDepth = sumNodes = sumMs = 0;
        Array.Clear(actionCounts, 0, actionCounts.Length);
        moveRows.Length = 0;
        lastState = null;
        active = true;
    }

    // 'before' is a copy of the position before the move, 'after' the live state after it.
    // 'bot' is the search result when the bot chose this move (else null);
    // 'model' is the opponent model (or null when it is switched off).
    public void RecordMove(GameState before, Move m, GameState after, SearchResult bot, OpponentModel model)
    {
        if (!active || before == null) return;

        moveCount++;
        Owner who = before.Current;
        ObservedAction action = OpponentModel.Classify(before, m);
        actionCounts[(int)who, (int)action]++;

        if (bot != null)
        {
            botMoves++;
            sumDepth += bot.DepthReached;
            sumNodes += bot.Nodes;
            sumMs += bot.ElapsedMs;
        }

        Piece k1 = after.KingOf(Owner.P1);
        Piece k2 = after.KingOf(Owner.P2);

        var row = new List<string>
        {
            matchId,
            moveCount.ToString(),
            (before.Me.TurnsTaken + 1).ToString(),
            who == Owner.P1 ? "P1" : "P2",
            action.ToString(),
            OpponentModel.StageOf(before).ToString(),
            Csv(m.ToString()),
            after.Players[0].Elixir.ToString(),
            after.Players[1].Elixir.ToString(),
            (k1 == null ? 0 : k1.Hp).ToString(),
            (k2 == null ? 0 : k2.Hp).ToString(),
            CountPieces(after, Owner.P1).ToString(),
            CountPieces(after, Owner.P2).ToString(),
            bot != null ? bot.DepthReached.ToString() : "",
            bot != null ? bot.Nodes.ToString() : "",
            bot != null ? bot.ElapsedMs.ToString() : "",
            bot != null ? bot.Score.ToString("F0", CultureInfo.InvariantCulture) : "",
            model != null ? model.Belief[0].ToString("F3", CultureInfo.InvariantCulture) : "",
            model != null ? model.Belief[1].ToString("F3", CultureInfo.InvariantCulture) : "",
            model != null ? model.Belief[2].ToString("F3", CultureInfo.InvariantCulture) : "",
        };
        moveRows.AppendLine(string.Join(",", row.ToArray()));
        lastState = after;
    }

    public void EndMatch(GameState final, Outcome outcome, OpponentModel model)
    {
        if (!active) return;
        Write(final, outcome.ToString(), model);
    }

    // Call when a match is cut short (new match started, scene left, game closed).
    public void Abandon(OpponentModel model)
    {
        if (!active || moveCount == 0 || lastState == null) { active = false; return; }
        Write(lastState, "Abandoned", model);
    }

    void Write(GameState final, string result, OpponentModel model)
    {
        active = false;
        try
        {
            System.IO.Directory.CreateDirectory(directory);

            Piece k1 = final.KingOf(Owner.P1);
            Piece k2 = final.KingOf(Owner.P2);
            var row = new List<string>
            {
                matchId,
                startTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                mode,
                botLevel,
                opponentModelOn ? "on" : "off",
                result,
                Math.Max(final.Players[0].TurnsTaken, final.Players[1].TurnsTaken).ToString(),
                (k1 == null ? 0 : k1.Hp).ToString(),
                (k2 == null ? 0 : k2.Hp).ToString(),
                Rules.TotalValue(final, Owner.P1).ToString(),
                Rules.TotalValue(final, Owner.P2).ToString(),
                model != null && model.Observations > 0 ? model.MostLikely.ToString() : "",
                model != null && model.Observations > 0 ? model.Confidence.ToString("F3", CultureInfo.InvariantCulture) : "",
                botMoves > 0 ? (sumDepth / botMoves).ToString("F2", CultureInfo.InvariantCulture) : "",
                botMoves > 0 ? (sumNodes / botMoves).ToString("F0", CultureInfo.InvariantCulture) : "",
                botMoves > 0 ? (sumMs / botMoves).ToString("F0", CultureInfo.InvariantCulture) : "",
            };
            for (int p = 0; p < 2; p++)
                for (int a = 0; a < 8; a++)
                    row.Add(actionCounts[p, a].ToString());

            AppendLines(MatchesPath, MatchHeader, string.Join(",", row.ToArray()) + Environment.NewLine);
            AppendLines(MovesPath, MoveHeader, moveRows.ToString());
        }
        catch (Exception)
        {
            // Never let logging break the game (read-only disk, file open in Excel, ...).
        }
        moveRows.Length = 0;
    }

    static void AppendLines(string path, string header, string text)
    {
        bool isNew = !File.Exists(path);
        using (var w = new StreamWriter(path, true, new UTF8Encoding(false)))
        {
            if (isNew) w.WriteLine(header);
            w.Write(text);
        }
    }

    static int CountPieces(GameState s, Owner o)
    {
        int n = 0;
        for (int i = 0; i < s.Pieces.Count; i++) if (s.Pieces[i].Owner == o) n++;
        return n;
    }

    static string Csv(string text)
    {
        if (text.IndexOfAny(new[] { ',', '"', '\n' }) < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}