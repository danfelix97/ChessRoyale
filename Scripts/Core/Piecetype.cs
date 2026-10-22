using System;

public enum Owner { P1, P2 }

public enum PieceType { Pawn, Knight, Bishop, Rook, Queen, King }

[Flags]
public enum MovePattern
{
    None   = 0,
    Pawn   = 1,
    Knight = 2,
    Bishop = 4,
    Rook   = 8,
    King   = 16
}

public readonly struct PieceStats
{
    public readonly int Cost;
    public readonly int Hp;
    public readonly int Damage;
    public readonly MovePattern Pattern;

    public PieceStats(int cost, int hp, int damage, MovePattern pattern)
    {
        Cost = cost; Hp = hp; Damage = damage; Pattern = pattern;
    }

    public static PieceStats Get(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn:   return new PieceStats(1, 2, 1, MovePattern.Pawn);
            case PieceType.Knight: return new PieceStats(3, 3, 2, MovePattern.Knight);
            case PieceType.Bishop: return new PieceStats(3, 3, 2, MovePattern.Bishop);
            case PieceType.Rook:   return new PieceStats(5, 5, 3, MovePattern.Rook);
            case PieceType.Queen:  return new PieceStats(8, 6, 4, MovePattern.Bishop | MovePattern.Rook);
            case PieceType.King:   return new PieceStats(0, 8, 1, MovePattern.King);
            default: throw new ArgumentOutOfRangeException(nameof(type));
        }
    }
}

// Value numbers
public static class GameConfig
{
    public const int StartElixir = 5;
    public const int ElixirCap = 10;
    public const int ElixirPerTurn = 1;
    public const int KillElixir = 1;
    public const int HandSize = 4;
    public const int MaxTurnsPerPlayer = 20;

    public const int MergeCost = 1;
    public const int MergedMaxHpCap = 8;

    public const int ZapCost = 2;
    public const int ZapCooldown = 3;
    public const int ZapDamage = 2;
    public const int ZapRange = 2;

    public const int HealCost = 2;
    public const int HealCooldown = 4;
    public const int HealAmount = 3;

    public const int MeterStartSeconds = 15;
    public const int MeterFloorSeconds = 5;
    public const int MeterDropEveryRounds = 3;
    public const int MeterTimeoutElixirLoss = 1;
}