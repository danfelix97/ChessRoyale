using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Bot-vs-bot testing without any Unity types, so it can run on a background thread.
// Plays the Minimax AI (the one under test) against a baseline opponent and records the results.

public enum ArenaOpponent { RandomBot, MinimaxEasy, MinimaxMedium, MinimaxHard }

public class ArenaSettings
{
    public int Games = 50;
    public AiLevel AiLevel = AiLevel.Hard;
    public int AiTimeLimitMs = 300;        // 0 = use the level's normal time limit (Hard = 1500 ms, slow for many games)
    public bool UseOpponentModel = true;   // the AI learns the opponent's style and adapts its heuristic
    public ArenaOpponent Opponent = ArenaOpponent.RandomBot;
    public bool AlternateSides = true;     // the AI plays P1 in even games and P2 in odd games
    public int Seed = 12345;
    public int TurnLimit = 20;
    public string Directory = "";          // where arena_games.csv and arena_summary.csv are written
}

public class ArenaGameResult
{
    public int Game;
    public Owner AiSide;
    public string Result;                  // "AI win", "Opponent win" or "Draw"
    public int Rounds;
    public int AiKingHp, OppKingHp;
    public double AvgDepth, AvgNodes, AvgMs;
}

public class ArenaSummary
{
    public int Games, AiWins, OppWins, Draws;
    public double AiWinRate, AvgRounds, AvgKingHpMargin, AvgDepth, AvgNodes, AvgMs;

    public override string ToString() =>
        $"{Games} games: AI {AiWins} wins, opponent {OppWins} wins, {Draws} draws ({AiWinRate:P0} AI win rate) | " +
        $"avg rounds {AvgRounds:F1} | avg King HP margin {AvgKingHpMargin:+0.0;-0.0} | " +
        $"avg depth {AvgDepth:F1} | avg nodes {AvgNodes:F0} | avg {AvgMs:F0} ms/move";
}

public static class ArenaRunner
{
    public static ArenaSummary Run(ArenaSettings cfg, Action<ArenaGameResult, int> onGame, Func<bool> cancelled)
    {
        var results = new List<ArenaGameResult>();
        string runId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        DateTime start = DateTime.Now;

        for (int g = 0; g < cfg.Games; g++)
        {
            if (cancelled != null && cancelled()) break;
            ArenaGameResult r = PlayGame(cfg, g, cancelled);
            if (r == null) break;   // cancelled mid-game
            results.Add(r);
            if (cfg.Directory.Length > 0) AppendGame(cfg, runId, r);
            if (onGame != null) onGame(r, cfg.Games);
        }

        ArenaSummary sum = Summarize(results);
        if (cfg.Directory.Length > 0 && results.Count > 0) AppendSummary(cfg, runId, start, sum);
        return sum;
    }

    static AiConfig MakeConfig(AiLevel level, int timeLimitMs)
    {
        AiConfig c = AiConfig.ForLevel(level);
        if (timeLimitMs > 0) c.TimeLimitMs = timeLimitMs;
        return c;
    }

    static ArenaGameResult PlayGame(ArenaSettings cfg, int g, Func<bool> cancelled)
    {
        Owner aiSide = cfg.AlternateSides && g % 2 == 1 ? Owner.P2 : Owner.P1;
        var rng = new Random(cfg.Seed + g);
        var model = new OpponentModel();
        GameState s = Rules.NewMatch(cfg.TurnLimit);

        double depthSum = 0, nodeSum = 0, msSum = 0; int aiMoves = 0;
        int guard = 0;

        while (Rules.GetOutcome(s) == Outcome.Ongoing && guard++ < 2000)
        {
            if (cancelled != null && cancelled()) return null;

            Move m;
            if (s.Current == aiSide)
            {
                AiConfig c = MakeConfig(cfg.AiLevel, cfg.AiTimeLimitMs);
                if (cfg.UseOpponentModel) c.Weights = model.Adapt(s, c.Weights);
                SearchResult res = new MinimaxAI(c, new Random(rng.Next())).ChooseMove(s.Clone());
                m = res.Best;
                depthSum += res.DepthReached; nodeSum += res.Nodes; msSum += res.ElapsedMs; aiMoves++;
            }
            else
            {
                switch (cfg.Opponent)
                {
                    case ArenaOpponent.MinimaxEasy:   m = new MinimaxAI(MakeConfig(AiLevel.Easy, 0), new Random(rng.Next())).ChooseMove(s.Clone()).Best; break;
                    case ArenaOpponent.MinimaxMedium: m = new MinimaxAI(MakeConfig(AiLevel.Medium, 0), new Random(rng.Next())).ChooseMove(s.Clone()).Best; break;
                    case ArenaOpponent.MinimaxHard:   m = new MinimaxAI(MakeConfig(AiLevel.Hard, cfg.AiTimeLimitMs), new Random(rng.Next())).ChooseMove(s.Clone()).Best; break;
                    default: m = RandomBot.Choose(s, rng); break;
                }
                if (cfg.UseOpponentModel) model.Observe(s, m);
            }
            Rules.ApplyInPlace(s, m);
        }

        Outcome o = Rules.GetOutcome(s);
        string result;
        if (o == Outcome.Draw || o == Outcome.Ongoing) result = "Draw";
        else result = (o == Outcome.P1Wins) == (aiSide == Owner.P1) ? "AI win" : "Opponent win";

        Owner oppSide = aiSide == Owner.P1 ? Owner.P2 : Owner.P1;
        Piece aiKing = s.KingOf(aiSide), oppKing = s.KingOf(oppSide);
        return new ArenaGameResult
        {
            Game = g + 1,
            AiSide = aiSide,
            Result = result,
            Rounds = Math.Max(s.Player(Owner.P1).TurnsTaken, s.Player(Owner.P2).TurnsTaken),
            AiKingHp = aiKing == null ? 0 : aiKing.Hp,
            OppKingHp = oppKing == null ? 0 : oppKing.Hp,
            AvgDepth = aiMoves > 0 ? depthSum / aiMoves : 0,
            AvgNodes = aiMoves > 0 ? nodeSum / aiMoves : 0,
            AvgMs = aiMoves > 0 ? msSum / aiMoves : 0
        };
    }

    public static ArenaSummary Summarize(List<ArenaGameResult> rs)
    {
        var sum = new ArenaSummary { Games = rs.Count };
        double rounds = 0, margin = 0, depth = 0, nodes = 0, ms = 0;
        foreach (ArenaGameResult r in rs)
        {
            if (r.Result == "AI win") sum.AiWins++;
            else if (r.Result == "Opponent win") sum.OppWins++;
            else sum.Draws++;
            rounds += r.Rounds; margin += r.AiKingHp - r.OppKingHp;
            depth += r.AvgDepth; nodes += r.AvgNodes; ms += r.AvgMs;
        }
        if (rs.Count > 0)
        {
            sum.AiWinRate = (double)sum.AiWins / rs.Count;
            sum.AvgRounds = rounds / rs.Count; sum.AvgKingHpMargin = margin / rs.Count;
            sum.AvgDepth = depth / rs.Count; sum.AvgNodes = nodes / rs.Count; sum.AvgMs = ms / rs.Count;
        }
        return sum;
    }

    static string Inv(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    static void AppendGame(ArenaSettings cfg, string runId, ArenaGameResult r)
    {
        Directory.CreateDirectory(cfg.Directory);
        string path = Path.Combine(cfg.Directory, "arena_games.csv");
        bool header = !File.Exists(path);
        var sb = new StringBuilder();
        if (header) sb.AppendLine("run_id,game,ai_side,ai_level,opponent,model_on,ai_time_limit_ms,result,rounds,ai_king_hp,opp_king_hp,avg_depth,avg_nodes,avg_ms");
        sb.AppendLine(string.Join(",", new[] {
            runId, r.Game.ToString(), r.AiSide.ToString(), cfg.AiLevel.ToString(), cfg.Opponent.ToString(),
            cfg.UseOpponentModel ? "1" : "0", cfg.AiTimeLimitMs.ToString(), r.Result, r.Rounds.ToString(),
            r.AiKingHp.ToString(), r.OppKingHp.ToString(), Inv(r.AvgDepth), Inv(r.AvgNodes), Inv(r.AvgMs) }));
        File.AppendAllText(path, sb.ToString());
    }

    static void AppendSummary(ArenaSettings cfg, string runId, DateTime start, ArenaSummary s)
    {
        Directory.CreateDirectory(cfg.Directory);
        string path = Path.Combine(cfg.Directory, "arena_summary.csv");
        bool header = !File.Exists(path);
        var sb = new StringBuilder();
        if (header) sb.AppendLine("run_id,start_time,games,ai_level,opponent,model_on,ai_time_limit_ms,ai_wins,opp_wins,draws,ai_win_rate,avg_rounds,avg_king_hp_margin,avg_depth,avg_nodes,avg_ms");
        sb.AppendLine(string.Join(",", new[] {
            runId, start.ToString("yyyy-MM-dd HH:mm:ss"), s.Games.ToString(), cfg.AiLevel.ToString(), cfg.Opponent.ToString(),
            cfg.UseOpponentModel ? "1" : "0", cfg.AiTimeLimitMs.ToString(), s.AiWins.ToString(), s.OppWins.ToString(), s.Draws.ToString(),
            Inv(s.AiWinRate), Inv(s.AvgRounds), Inv(s.AvgKingHpMargin), Inv(s.AvgDepth), Inv(s.AvgNodes), Inv(s.AvgMs) }));
        File.AppendAllText(path, sb.ToString());
    }
}