using System;
using System.Collections.Generic;

public enum Outcome { Ongoing, P1Wins, P2Wins, Draw }

// All game rules
public static class Rules
{
    // START a match
    public static GameState NewMatch(int turnLimit = GameConfig.MaxTurnsPerPlayer)
    {
        var s = GameState.NewGame(turnLimit);
        BeginTurn(s);
        return s;
    }

    // Creates legal moves

    public static List<Move> GetLegalMoves(GameState s)
    {
        var list = new List<Move>();
        GetLegalMoves(s, list);
        return list;
    }

    public static void GetLegalMoves(GameState s, List<Move> moves)
    {
        moves.Clear();
        if (GetOutcome(s) != Outcome.Ongoing) return;

        Owner owner = s.Current;
        PlayerState me = s.Me;

        // 1. Put piece from hand onto board
        for (int i = 0; i < me.Hand.Count; i++)
        {
            if (PieceStats.Get(me.Hand[i]).Cost > me.Elixir) continue;
            foreach (Hex cell in HomeCells[(int)owner])
                if (s.PieceAt(cell) == null)
                    moves.Add(Move.Deploy(i, cell));
        }

        // 2&3. Move or attack
        for (int i = 0; i < s.Pieces.Count; i++)
        {
            Piece p = s.Pieces[i];
            if (p.Owner == owner && !p.Summoned)
                AddPieceActions(s, p, moves);
        }

        // 4. Merge two pieces
        if (me.Elixir >= GameConfig.MergeCost)
        {
            for (int i = 0; i < s.Pieces.Count; i++)
            {
                Piece a = s.Pieces[i];
                if (!CanMerge(a, owner)) continue;
                for (int j = i + 1; j < s.Pieces.Count; j++)
                {
                    Piece b = s.Pieces[j];
                    if (!CanMerge(b, owner)) continue;
                    if (Hex.Distance(a.Pos, b.Pos) != 1) continue;
                    if (!MergeAddsMovement(a, b)) continue;
                    moves.Add(Move.Merge(a.Id, b.Id));   // result stands on a's cell
                    moves.Add(Move.Merge(b.Id, a.Id));   // result stands on b's cell
                }
            }
        }

        // 5. Zap enemy piece
        if (me.ZapCooldown == 0 && me.Elixir >= GameConfig.ZapCost)
        {
            for (int i = 0; i < s.Pieces.Count; i++)
            {
                Piece enemy = s.Pieces[i];
                if (enemy.Owner == owner) continue;
                for (int j = 0; j < s.Pieces.Count; j++)
                {
                    Piece mine = s.Pieces[j];
                    if (mine.Owner == owner && Hex.Distance(mine.Pos, enemy.Pos) <= GameConfig.ZapRange)
                    {
                        moves.Add(Move.Zap(enemy.Id));
                        break;
                    }
                }
            }
        }

        // 6. Heal any damaged friendly piece 
        if (me.HealCooldown == 0 && me.Elixir >= GameConfig.HealCost)
        {
            for (int i = 0; i < s.Pieces.Count; i++)
            {
                Piece p = s.Pieces[i];
                if (p.Owner == owner && p.Hp < p.MaxHp)
                    moves.Add(Move.Heal(p.Id));
            }
        }

        // 7. Pass if you have to
        if (moves.Count == 0) moves.Add(Move.Pass());
    }

    [ThreadStatic] static List<Move> reachScratch;

    // True if piece p could attack the given cell right now (used by the AI's evaluation)
    public static bool Reaches(GameState s, Piece p, Hex target)
    {
        if (reachScratch == null) reachScratch = new List<Move>(32);
        reachScratch.Clear();
        AddPieceActions(s, p, reachScratch);
        for (int i = 0; i < reachScratch.Count; i++)
            if (reachScratch[i].Kind == MoveKind.Attack && reachScratch[i].To == target) return true;
        return false;
    }

    static bool CanMerge(Piece p, Owner owner) =>
        p.Owner == owner && !p.Summoned && !p.IsKing && !p.IsMerged;

    static void AddPieceActions(GameState s, Piece p, List<Move> moves)
    {
        MovePattern pat = p.Pattern;

        if ((pat & MovePattern.Pawn) != 0)
            foreach (Hex d in Board.PawnForward(p.Owner)) TryStep(s, p, p.Pos + d, moves);

        if ((pat & MovePattern.Knight) != 0)
            foreach (Hex d in Hex.KnightOffsets) TryStep(s, p, p.Pos + d, moves);

        if ((pat & MovePattern.King) != 0)
            foreach (Hex d in Hex.KingOffsets) TryStep(s, p, p.Pos + d, moves);

        if ((pat & MovePattern.Bishop) != 0)
            foreach (Hex d in Hex.DiagonalDirs) Slide(s, p, d, moves);

        if ((pat & MovePattern.Rook) != 0)
            foreach (Hex d in Hex.EdgeDirs) Slide(s, p, d, moves);
    }

    // Reach is only 1 cell
    static void TryStep(GameState s, Piece p, Hex to, List<Move> moves)
    {
        if (!Board.IsOnBoard(to)) return;
        Piece other = s.PieceAt(to);
        if (other == null) moves.Add(Move.Step(p.Id, to));
        else if (other.Owner != p.Owner) moves.Add(Move.Attack(p.Id, other.Id, to));
    }

    static void Slide(GameState s, Piece p, Hex dir, List<Move> moves)
    {
        Hex c = p.Pos + dir;
        while (Board.IsOnBoard(c))
        {
            Piece other = s.PieceAt(c);
            if (other == null)
            {
                moves.Add(Move.Step(p.Id, c));
            }
            else
            {
                if (other.Owner != p.Owner) moves.Add(Move.Attack(p.Id, other.Id, c));
                break;
            }
            c = c + dir;
        }
    }

    static readonly HashSet<Hex>[] Footprints = BuildFootprints();

    static HashSet<Hex>[] BuildFootprints()
    {
        var result = new HashSet<Hex>[32 * 2];
        for (int pat = 0; pat < 32; pat++)
        {
            for (int o = 0; o < 2; o++)
            {
                var set = new HashSet<Hex>();
                var pattern = (MovePattern)pat;
                var owner = (Owner)o;

                if ((pattern & MovePattern.Pawn) != 0)
                    foreach (Hex d in Board.PawnForward(owner)) set.Add(d);
                if ((pattern & MovePattern.Knight) != 0)
                    foreach (Hex d in Hex.KnightOffsets) set.Add(d);
                if ((pattern & MovePattern.King) != 0)
                    foreach (Hex d in Hex.KingOffsets) set.Add(d);
                if ((pattern & MovePattern.Bishop) != 0)
                    foreach (Hex d in Hex.DiagonalDirs)
                        for (int k = 1; k <= 8; k++) set.Add(d * k);
                if ((pattern & MovePattern.Rook) != 0)
                    foreach (Hex d in Hex.EdgeDirs)
                        for (int k = 1; k <= 8; k++) set.Add(d * k);

                result[pat * 2 + o] = set;
            }
        }
        return result;
    }

    static bool MergeAddsMovement(Piece a, Piece b)
    {
        int o = (int)a.Owner;
        int sizeA = Footprints[(int)a.Pattern * 2 + o].Count;
        int sizeB = Footprints[(int)b.Pattern * 2 + o].Count;
        int sizeUnion = Footprints[(int)(a.Pattern | b.Pattern) * 2 + o].Count;
        return sizeUnion > sizeA && sizeUnion > sizeB;
    }

    static readonly Hex[][] HomeCells = BuildHomeCells();

    static Hex[][] BuildHomeCells()
    {
        var result = new Hex[2][];
        for (int o = 0; o < 2; o++)
        {
            var list = new List<Hex>();
            foreach (Hex h in Board.AllCells())
                if (Board.IsHomeZone((Owner)o, h)) list.Add(h);
            result[o] = list.ToArray();
        }
        return result;
    }

    public static GameState Apply(GameState s, Move m)
    {
        GameState copy = s.Clone();
        ApplyInPlace(copy, m);
        return copy;
    }

    public static void ApplyInPlace(GameState s, Move m)
    {
        PlayerState me = s.Me;
        Owner owner = s.Current;

        switch (m.Kind)
        {
            case MoveKind.Deploy:
            {
                PieceType card = me.Hand[m.HandIndex];
                me.Elixir -= PieceStats.Get(card).Cost;
                s.AddPiece(card, owner, m.To, true);
                me.Hand[m.HandIndex] = me.Queue[0];
                me.Queue.RemoveAt(0);
                me.Queue.Add(card);
                break;
            }
            case MoveKind.Step:
                FindById(s, m.PieceId).Pos = m.To;
                break;

            case MoveKind.Attack:
            {
                Piece attacker = FindById(s, m.PieceId);
                Piece target = FindById(s, m.TargetId);
                DealDamage(s, target, attacker.Damage, owner);
                break;
            }
            case MoveKind.Merge:
            {
                Piece first = FindById(s, m.PieceId);
                Piece second = FindById(s, m.TargetId);
                me.Elixir -= GameConfig.MergeCost;

                first.MaxHp = Math.Min(GameConfig.MergedMaxHpCap, first.MaxHp + second.MaxHp);
                first.Hp = Math.Min(first.MaxHp, first.Hp + second.Hp);
                first.Damage = Math.Max(first.Damage, second.Damage);
                first.Value += second.Value;
                first.Pattern |= second.Pattern;
                first.IsMerged = true;
                first.Summoned = true;
                s.Pieces.Remove(second);
                break;
            }
            case MoveKind.Zap:
                me.Elixir -= GameConfig.ZapCost;
                me.ZapCooldown = GameConfig.ZapCooldown;
                DealDamage(s, FindById(s, m.TargetId), GameConfig.ZapDamage, owner);
                break;

            case MoveKind.Heal:
            {
                me.Elixir -= GameConfig.HealCost;
                me.HealCooldown = GameConfig.HealCooldown;
                Piece p = FindById(s, m.TargetId);
                p.Hp = Math.Min(p.MaxHp, p.Hp + GameConfig.HealAmount);
                break;
            }
            case MoveKind.Timeout:
                me.Elixir = Math.Max(0, me.Elixir - GameConfig.MeterTimeoutElixirLoss);
                break;

            case MoveKind.Pass:
                break;
        }

        EndTurn(s);
    }

    static Piece FindById(GameState s, int id)
    {
        for (int i = 0; i < s.Pieces.Count; i++)
            if (s.Pieces[i].Id == id) return s.Pieces[i];
        throw new InvalidOperationException($"No piece with id {id}");
    }

    // Damage a piece and if killed, gain elixir
    static void DealDamage(GameState s, Piece target, int amount, Owner killer)
    {
        target.Hp -= amount;
        if (target.Hp > 0) return;
        s.Pieces.Remove(target);
        PlayerState k = s.Player(killer);
        k.Elixir = Math.Min(GameConfig.ElixirCap, k.Elixir + GameConfig.KillElixir);
    }

    // End of turn
    static void EndTurn(GameState s)
    {
        s.Me.TurnsTaken++;
        if (GetOutcome(s) != Outcome.Ongoing) return;
        s.Current = Board.Opponent(s.Current);
        BeginTurn(s);
    }

    public static void BeginTurn(GameState s)
    {
        for (int i = 0; i < s.Pieces.Count; i++)
            if (s.Pieces[i].Owner == s.Current) s.Pieces[i].Summoned = false;

        PlayerState me = s.Me;
        me.Elixir = Math.Min(GameConfig.ElixirCap, me.Elixir + GameConfig.ElixirPerTurn);
        me.ZapCooldown = Math.Max(0, me.ZapCooldown - 1);
        me.HealCooldown = Math.Max(0, me.HealCooldown - 1);
    }

    public static int MeterSeconds(GameState s)
    {
        int round = s.Me.TurnsTaken + 1;
        int seconds = GameConfig.MeterStartSeconds - (round - 1) / GameConfig.MeterDropEveryRounds;
        return Math.Max(GameConfig.MeterFloorSeconds, seconds);
    }

    // Win conditions here

    public static Outcome GetOutcome(GameState s)
    {
        Piece k1 = s.KingOf(Owner.P1);
        Piece k2 = s.KingOf(Owner.P2);
        if (k1 == null) return Outcome.P2Wins;
        if (k2 == null) return Outcome.P1Wins;

        bool capReached = s.Players[0].TurnsTaken >= s.TurnLimit &&
                          s.Players[1].TurnsTaken >= s.TurnLimit;
        if (!capReached) return Outcome.Ongoing;

        // Turn cap: 1) higher King HP OR 2) higher total piece value OR 3) draw
        if (k1.Hp != k2.Hp) return k1.Hp > k2.Hp ? Outcome.P1Wins : Outcome.P2Wins;

        int v1 = TotalValue(s, Owner.P1);
        int v2 = TotalValue(s, Owner.P2);
        if (v1 != v2) return v1 > v2 ? Outcome.P1Wins : Outcome.P2Wins;
        return Outcome.Draw;
    }

    public static int TotalValue(GameState s, Owner o)
    {
        int total = 0;
        for (int i = 0; i < s.Pieces.Count; i++)
            if (s.Pieces[i].Owner == o) total += s.Pieces[i].Value;
        return total;
    }
}
