# Chess Royale

A turn-based, player-versus-AI strategy game that mixes chess movement with Clash Royale-style elixir, card deployment, and spells, played on a hexagonal board. Built in Unity with C# for CPSC 491 (Fall 2026) at California State University, Fullerton.

- **Play it:** https://danfelix.itch.io/chess-royale
- **Demo video:** https://youtu.be/ksMP2CuRyvw
- **Source:** https://github.com/danfelix97/ChessRoyale


## Table of contents

- [About the game](#about-the-game)
- [How to play](#how-to-play)
- [Features](#features)
- [The AI](#the-ai)
- [Getting started](#getting-started)
- [Project structure](#project-structure)
- [Match data and logs](#match-data-and-logs)
- [Testing the AI (Bot Arena)](#testing-the-ai-bot-arena)
- [Tech stack and credits](#tech-stack-and-credits)
- [Future work](#future-work)
- [Team](#team)

## About the game

Chess can feel intimidating to new players. Chess Royale keeps the familiar pieces and movement, but adds an elixir resource, cards that drop pieces onto the board, piece health, and spells, so a match is short (about 5 minutes) and every turn has a clear choice. A shrinking turn timer keeps the pace up.

## How to play

**Goal:** reduce the enemy King's HP to 0. If the round limit is reached first, the King with more HP wins. If those are tied, the side with more total piece value wins, otherwise the match is a draw.

**Each turn you take exactly one action:**

1. **Deploy** a card from your hand onto an empty cell in your home zone (the 2 rows nearest your King's start).
2. **Move** one piece.
3. **Attack** with one piece. The target loses HP equal to your piece's damage, and your piece stays where it is.
4. **Merge** two of your own touching pieces into one that moves like both.
5. **Cast a spell** (Zap or Heal).
6. **Pass** (only happens automatically when the turn timer runs out or you have no legal action).

**Elixir:** you start with 5, gain 1 at the start of each turn (max 10), and gain 1 for each enemy piece you defeat. Cards, merging, and spells cost elixir.

**The turn meter:** each turn has a timer that starts at 15 seconds and shrinks by 1 second every 3 rounds, down to a floor of 5 seconds. If it runs out, your turn is skipped and you lose 1 elixir. The timer can be turned off in Settings.

**Pieces**

| Piece | Cost | HP | Damage | Movement |
|---|---|---|---|---|
| Pawn | 1 | 2 | 1 | 1 step to either forward neighbor |
| Knight | 3 | 3 | 2 | Jumps to any of 12 cells, ignoring pieces in between |
| Bishop | 3 | 3 | 2 | Slides along the 6 diagonal directions |
| Rook | 5 | 5 | 3 | Slides along the 6 edge directions |
| Queen | 8 | 6 | 4 | Rook plus Bishop |
| King | n/a | 8 | 1 | 1 step in any of the 12 directions |

Sliders stop at the first piece in their path and cannot jump. A piece that is deployed or merged cannot act until its owner's next turn. Your hand has 4 cards drawn from a fixed 8-card cycling deck, and the next card is always shown.

**Spells** are buttons next to your hand, not cards. Each has an elixir cost and a cooldown counted in your own turns.

| Spell | Cost | Cooldown | Effect |
|---|---|---|---|
| Zap | 2 | 3 turns | Deal 2 damage to an enemy piece within range of one of your pieces |
| Heal | 2 | 4 turns | Restore 3 HP to any damaged piece of yours |

**Merging** costs 1 elixir. Both pieces must be yours, not Kings, not already merged, and adjacent. The result has both movement patterns, the combined HP (capped at 8), and the higher damage. A merged piece cannot be merged again.

The in-game **How to Play** screen has a shorter version of these rules.

## Features

- Hexagonal board with 61 cells (5 cells per side)
- Play against the AI, or play a two-player match on the same computer
- Four bot difficulties: Easy, Medium, Hard, and Adaptive
- Selectable match length (rounds per player)
- Elixir, card hand with next-card preview, and spell buttons with cooldowns
- Piece health and merging
- Shrinking turn timer (optional)
- Highlights for valid moves, attack targets, and threatened pieces
- Main menu with How to Play, Settings (volume, turn timer, fullscreen, bot difficulty), and Match History
- Pause menu with Resume, Restart, Settings, Return to Main Menu, and Quit (press Esc)
- Every match saved to CSV for review and AI evaluation

## The AI

The opponent is a hybrid of classic game-search techniques:

- **Minimax with alpha-beta pruning** to look ahead and prune branches that cannot change the result
- **Iterative deepening** with a per-move time limit
- **Move ordering** so the strongest candidates are searched first and pruning cuts more
- **Heuristic evaluation H(s)** with adjustable weights, scoring material and health, King safety and damage potential, elixir difference, board control, and spells ready to cast
- **Opponent model** that watches the player's actions and labels their style as aggressive, defensive, or balanced, which shifts how the bot plays
- **Adaptive difficulty** that raises the bot's level after a player win and lowers it after a loss
- Search runs on a background thread so the Unity main thread stays responsive

| Level | Search depth | Time limit per move | Random move chance |
|---|---|---|---|
| Easy | 1 | 300 ms | 35% |
| Medium | 2 | 800 ms | 10% |
| Hard | up to 6 | 1500 ms | 0% |
| Adaptive | starts at Medium, moves up or down after each match | | |

## Getting started

### Play the build

Download the latest build from the itch.io page above, unzip it, and run the executable.

### Run from source

**Requirements**

- Unity **[add your Unity version here]**
- TextMeshPro (included with Unity)
- A code editor such as Visual Studio Code

**Steps**

1. Clone the repository:
   ```bash
   git clone https://github.com/danfelix97/ChessRoyale.git
   ```
2. Open the project folder in Unity Hub (Add, then select the cloned folder) using the Unity version above.
3. Open the `MainMenu` scene.
4. Check File, then Build Settings, and make sure both scenes are listed: `MainMenu` and the game scene (`SampleScene`). The menu loads the game scene by name.
5. Press Play.

## Project structure

```
Scripts/
  AI/
    Evaluator.cs        Heuristic evaluation H(s) and weights
    MinimaxAI.cs        Minimax, alpha-beta, iterative deepening, move ordering, difficulty config
    OpponentModel.cs    Player style model (aggressive / defensive / balanced)
    RandomBot.cs        Baseline bot that plays a random legal move
  Core/
    Board.cs            Board shape, home zones, King starts, pawn directions
    Gamestate.cs        Players, hand and queue, elixir, cooldowns, pieces, state cloning
    Hex.cs              Axial hex coordinates and distance
    Move.cs             Move types (deploy, move, attack, merge, zap, heal, pass)
    Piece.cs            Piece data and merging
    Piecetype.cs        Piece stats and all gameplay constants (GameConfig)
    Rules.cs            Legal move generation, applying moves, turn flow, win conditions
  Data/
    MatchRecorder.cs    Writes matches.csv and moves.csv
  View/
    GameController.cs   Match flow, input, bot turns, UI
    HexBoardView.cs     Draws the board and pieces
    MainMenu.cs         Menu panels, match length choice, mode selection
    SettingsMenu.cs     Volume, timer, fullscreen, difficulty (saved with PlayerPrefs)
    PauseMenu.cs        Pause, resume, restart, return to menu
    MatchHIstory.cs     Reads matches.csv for statistics
    HistoryScreen.cs    Match history screen
    BotArena.cs         Bot-versus-bot test screen
    ArenaRunner.cs      Runs batches of AI games
```

**Design note:** everything in `Core/` and `AI/` is plain C# with no Unity dependencies, so the game rules and search can be tested and run on a background thread. The `View/` scripts are the only ones that touch the Unity engine.

## Match data and logs

Each match is saved to two CSV files in `Application.persistentDataPath/Logs`:

- `matches.csv`: one row per match (mode, bot level, result, rounds, King HP, action counts, average search depth, nodes, and time)
- `moves.csv`: one row per move (action, elixir, King HP, bot search stats, and the opponent model's beliefs)

On Windows this is `C:\Users\<user>\AppData\LocalLow\<CompanyName>\<ProductName>\Logs`. The in-game Match History screen reads `matches.csv`.

## Testing the AI (Bot Arena)

The Bot Arena runs the AI against a baseline bot with no human input, alternating sides, and reports wins, average rounds, King HP margin, search depth, nodes, and milliseconds per move.

1. Add the `BotArena` component to an object in a scene.
2. Choose the AI level, opponent, number of games, time limit per move, and seed in the Inspector.
3. Press Play, then use the on-screen controls to start the run.

Results from the project report (50 games per level against the random bot):

| Level | AI wins | Avg rounds | Avg depth | Avg ms per move |
|---|---|---|---|---|
| Easy | 50 of 50 | 14.1 | 0.7 | 0 |
| Medium | 50 of 50 | 11.4 | 1.7 | 2 |
| Hard | 50 of 50 | 9.0 | 3.6 | 134 |

## Tech stack and credits

- **Engine and language:** Unity, C#
- **Version control:** GitHub and Unity Version Control
- **Editor:** Visual Studio Code
- **Art:** Adobe Illustrator (pieces, cards, buttons, elixir container)
- **Audio:** Adobe Audition
- **Distribution:** itch.io
- **Hex tile sprites:** [add source here]
- **References:** Madake et al. (Minimax chess engine), Kavanagh et al. (chained strategy generation), Fernandez and Salmeron (BayesChess), Wang (AI in game development), Lovstedt (chess in game design). Full citations are in the project report.

## Future work

- Refine piece power and range
- Online multiplayer
- New spells, such as area damage or a stationary blocker
- New pieces
- A deck builder so players can choose their own deck
- Border art for fullscreen play

## Team

CPSC 491 Undergraduate Seminar in Computer Science, Fall 2026. Faculty advisor: Professor Rong Jin.

- Brittany Chavez Avila
- Daniel Felix
- Gabriel Berber
- Robbie Robertson
