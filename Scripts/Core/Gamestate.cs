using System;
using System.Collections.Generic;
using System.Text;

public class PlayerState
{
    public int Elixir;
    public List<PieceType> Hand = new List<PieceType>();    
    public List<PieceType> Queue = new List<PieceType>();   
    public int ZapCooldown;
    public int HealCooldown;
    public int TurnsTaken;

    public static readonly PieceType[] DeckOrder =
    {
        PieceType.Pawn, PieceType.Pawn, PieceType.Knight, PieceType.Bishop,
        PieceType.Bishop, PieceType.Rook, PieceType.Knight, PieceType.Queen
    };

    public static PlayerState NewPlayer()
    {
        var p = new PlayerState { Elixir = GameConfig.StartElixir };
        for (int i = 0; i < DeckOrder.Length; i++)
        {
            if (i < GameConfig.HandSize) p.Hand.Add(DeckOrder[i]);
            else p.Queue.Add(DeckOrder[i]);
        }
        return p;
    }

    public PlayerState Clone()
    {
        var copy = new PlayerState();
        copy.Elixir = Elixir;
        copy.Hand = new List<PieceType>(Hand);
        copy.Queue = new List<PieceType>(Queue);
        copy.ZapCooldown = ZapCooldown;
        copy.HealCooldown = HealCooldown;
        copy.TurnsTaken = TurnsTaken;
        return copy;
    }
}

public class GameState
{
    public readonly List<Piece> Pieces = new List<Piece>();
    public readonly PlayerState[] Players = new PlayerState[2];
    public Owner Current = Owner.P1;   // assumption: Player 1 moves first
    public int NextPieceId;
    public int TurnLimit { get; private set; } = GameConfig.MaxTurnsPerPlayer;

    public static GameState NewGame(int turnLimit = GameConfig.MaxTurnsPerPlayer)
    {
        var s = new GameState { TurnLimit = turnLimit };
        s.Players[0] = PlayerState.NewPlayer();
        s.Players[1] = PlayerState.NewPlayer();
        s.AddPiece(PieceType.King, Owner.P1, Board.KingStart(Owner.P1), false);
        s.AddPiece(PieceType.King, Owner.P2, Board.KingStart(Owner.P2), false);
        return s;
    }

    public PlayerState Player(Owner o) => Players[(int)o];
    public PlayerState Me => Players[(int)Current];
    public PlayerState Them => Players[(int)Board.Opponent(Current)];

    public Piece AddPiece(PieceType type, Owner owner, Hex pos, bool summoned)
    {
        var p = Piece.Create(NextPieceId++, type, owner, pos, summoned);
        Pieces.Add(p);
        return p;
    }

    public Piece PieceAt(Hex h)
    {
        for (int i = 0; i < Pieces.Count; i++)
            if (Pieces[i].Pos == h) return Pieces[i];
        return null;
    }

    public Piece KingOf(Owner o)
    {
        for (int i = 0; i < Pieces.Count; i++)
            if (Pieces[i].Owner == o && Pieces[i].IsKing) return Pieces[i];
        return null;
    }

    public GameState Clone()
    {
        var c = new GameState { TurnLimit = TurnLimit };
        for (int i = 0; i < Pieces.Count; i++) c.Pieces.Add(Pieces[i].Clone());
        c.Players[0] = Players[0].Clone();
        c.Players[1] = Players[1].Clone();
        c.Current = Current;
        c.NextPieceId = NextPieceId;
        return c;
    }

    public string ToAscii()
    {
        var sb = new StringBuilder();
        for (int r = -Board.Radius; r <= Board.Radius; r++)
        {
            sb.Append(' ', Math.Abs(r));
            for (int q = -Board.Radius; q <= Board.Radius; q++)
            {
                var h = new Hex(q, r);
                if (!Board.IsOnBoard(h)) continue;
                var p = PieceAt(h);
                sb.Append(p == null ? '.' : p.Symbol);
                sb.Append(p != null && p.IsMerged ? '+' : ' ');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
