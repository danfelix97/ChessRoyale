using System;

// Values behind the greedy heuristics. AI looks at the board, couts up a score, and evaluates 

public class HeuristicWeights
{
    public double Material = 10;      // value of PIECE cost and scaled by remaining health
    public double KingHp = 30;        // value of KING HP difference
    public double Elixir = 3;         // value of ELIXIR difference
    public double Advance = 2;        // value of cell closeness to the enemy king
    public double KingThreat = 12;    // value of damage that can hit the bot king currently
    public double Spells = 2;         // value of spell ZAP that is ready to cast

    public HeuristicWeights Clone() => (HeuristicWeights)MemberwiseClone();
}

// Positive is good for human player, negative is good for AI opponent
// H(s, P1) == -H(s, P2).
public static class Evaluator
{
    public const double WinScore = 100000; //the score returned when a win happens

    public static double Evaluate(GameState s, Owner me, HeuristicWeights w)
    {
        Owner them = Board.Opponent(me);
        Piece myKing = s.KingOf(me);
        Piece theirKing = s.KingOf(them);
        if (myKing == null || theirKing == null) return 0;

        double score = 0;

        for (int i = 0; i < s.Pieces.Count; i++)
        {
            Piece p = s.Pieces[i]; //the piece that is being scored
            double sign = p.Owner == me ? 1 : -1; 
            Piece enemyKing = p.Owner == me ? theirKing : myKing;

            if (!p.IsKing)
            {
                // 1. Material: cost of the piece divided by its health
                double hpFraction = (double)p.Hp / p.MaxHp;
                score += sign * w.Material * p.Value * (0.5 + 0.5 * hpFraction);

                // 2. Advancement: the pieces and their distance from the king
                int dist = Hex.Distance(p.Pos, enemyKing.Pos);
                score += sign * w.Advance * Math.Max(0, 2 * Board.Radius - dist);
            }

            // 3. King threat: damage that could hit the enemy king this turn
            if (Rules.Reaches(s, p, enemyKing.Pos))
                score += sign * w.KingThreat * p.Damage;
        }

        // 4. King health: kings HP minus theirs x 30
        score += w.KingHp * (myKing.Hp - theirKing.Hp);

        // 5. Resources: elixir and ready spells.
        PlayerState mine = s.Player(me);
        PlayerState theirs = s.Player(them);
        score += w.Elixir * (mine.Elixir - theirs.Elixir); //elixir score - their score x 3
        score += w.Spells * (Ready(mine.ZapCooldown) - Ready(theirs.ZapCooldown)); // x 2
        score += w.Spells * (Ready(mine.HealCooldown) - Ready(theirs.HealCooldown)); // x 2

        return score;
    }

    static int Ready(int cooldown) => cooldown == 0 ? 1 : 0; // ready is 1, not ready is 0
}