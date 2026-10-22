using System;

public readonly struct Hex : IEquatable<Hex>
{
    public readonly int Q;
    public readonly int R;

    public Hex(int q, int r) { Q = q; R = r; }

    public static Hex operator +(Hex a, Hex b) => new Hex(a.Q + b.Q, a.R + b.R);
    public static Hex operator *(Hex a, int k) => new Hex(a.Q * k, a.R * k);
    public static bool operator ==(Hex a, Hex b) => a.Q == b.Q && a.R == b.R;
    public static bool operator !=(Hex a, Hex b) => !(a == b);

    public bool Equals(Hex other) => this == other;
    public override bool Equals(object obj) => obj is Hex h && this == h;
    public override int GetHashCode() => unchecked((Q * 397) ^ R);
    public override string ToString() => $"({Q},{R})";

    public static int Distance(Hex a, Hex b)
    {
        int dq = a.Q - b.Q;
        int dr = a.R - b.R;
        return Math.Max(Math.Max(Math.Abs(dq), Math.Abs(dr)), Math.Abs(dq + dr));
    }

    public static readonly Hex[] EdgeDirs =
    {
        new Hex( 1,  0), new Hex( 1, -1), new Hex( 0, -1),
        new Hex(-1,  0), new Hex(-1,  1), new Hex( 0,  1)
    };

    public static readonly Hex[] DiagonalDirs =
    {
        new Hex( 2, -1), new Hex( 1, -2), new Hex(-1, -1),
        new Hex(-2,  1), new Hex(-1,  2), new Hex( 1,  1)
    };

    public static readonly Hex[] KnightOffsets =
    {
        new Hex( 3, -1), new Hex( 3, -2), new Hex( 2, -3), new Hex( 1, -3),
        new Hex(-1, -2), new Hex(-2, -1), new Hex(-3,  1), new Hex(-3,  2),
        new Hex(-2,  3), new Hex(-1,  3), new Hex( 1,  2), new Hex( 2,  1)
    };

    public static readonly Hex[] KingOffsets = Combine(EdgeDirs, DiagonalDirs);

    static Hex[] Combine(Hex[] a, Hex[] b)
    {
        var result = new Hex[a.Length + b.Length];
        a.CopyTo(result, 0);
        b.CopyTo(result, a.Length);
        return result;
    }
}