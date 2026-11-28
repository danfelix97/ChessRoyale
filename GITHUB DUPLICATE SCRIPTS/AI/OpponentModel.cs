using System;

public enum PlayStyle { Aggressive, Defensive, Balanced }
public enum GameStage { Opening, Midgame, Endgame }
public enum ObservedAction { Deploy, Advance, Hold, Attack, Merge, Zap, Heal, Pass }

// Naive Bayes model of the human opponent's play style (Aggressive / Defensive / Balanced).
// Each opponent move is evidence; Bayes' rule updates the belief, conditioned on game stage.
// The belief drifts back toward uniform so a change of style is noticed.
// Likelihood tables are hand-set starting values, to be refined from logged matches.
public class OpponentModel
{
    const int Styles = 3, Stages = 3, Actions = 8;

    // P(action | style); actions: Deploy, Advance, Hold, Attack, Merge, Zap, Heal, Pass
    static readonly double[][] BaseLikelihood =
    {
        /* Aggressive */ new[] { 0.20, 0.30, 0.04, 0.30, 0.04, 0.08, 0.02, 0.02 },
        /* Defensive  */ new[] { 0.30, 0.08, 0.22, 0.08, 0.08, 0.06, 0.14, 0.04 },
        /* Balanced   */ new[] { 0.27, 0.20, 0.12, 0.17, 0.07, 0.07, 0.07, 0.03 },
    };

    // Stage adjustment to each action's likelihood
    static readonly double[][] StageFactor =
    {
        /* Opening */ new[] { 2.0, 1.0, 1.0, 0.3, 0.5, 0.5, 0.3, 1.0 },
        /* Midgame */ new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 },
        /* Endgame */ new[] { 0.5, 1.0, 1.0, 1.5, 1.0, 1.3, 1.3, 1.5 },
    };

    // Heuristic weight multipliers (Material, KingHp, Elixir, Advance, KingThreat, Spells) per opponent style
    static readonly double[][] StyleMultiplier =
    {
        /* vs Aggressive */ new[] { 1.1, 1.3, 1.2, 0.7, 1.0, 1.5 },   // defend
        /* vs Defensive  */ new[] { 1.0, 0.9, 0.8, 1.5, 1.4, 1.0 },   // attack
        /* vs Balanced   */ new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 },
    };

    static readonly double[][] StageMultiplier =
    {
        /* Opening */ new[] { 1.0, 1.0, 1.3, 0.6, 0.5, 1.0 },         // build up
        /* Midgame */ new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 },
        /* Endgame */ new[] { 0.8, 1.5, 0.5, 1.0, 1.4, 1.0 },         // King HP decides the cap
    };

    const double Drift = 0.04;   // forgetting rate

    readonly double[,,] likelihood = BuildLikelihood();

    // Belief per style (sums to 1), indexed by PlayStyle
    public double[] Belief = new double[Styles];
    public int Observations { get; private set; }

    public OpponentModel() { Reset(); }

    public void Reset()
    {
        for (int i = 0; i < Styles; i++) Belief[i] = 1.0 / Styles;
        Observations = 0;
    }

    static double[,,] BuildLikelihood()
    {
        var table = new double[Styles, Stages, Actions];
        for (int st = 0; st < Styles; st++)
            for (int sg = 0; sg < Stages; sg++)
            {
                double sum = 0;
                for (int a = 0; a < Actions; a++)
                {
                    table[st, sg, a] = BaseLikelihood[st][a] * StageFactor[sg][a];
                    sum += table[st, sg, a];
                }
                for (int a = 0; a < Actions; a++) table[st, sg, a] /= sum;
            }
        return table;
    }

    // Stage from the current player's turns taken
    public static GameStage StageOf(GameState s)
    {
        int turns = s.Me.TurnsTaken;
        if (turns < 5) return GameStage.Opening;
        if (turns < 13) return GameStage.Midgame;
        return GameStage.Endgame;
    }

    // Sorts a move into one of the 8 action types
    public static ObservedAction Classify(GameState before, Move m)
    {
        switch (m.Kind)
        {
            case MoveKind.Deploy: return ObservedAction.Deploy;
            case MoveKind.Attack: return ObservedAction.Attack;
            case MoveKind.Merge: return ObservedAction.Merge;
            case MoveKind.Zap: return ObservedAction.Zap;
            case MoveKind.Heal: return ObservedAction.Heal;
            case MoveKind.Step:
            {
                Piece mover = null;
                for (int i = 0; i < before.Pieces.Count; i++)
                    if (before.Pieces[i].Id == m.PieceId) { mover = before.Pieces[i]; break; }
                Piece enemyKing = before.KingOf(Board.Opponent(before.Current));
                if (mover == null || enemyKing == null) return ObservedAction.Hold;
                return Hex.Distance(m.To, enemyKing.Pos) < Hex.Distance(mover.Pos, enemyKing.Pos)
                    ? ObservedAction.Advance : ObservedAction.Hold;
            }
            default: return ObservedAction.Pass;   // Pass, Timeout
        }
    }

    // Call with the position before the opponent's move, plus the move
    public void Observe(GameState before, Move m)
    {
        int stage = (int)StageOf(before);
        int action = (int)Classify(before, m);

        double sum = 0;
        for (int st = 0; st < Styles; st++)
        {
            Belief[st] *= likelihood[st, stage, action];   // Bayes' rule
            sum += Belief[st];
        }
        for (int st = 0; st < Styles; st++)
        {
            Belief[st] /= sum;                                         // normalize
            Belief[st] = (1 - Drift) * Belief[st] + Drift / Styles;
        }
        Observations++;
    }

    public PlayStyle MostLikely
    {
        get
        {
            int best = 0;
            for (int i = 1; i < Styles; i++) if (Belief[i] > Belief[best]) best = i;
            return (PlayStyle)best;
        }
    }

    public double Confidence => Belief[(int)MostLikely];

    // Base weights adjusted for the stage and the likely opponent style
    public HeuristicWeights Adapt(GameState s, HeuristicWeights baseWeights)
    {
        int stage = (int)StageOf(s);
        var m = new double[6];
        for (int k = 0; k < 6; k++)
        {
            double styleMix = 0;
            for (int st = 0; st < Styles; st++) styleMix += Belief[st] * StyleMultiplier[st][k];
            m[k] = styleMix * StageMultiplier[stage][k];
        }

        HeuristicWeights w = baseWeights.Clone();
        w.Material *= m[0];
        w.KingHp *= m[1];
        w.Elixir *= m[2];
        w.Advance *= m[3];
        w.KingThreat *= m[4];
        w.Spells *= m[5];
        return w;
    }

    public override string ToString() =>
        $"Aggressive {Belief[0] * 100:F0}%, Defensive {Belief[1] * 100:F0}%, Balanced {Belief[2] * 100:F0}% (after {Observations} moves)";
}