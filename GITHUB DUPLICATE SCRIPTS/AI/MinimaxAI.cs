using System;
using System.Collections.Generic;
using System.Diagnostics;

public enum AiLevel { Easy, Medium, Hard }

// Everything that makes one difficulty level different from another.
public class AiConfig
{
    public int MaxDepth = 4;                  // search depth in plies (one ply = one player's turn)
    public int TimeLimitMs = 1500;            // iterative deepening stops when this runs out
    public double RandomMoveChance = 0;       // chance of playing a random legal move (weaker levels)
    public int MaxDeployCellsPerCard = 4;     // 0 = consider every cell (slower, rarely better)
    public bool UseAlphaBeta = true;          // false = plain minimax (for comparison experiments)
    public bool UseMoveOrdering = true;       // try promising moves first so pruning cuts more
    public HeuristicWeights Weights = new HeuristicWeights();

    public static AiConfig ForLevel(AiLevel level)
    {
        switch (level)
        {
            case AiLevel.Easy:
                return new AiConfig { MaxDepth = 1, TimeLimitMs = 300, RandomMoveChance = 0.35 };
            case AiLevel.Medium:
                return new AiConfig { MaxDepth = 2, TimeLimitMs = 800, RandomMoveChance = 0.10 };
            default:
                return new AiConfig { MaxDepth = 6, TimeLimitMs = 1500, RandomMoveChance = 0 };
        }
    }
}

public class SearchResult
{
    public Move Best;
    public double Score;          // H value of the best line, from the AI's point of view
    public int DepthReached;      // last fully completed depth
    public long Nodes;            // positions visited
    public long Cutoffs;          // branches skipped by alpha-beta
    public int ElapsedMs;
    public bool RandomPick;       // true when a weaker level deliberately played a random move

    public override string ToString() =>
        $"{Best} | score {Score:F0} | depth {DepthReached} | {Nodes} nodes | {Cutoffs} cutoffs | {ElapsedMs} ms" +
        (RandomPick ? " | random" : "");
}

// Minimax search with alpha-beta pruning, move ordering and iterative deepening.
// Plain C# with no Unity types, so it runs safely on a background thread.
// One instance = one search at a time (it keeps counters); make a new one per thread.
public class MinimaxAI
{
    readonly AiConfig config;
    readonly Random rng;

    // Set from another thread to stop the search early (new match, quit, ...).
    public volatile bool CancelRequested;

    Stopwatch clock;
    long nodes, cutoffs;
    bool aborted;
    Owner me;

    public MinimaxAI(AiConfig config, Random rng)
    {
        this.config = config;
        this.rng = rng;
    }

    public SearchResult ChooseMove(GameState root)
    {
        clock = Stopwatch.StartNew();
        nodes = 0;
        cutoffs = 0;
        aborted = false;
        me = root.Current;

        var result = new SearchResult();
        List<Move> all = Rules.GetLegalMoves(root);

        // Weaker levels sometimes just play a random legal move.
        if (config.RandomMoveChance > 0 && rng.NextDouble() < config.RandomMoveChance)
        {
            result.Best = all[rng.Next(all.Count)];
            result.RandomPick = true;
            result.ElapsedMs = (int)clock.ElapsedMilliseconds;
            return result;
        }

        List<Move> rootMoves = OrderedMoves(root);
        result.Best = rootMoves[0];
        if (rootMoves.Count == 1)
        {
            result.ElapsedMs = (int)clock.ElapsedMilliseconds;
            return result;
        }

        // Iterative deepening: finish depth 1, then 2, then 3 ... The last COMPLETE depth wins,
        // so there is always a sensible answer when time runs out.
        Move best = rootMoves[0];
        for (int depth = 1; depth <= config.MaxDepth; depth++)
        {
            double alpha = double.NegativeInfinity;
            double beta = double.PositiveInfinity;
            double bestScore = double.NegativeInfinity;
            Move iterBest = rootMoves[0];

            for (int i = 0; i < rootMoves.Count; i++)
            {
                GameState child = Rules.Apply(root, rootMoves[i]);
                double score = Search(child, depth - 1, alpha, beta);
                if (aborted && depth > 1) break;
                if (score > bestScore)
                {
                    bestScore = score;
                    iterBest = rootMoves[i];
                }
                if (config.UseAlphaBeta && bestScore > alpha) alpha = bestScore;
            }

            if (aborted && depth > 1) break;   // throw away the unfinished iteration

            best = iterBest;
            result.Score = bestScore;
            result.DepthReached = depth;

            // Next iteration starts with the best move so far (a big pruning boost).
            rootMoves.Remove(best);
            rootMoves.Insert(0, best);

            if (Math.Abs(bestScore) > Evaluator.WinScore - 1000) break;      // forced win/loss found
            if (clock.ElapsedMilliseconds * 6 > config.TimeLimitMs) break;   // next depth would not finish
        }

        result.Best = best;
        result.Nodes = nodes;
        result.Cutoffs = cutoffs;
        result.ElapsedMs = (int)clock.ElapsedMilliseconds;
        return result;
    }

    // ---------------------------------------------------------------
    // The search itself. 'me' is the player the AI is choosing for:
    // nodes where me is to move MAXIMIZE, nodes where the opponent is to move MINIMIZE.
    // ---------------------------------------------------------------
    double Search(GameState s, int depth, double alpha, double beta)
    {
        nodes++;
        if ((nodes & 511) == 0 && (CancelRequested || clock.ElapsedMilliseconds > config.TimeLimitMs))
            aborted = true;
        if (aborted) return 0;

        Outcome outcome = Rules.GetOutcome(s);
        if (outcome != Outcome.Ongoing) return TerminalScore(outcome, depth);
        if (depth == 0) return Evaluator.Evaluate(s, me, config.Weights);

        List<Move> moves = OrderedMoves(s);

        if (s.Current == me)
        {
            double best = double.NegativeInfinity;
            for (int i = 0; i < moves.Count; i++)
            {
                double v = Search(Rules.Apply(s, moves[i]), depth - 1, alpha, beta);
                if (v > best) best = v;
                if (config.UseAlphaBeta)
                {
                    if (best > alpha) alpha = best;
                    if (alpha >= beta) { cutoffs++; break; }
                }
            }
            return best;
        }
        else
        {
            double best = double.PositiveInfinity;
            for (int i = 0; i < moves.Count; i++)
            {
                double v = Search(Rules.Apply(s, moves[i]), depth - 1, alpha, beta);
                if (v < best) best = v;
                if (config.UseAlphaBeta)
                {
                    if (best < beta) beta = best;
                    if (alpha >= beta) { cutoffs++; break; }
                }
            }
            return best;
        }
    }

    // Wins found sooner score higher (more depth left = sooner), losses later score higher.
    double TerminalScore(Outcome outcome, int depthLeft)
    {
        if (outcome == Outcome.Draw) return 0;
        bool iWon = (outcome == Outcome.P1Wins && me == Owner.P1) || (outcome == Outcome.P2Wins && me == Owner.P2);
        return iWon ? Evaluator.WinScore + depthLeft : -(Evaluator.WinScore + depthLeft);
    }

    // ---------------------------------------------------------------
    // Move generation + ordering. Good ordering makes alpha-beta prune far more:
    // king attacks and kills first, then other attacks, spells, merges, deploys, steps.
    // ---------------------------------------------------------------
    List<Move> OrderedMoves(GameState s)
    {
        List<Move> moves = Rules.GetLegalMoves(s);
        if (moves.Count <= 1) return moves;

        Piece enemyKing = s.KingOf(Board.Opponent(s.Current));
        var keys = new int[moves.Count];
        for (int i = 0; i < moves.Count; i++) keys[i] = -Priority(s, moves[i], enemyKing);

        Move[] arr = moves.ToArray();
        if (config.UseMoveOrdering) Array.Sort(keys, arr);   // ascending on negated priority = best first

        var result = new List<Move>(arr.Length);
        int limit = config.MaxDeployCellsPerCard;
        int[] deployCount = new int[GameConfig.HandSize];
        for (int i = 0; i < arr.Length; i++)
        {
            Move m = arr[i];
            if (limit > 0 && m.Kind == MoveKind.Deploy)
            {
                if (deployCount[m.HandIndex] >= limit) continue;   // keep only the best few cells per card
                deployCount[m.HandIndex]++;
            }
            result.Add(m);
        }
        return result;
    }

    static Piece Find(GameState s, int id)
    {
        for (int i = 0; i < s.Pieces.Count; i++)
            if (s.Pieces[i].Id == id) return s.Pieces[i];
        return null;
    }

    static int Priority(GameState s, Move m, Piece enemyKing)
    {
        switch (m.Kind)
        {
            case MoveKind.Attack:
            {
                Piece attacker = Find(s, m.PieceId);
                Piece target = Find(s, m.TargetId);
                int p = 10000 + target.Value * 100 + attacker.Damage * 10 - attacker.Value;
                if (target.IsKing) p += 5000;
                if (target.Hp <= attacker.Damage) p += 3000;
                return p;
            }
            case MoveKind.Zap:
            {
                Piece target = Find(s, m.TargetId);
                int p = 2000 + target.Value * 50;
                if (target.IsKing) p += 2000;
                if (target.Hp <= GameConfig.ZapDamage) p += 3000;
                return p;
            }
            case MoveKind.Merge:
                return 1500;
            case MoveKind.Heal:
            {
                Piece target = Find(s, m.TargetId);
                return 300 + (target.MaxHp - target.Hp) * 20 + (target.IsKing ? 200 : 0);
            }
            case MoveKind.Deploy:
            {
                PieceType card = s.Me.Hand[m.HandIndex];
                int closeness = 2 * Board.Radius - Hex.Distance(m.To, enemyKing.Pos);
                return 500 + PieceStats.Get(card).Cost * 10 + closeness;
            }
            case MoveKind.Step:
            {
                int closeness = 2 * Board.Radius - Hex.Distance(m.To, enemyKing.Pos);
                return 100 + closeness;
            }
            default:
                return 0;
        }
    }
}