using System;

public enum MoveKind { Deploy, Step, Attack, Merge, Zap, Heal, Pass, Timeout }

public readonly struct Move : IEquatable<Move>
{
    public readonly MoveKind Kind;
    public readonly int PieceId;    
    public readonly int TargetId;    // attack/zap/heal target or the absorbed piece
    public readonly int HandIndex;   // which hand slot
    public readonly Hex To;          // cell, step destination, attack target cell

    Move(MoveKind kind, int pieceId, int targetId, int handIndex, Hex to)
    {
        Kind = kind; PieceId = pieceId; TargetId = targetId; HandIndex = handIndex; To = to;
    }

    public static Move Deploy(int handIndex, Hex to) => new Move(MoveKind.Deploy, -1, -1, handIndex, to);
    public static Move Step(int pieceId, Hex to) => new Move(MoveKind.Step, pieceId, -1, -1, to);
    public static Move Attack(int pieceId, int targetId, Hex targetPos) => new Move(MoveKind.Attack, pieceId, targetId, -1, targetPos);
    public static Move Merge(int firstId, int secondId) => new Move(MoveKind.Merge, firstId, secondId, -1, default);
    public static Move Zap(int targetId) => new Move(MoveKind.Zap, -1, targetId, -1, default);
    public static Move Heal(int targetId) => new Move(MoveKind.Heal, -1, targetId, -1, default);
    public static Move Pass() => new Move(MoveKind.Pass, -1, -1, -1, default);
  
    public static Move Timeout() => new Move(MoveKind.Timeout, -1, -1, -1, default);

    public bool Equals(Move o) =>
        Kind == o.Kind && PieceId == o.PieceId && TargetId == o.TargetId &&
        HandIndex == o.HandIndex && To == o.To;
    public override bool Equals(object obj) => obj is Move m && Equals(m);
    public override int GetHashCode()
    {
        unchecked
        {
            int h = (int)Kind;
            h = h * 397 ^ PieceId;
            h = h * 397 ^ TargetId;
            h = h * 397 ^ HandIndex;
            h = h * 397 ^ To.GetHashCode();
            return h;
        }
    }

    public override string ToString()
    {
        switch (Kind)
        {
            case MoveKind.Deploy: return $"Deploy hand[{HandIndex}] at {To}";
            case MoveKind.Step:   return $"Move #{PieceId} to {To}";
            case MoveKind.Attack: return $"Attack #{PieceId} -> #{TargetId} at {To}";
            case MoveKind.Merge:  return $"Merge #{PieceId} + #{TargetId}";
            case MoveKind.Zap:    return $"Zap #{TargetId}";
            case MoveKind.Heal:   return $"Heal #{TargetId}";
            case MoveKind.Timeout: return "Timeout";
            default:              return "Pass";
        }
    }
}