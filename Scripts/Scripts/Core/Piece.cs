// Piece on the board
public class Piece
{
    public int Id;
    public PieceType Type;    
    public Owner Owner;
    public Hex Pos;

    public int Hp;
    public int MaxHp;
    public int Damage;
    public int Value;           // merged + sum of both costs
    public MovePattern Pattern;

    public bool IsMerged;       // merged pieces can't merge again
    public bool Summoned;       // deployed/merged this turn can't act until owner's next turn

    public bool IsKing => Type == PieceType.King;
    public bool IsAlive => Hp > 0;

    public static Piece Create(int id, PieceType type, Owner owner, Hex pos, bool summoned)
    {
        var s = PieceStats.Get(type);
        return new Piece
        {
            Id = id,
            Type = type,
            Owner = owner,
            Pos = pos,
            Hp = s.Hp,
            MaxHp = s.Hp,
            Damage = s.Damage,
            Value = s.Cost,
            Pattern = s.Pattern,
            IsMerged = false,
            Summoned = summoned
        };
    }

    public Piece Clone() => (Piece)MemberwiseClone();

    public char Symbol
    {
        get
        {
            char c;
            switch (Type)
            {
                case PieceType.Pawn:   c = 'P'; break;
                case PieceType.Knight: c = 'N'; break;
                case PieceType.Bishop: c = 'B'; break;
                case PieceType.Rook:   c = 'R'; break;
                case PieceType.Queen:  c = 'Q'; break;
                default:               c = 'K'; break;
            }
            return Owner == Owner.P1 ? c : char.ToLower(c);
        }
    }
}