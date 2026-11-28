using System;
using System.Collections.Generic;

// create static Board
public static class Board
{
    public const int Radius = 4;   // board has radius of 4 

    public static bool IsOnBoard(Hex h) =>
        Math.Abs(h.Q) <= Radius && Math.Abs(h.R) <= Radius && Math.Abs(h.Q + h.R) <= Radius;

    public static IEnumerable<Hex> AllCells()
    {
        for (int r = -Radius; r <= Radius; r++)
            for (int q = -Radius; q <= Radius; q++)
            {
                var h = new Hex(q, r);
                if (IsOnBoard(h)) yield return h;
            }
    }

    public static bool IsHomeZone(Owner owner, Hex h) =>
        IsOnBoard(h) && (owner == Owner.P1 ? h.R >= Radius - 1 : h.R <= -(Radius - 1));

    public static Hex KingStart(Owner owner) =>
        owner == Owner.P1 ? new Hex(0, Radius) : new Hex(0, -Radius);

    static readonly Hex[] P1Forward = { new Hex(0, -1), new Hex(1, -1) };
    static readonly Hex[] P2Forward = { new Hex(0, 1), new Hex(-1, 1) };

    public static Hex[] PawnForward(Owner owner) => owner == Owner.P1 ? P1Forward : P2Forward;

    public static Owner Opponent(Owner o) => o == Owner.P1 ? Owner.P2 : Owner.P1;
}