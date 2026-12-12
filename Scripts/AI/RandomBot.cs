using System;

// random AI bot
public static class RandomBot
{
    public static Move Choose(GameState s, Random rng) // state of current game, choose a move
    {
        var moves = Rules.GetLegalMoves(s); // chooses only legal moves
        return moves[rng.Next(moves.Count)]; // return with that move
    }
}