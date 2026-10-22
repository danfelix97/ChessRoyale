using System.Collections.Generic;
using UnityEngine;

// Runs a match: owns the GameState, draws pieces, turns clicks into Moves, and
// draws a simple on-screen UI (IMGUI, no Canvas setup needed).
// Put this on the same GameObject as HexBoardView (e.g. "GameManager").
// All rules come from Rules.cs; this script never decides legality itself.
[RequireComponent(typeof(HexBoardView))]
public class GameController : MonoBehaviour
{
    [Header("Options")]
    [SerializeField] bool useMeter = true;               // turn timer from the rules
    [SerializeField] bool player2IsRandomBot = false;    // tick to play against the random bot
    [SerializeField] float botDelay = 0.6f;              // seconds before the bot moves

    // ---------- State ----------

    HexBoardView board;
    Camera cam;
    GameState state;
    readonly List<Move> legal = new List<Move>();
    readonly HashSet<Move> legalSet = new HashSet<Move>();
    readonly List<string> moveLog = new List<string>();   // one line per move, for later AI learning
    readonly System.Random rng = new System.Random();

    public IReadOnlyList<string> MoveLog => moveLog;

    enum Mode { None, Piece, Deploy, Zap, Heal, MergeFirst, MergeSecond }
    Mode mode = Mode.None;
    int selectedPieceId = -1;     // Piece mode, or the first piece in MergeSecond
    int selectedHandIndex = -1;   // Deploy mode
    int inspectId = -1;           // piece shown in the info box

    float turnDeadline;
    float botActAt;
    string lastAction = "";

    // ---------- Piece drawing ----------

    readonly Dictionary<int, SpriteRenderer> pieceViews = new Dictionary<int, SpriteRenderer>();
    Sprite circleSprite;

    static readonly Color P1Color = new Color(0.22f, 0.43f, 0.90f);
    static readonly Color P2Color = new Color(0.86f, 0.28f, 0.28f);

    static readonly Color SelectedColor = new Color(1f, 0.92f, 0.3f);
    static readonly Color MoveColor = new Color(0.68f, 0.90f, 0.68f);
    static readonly Color AttackColor = new Color(0.98f, 0.58f, 0.58f);
    static readonly Color MergeColor = new Color(0.80f, 0.70f, 0.95f);
    static readonly Color HealColor = new Color(0.55f, 0.95f, 0.78f);

    // ---------- UI layout (in virtual units; scaled with screen height) ----------

    const float TopBarH = 64f;
    const float BottomBarH = 118f;
    const float RightPanelW = 240f;

    static readonly Color BarColor = new Color(0.10f, 0.12f, 0.18f);
    static readonly Color PanelColor = new Color(0.14f, 0.16f, 0.23f);
    static readonly Color ElixirColor = new Color(0.78f, 0.32f, 0.92f);
    static readonly Color EmptySegColor = new Color(0.28f, 0.30f, 0.38f);

    GUIStyle labelStyle, rightStyle, titleStyle, smallStyle, wrapStyle, pieceStyle;

    float UiScale => Mathf.Clamp(Screen.height / 720f, 0.8f, 2.5f);

    // ======================================================================
    // Lifecycle
    // ======================================================================

    void Start()
    {
        board = GetComponent<HexBoardView>();
        cam = Camera.main;
        circleSprite = MakeCircleSprite();
        board.OnCellClicked += HandleCellClicked;
        FitCameraRect();
        StartNewMatch();
    }

    void OnDestroy()
    {
        if (board != null) board.OnCellClicked -= HandleCellClicked;
    }

    void StartNewMatch()
    {
        state = Rules.NewMatch();
        moveLog.Clear();
        lastAction = "";
        inspectId = -1;
        AfterStateChange();
    }

    void Update()
    {
        FitCameraRect();
        if (Rules.GetOutcome(state) != Outcome.Ongoing) return;

        if (IsBotTurn())
        {
            if (Time.time >= botActAt) Play(RandomBot.Choose(state, rng));
            return;
        }

        if (useMeter && Time.time >= turnDeadline) Play(Move.Timeout());
    }

    // Shrinks the camera's viewport so the board sits between the UI bars.
    void FitCameraRect()
    {
        float s = UiScale;
        float w = Screen.width;
        float h = Screen.height;
        var r = new Rect(
            0f,
            BottomBarH * s / h,
            Mathf.Max(0.2f, (w - RightPanelW * s) / w),
            Mathf.Max(0.2f, (h - (TopBarH + BottomBarH) * s) / h));
        if (cam.rect != r) cam.rect = r;
    }

    bool IsBotTurn() =>
        player2IsRandomBot && state.Current == Owner.P2 && Rules.GetOutcome(state) == Outcome.Ongoing;

    // ======================================================================
    // Playing moves
    // ======================================================================

    void Play(Move m)
    {
        string who = PlayerName(state.Current);
        lastAction = $"{who} {Describe(m)}";
        moveLog.Add($"{who}\tturn {state.Me.TurnsTaken + 1}\t{m}");
        Debug.Log(lastAction);

        Rules.ApplyInPlace(state, m);
        AfterStateChange();
    }

    // Called after every move: refresh legal moves, pieces, timers.
    void AfterStateChange()
    {
        Rules.GetLegalMoves(state, legal);
        legalSet.Clear();
        for (int i = 0; i < legal.Count; i++) legalSet.Add(legal[i]);

        ClearSelection();
        SyncPieces();

        turnDeadline = Time.time + Rules.MeterSeconds(state);
        botActAt = Time.time + botDelay;
    }

    string Describe(Move m)
    {
        switch (m.Kind)
        {
            case MoveKind.Deploy: return $"deployed a {state.Me.Hand[m.HandIndex]}";
            case MoveKind.Step: return $"moved {PieceName(m.PieceId)}";
            case MoveKind.Attack:
            {
                Piece a = FindPiece(m.PieceId);
                return a == null ? "attacked" : $"{PieceName(m.PieceId)} hit {PieceName(m.TargetId)} for {a.Damage}";
            }
            case MoveKind.Merge: return $"merged {PieceName(m.PieceId)} + {PieceName(m.TargetId)}";
            case MoveKind.Zap: return $"zapped {PieceName(m.TargetId)} for {GameConfig.ZapDamage}";
            case MoveKind.Heal: return $"healed {PieceName(m.TargetId)}";
            case MoveKind.Timeout: return "ran out of time (-1 elixir)";
            default: return "passed";
        }
    }

    string PieceName(int id)
    {
        Piece p = FindPiece(id);
        return p == null ? "piece" : p.Type + (p.IsMerged ? "+" : "");
    }

    Piece FindPiece(int id)
    {
        for (int i = 0; i < state.Pieces.Count; i++)
            if (state.Pieces[i].Id == id) return state.Pieces[i];
        return null;
    }

    static string PlayerName(Owner o) => o == Owner.P1 ? "Player 1" : "Player 2";

    // ======================================================================
    // Click handling
    // ======================================================================

    void HandleCellClicked(Hex cell)
    {
        if (Rules.GetOutcome(state) != Outcome.Ongoing || IsBotTurn()) return;

        Piece clicked = state.PieceAt(cell);
        inspectId = clicked != null ? clicked.Id : -1;

        switch (mode)
        {
            case Mode.Deploy:
                if (legalSet.Contains(Move.Deploy(selectedHandIndex, cell))) { Play(Move.Deploy(selectedHandIndex, cell)); return; }
                break;

            case Mode.Zap:
                if (clicked != null && legalSet.Contains(Move.Zap(clicked.Id))) { Play(Move.Zap(clicked.Id)); return; }
                break;

            case Mode.Heal:
                if (clicked != null && legalSet.Contains(Move.Heal(clicked.Id))) { Play(Move.Heal(clicked.Id)); return; }
                break;

            case Mode.MergeFirst:
                if (clicked != null && HasMergeAsFirst(clicked.Id))
                {
                    mode = Mode.MergeSecond;
                    selectedPieceId = clicked.Id;
                    RefreshHighlights();
                    return;
                }
                break;

            case Mode.MergeSecond:
                if (clicked != null && legalSet.Contains(Move.Merge(selectedPieceId, clicked.Id)))
                {
                    Play(Move.Merge(selectedPieceId, clicked.Id));
                    return;
                }
                if (clicked != null && HasMergeAsFirst(clicked.Id))
                {
                    selectedPieceId = clicked.Id;
                    RefreshHighlights();
                    return;
                }
                break;

            case Mode.Piece:
                if (legalSet.Contains(Move.Step(selectedPieceId, cell))) { Play(Move.Step(selectedPieceId, cell)); return; }
                if (clicked != null && legalSet.Contains(Move.Attack(selectedPieceId, clicked.Id, cell)))
                {
                    Play(Move.Attack(selectedPieceId, clicked.Id, cell));
                    return;
                }
                break;
        }

        // Otherwise: select one of my pieces that can act, or clear the selection.
        if (clicked != null && clicked.Owner == state.Current && !clicked.Summoned)
        {
            mode = Mode.Piece;
            selectedPieceId = clicked.Id;
            selectedHandIndex = -1;
            RefreshHighlights();
        }
        else
        {
            ClearSelection();
        }
    }

    bool HasMergeAsFirst(int pieceId)
    {
        for (int i = 0; i < legal.Count; i++)
            if (legal[i].Kind == MoveKind.Merge && legal[i].PieceId == pieceId) return true;
        return false;
    }

    bool HasLegal(MoveKind kind)
    {
        for (int i = 0; i < legal.Count; i++)
            if (legal[i].Kind == kind) return true;
        return false;
    }

    // ---------- Buttons ----------

    void OnCardPressed(int handIndex)
    {
        if (mode == Mode.Deploy && selectedHandIndex == handIndex) { ClearSelection(); return; }
        ClearSelection();
        mode = Mode.Deploy;
        selectedHandIndex = handIndex;
        RefreshHighlights();
    }

    void ToggleMode(Mode m)
    {
        if (mode == m) { ClearSelection(); return; }
        ClearSelection();
        mode = m;
        RefreshHighlights();
    }

    // ---------- Selection and highlights ----------

    void ClearSelection()
    {
        mode = Mode.None;
        selectedPieceId = -1;
        selectedHandIndex = -1;
        board.ClearOverlays();
    }

    void RefreshHighlights()
    {
        board.ClearOverlays();

        switch (mode)
        {
            case Mode.Piece:
            {
                Piece p = FindPiece(selectedPieceId);
                if (p == null) break;
                board.SetOverlay(p.Pos, SelectedColor);
                for (int i = 0; i < legal.Count; i++)
                {
                    Move m = legal[i];
                    if (m.PieceId != selectedPieceId) continue;
                    if (m.Kind == MoveKind.Step) board.SetOverlay(m.To, MoveColor);
                    else if (m.Kind == MoveKind.Attack) board.SetOverlay(m.To, AttackColor);
                }
                break;
            }
            case Mode.Deploy:
                for (int i = 0; i < legal.Count; i++)
                    if (legal[i].Kind == MoveKind.Deploy && legal[i].HandIndex == selectedHandIndex)
                        board.SetOverlay(legal[i].To, MoveColor);
                break;

            case Mode.Zap:
                HighlightTargets(MoveKind.Zap, AttackColor);
                break;

            case Mode.Heal:
                HighlightTargets(MoveKind.Heal, HealColor);
                break;

            case Mode.MergeFirst:
                for (int i = 0; i < legal.Count; i++)
                {
                    if (legal[i].Kind != MoveKind.Merge) continue;
                    Piece p = FindPiece(legal[i].PieceId);
                    if (p != null) board.SetOverlay(p.Pos, MergeColor);
                }
                break;

            case Mode.MergeSecond:
            {
                Piece first = FindPiece(selectedPieceId);
                if (first != null) board.SetOverlay(first.Pos, SelectedColor);
                for (int i = 0; i < legal.Count; i++)
                {
                    if (legal[i].Kind != MoveKind.Merge || legal[i].PieceId != selectedPieceId) continue;
                    Piece partner = FindPiece(legal[i].TargetId);
                    if (partner != null) board.SetOverlay(partner.Pos, MergeColor);
                }
                break;
            }
        }
    }

    void HighlightTargets(MoveKind kind, Color color)
    {
        for (int i = 0; i < legal.Count; i++)
        {
            if (legal[i].Kind != kind) continue;
            Piece target = FindPiece(legal[i].TargetId);
            if (target != null) board.SetOverlay(target.Pos, color);
        }
    }

    // ======================================================================
    // Piece sprites (placeholder circles; swap in real art later)
    // ======================================================================

    static Sprite MakeCircleSprite()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float radius = n / 2f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(radius - dist);   // 1px soft edge
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);   // 1 unit wide
    }

    // Make the sprites on screen match the GameState: create, move, recolor, remove.
    void SyncPieces()
    {
        var alive = new HashSet<int>();

        for (int i = 0; i < state.Pieces.Count; i++)
        {
            Piece p = state.Pieces[i];
            alive.Add(p.Id);

            if (!pieceViews.TryGetValue(p.Id, out SpriteRenderer sr))
            {
                var go = new GameObject($"Piece {p.Id} {p.Type}");
                go.transform.SetParent(transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = circleSprite;
                sr.sortingOrder = 2;
                pieceViews[p.Id] = sr;
            }

            float hexWidth = board.HexSize * Mathf.Sqrt(3f);
            sr.transform.position = board.HexToWorld(p.Pos);
            sr.transform.localScale = Vector3.one * hexWidth * (p.IsMerged ? 0.95f : 0.80f);

            Color c = p.Owner == Owner.P1 ? P1Color : P2Color;
            if (p.Summoned) c.a = 0.55f;   // can't act until its owner's next turn
            sr.color = c;
        }

        var dead = new List<int>();
        foreach (var kv in pieceViews)
            if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
        for (int i = 0; i < dead.Count; i++)
        {
            Destroy(pieceViews[dead[i]].gameObject);
            pieceViews.Remove(dead[i]);
        }
    }

    // ======================================================================
    // UI (IMGUI)
    // ======================================================================

    void EnsureStyles()
    {
        if (labelStyle != null) return;

        labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false };
        labelStyle.normal.textColor = Color.white;

        rightStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight };

        titleStyle = new GUIStyle(labelStyle) { fontSize = 17, fontStyle = FontStyle.Bold };

        smallStyle = new GUIStyle(labelStyle) { fontSize = 12 };

        wrapStyle = new GUIStyle(labelStyle) { fontSize = 12, wordWrap = true };

        pieceStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            wordWrap = false,
            clipping = TextClipping.Overflow
        };
    }

    static void DrawRect(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    void OnGUI()
    {
        if (state == null || board == null) return;
        EnsureStyles();

        float s = UiScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s;
        float H = Screen.height / s;

        DrawPieceLabels(s);
        DrawTopBar(W);
        DrawRightPanel(W, H);
        DrawHandBar(W, H);

        Outcome outcome = Rules.GetOutcome(state);
        if (outcome != Outcome.Ongoing) DrawGameOver(W, H, outcome);
    }

    // Letters and HP drawn over each piece circle.
    void DrawPieceLabels(float s)
    {
        Vector3 a = cam.WorldToScreenPoint(board.HexToWorld(new Hex(0, 0)));
        Vector3 b = cam.WorldToScreenPoint(board.HexToWorld(new Hex(1, 0)));
        float cellPx = Vector3.Distance(a, b) / s;
        int bigFont = Mathf.Max(8, Mathf.RoundToInt(cellPx * 0.42f));
        int smallFont = Mathf.Max(7, Mathf.RoundToInt(cellPx * 0.22f));

        for (int i = 0; i < state.Pieces.Count; i++)
        {
            Piece p = state.Pieces[i];
            Vector3 sp = cam.WorldToScreenPoint(board.HexToWorld(p.Pos));
            float gx = sp.x / s;
            float gy = (Screen.height - sp.y) / s;

            string letter = char.ToUpper(p.Symbol).ToString() + (p.IsMerged ? "+" : "");
            pieceStyle.fontSize = bigFont;
            ShadowLabel(new Rect(gx - cellPx / 2f, gy - cellPx * 0.42f, cellPx, cellPx * 0.6f), letter);

            pieceStyle.fontSize = smallFont;
            ShadowLabel(new Rect(gx - cellPx / 2f, gy + cellPx * 0.04f, cellPx, cellPx * 0.3f), $"{p.Hp}/{p.MaxHp}");
        }
    }

    void ShadowLabel(Rect r, string text)
    {
        pieceStyle.normal.textColor = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, pieceStyle);
        pieceStyle.normal.textColor = Color.white;
        GUI.Label(r, text, pieceStyle);
    }

    string PlayerLine(Owner o)
    {
        PlayerState p = state.Player(o);
        string marker = state.Current == o ? ">> " : "     ";
        string name = o == Owner.P1 ? "P1 blue" : "P2 red";
        string hand = "";
        for (int i = 0; i < p.Hand.Count; i++) hand += Initial(p.Hand[i]) + " ";
        string zap = p.ZapCooldown > 0 ? p.ZapCooldown + "t" : "ready";
        string heal = p.HealCooldown > 0 ? p.HealCooldown + "t" : "ready";
        return $"{marker}{name}   Elixir {p.Elixir}   Zap {zap}  Heal {heal}   Hand: {hand.Trim()}   Next: {Initial(p.Queue[0])}";
    }

    static string Initial(PieceType t)
    {
        switch (t)
        {
            case PieceType.Pawn: return "P";
            case PieceType.Knight: return "N";
            case PieceType.Bishop: return "B";
            case PieceType.Rook: return "R";
            case PieceType.Queen: return "Q";
            default: return "K";
        }
    }

    void DrawTopBar(float W)
    {
        DrawRect(new Rect(0, 0, W, TopBarH), BarColor);
        GUI.Label(new Rect(10, 6, W - 130, 26), PlayerLine(Owner.P2), labelStyle);
        GUI.Label(new Rect(10, 34, W - 130, 26), PlayerLine(Owner.P1), labelStyle);

        int round = state.Me.TurnsTaken + 1;
        if (round > GameConfig.MaxTurnsPerPlayer) round = GameConfig.MaxTurnsPerPlayer;
        GUI.Label(new Rect(W - 130, 6, 120, 26), $"Round {round} of {GameConfig.MaxTurnsPerPlayer}", rightStyle);
    }

    bool ActionButton(Rect r, string label, bool enabled, bool highlighted)
    {
        bool oldEnabled = GUI.enabled;
        Color oldBg = GUI.backgroundColor;
        GUI.enabled = enabled;
        if (highlighted) GUI.backgroundColor = SelectedColor;
        bool pressed = GUI.Button(r, label);
        GUI.backgroundColor = oldBg;
        GUI.enabled = oldEnabled;
        return pressed;
    }

    void DrawRightPanel(float W, float H)
    {
        var area = new Rect(W - RightPanelW, TopBarH, RightPanelW, H - TopBarH - BottomBarH);
        DrawRect(area, PanelColor);

        float x = area.x + 10f;
        float y = area.y + 8f;
        float w = area.width - 20f;
        bool ongoing = Rules.GetOutcome(state) == Outcome.Ongoing;
        bool humanTurn = ongoing && !IsBotTurn();
        PlayerState me = state.Me;

        GUI.Label(new Rect(x, y, w, 26), $"{PlayerName(state.Current)}'s turn", titleStyle);
        y += 28f;

        // Turn meter
        if (useMeter && humanTurn)
        {
            float total = Rules.MeterSeconds(state);
            float left = Mathf.Clamp(turnDeadline - Time.time, 0f, total);
            DrawRect(new Rect(x, y + 3f, w, 10f), EmptySegColor);
            DrawRect(new Rect(x, y + 3f, w * (left / total), 10f), left < 4f ? AttackColor : SelectedColor);
            GUI.Label(new Rect(x, y + 12f, w, 20), $"Meter: {Mathf.CeilToInt(left)}s", smallStyle);
        }
        else if (IsBotTurn())
        {
            GUI.Label(new Rect(x, y + 4f, w, 20), "Bot is thinking...", smallStyle);
        }
        y += 38f;

        string zapLabel = $"Zap  ({GameConfig.ZapCost} elixir)   " + (me.ZapCooldown > 0 ? me.ZapCooldown + " turns" : "ready");
        string healLabel = $"Heal  ({GameConfig.HealCost} elixir)   " + (me.HealCooldown > 0 ? me.HealCooldown + " turns" : "ready");

        if (ActionButton(new Rect(x, y, w, 30), zapLabel, humanTurn && HasLegal(MoveKind.Zap), mode == Mode.Zap)) ToggleMode(Mode.Zap);
        y += 34f;
        if (ActionButton(new Rect(x, y, w, 30), healLabel, humanTurn && HasLegal(MoveKind.Heal), mode == Mode.Heal)) ToggleMode(Mode.Heal);
        y += 34f;
        bool mergeActive = mode == Mode.MergeFirst || mode == Mode.MergeSecond;
        if (ActionButton(new Rect(x, y, w, 30), $"Merge  ({GameConfig.MergeCost} elixir)", humanTurn && HasLegal(MoveKind.Merge), mergeActive))
            ToggleMode(Mode.MergeFirst);
        y += 34f;
        if (ActionButton(new Rect(x, y, w, 30), "Pass (only if no other move)", humanTurn && HasLegal(MoveKind.Pass), false))
            Play(Move.Pass());
        y += 40f;

        // Info about the last clicked piece
        Piece info = FindPiece(inspectId);
        if (info != null)
        {
            string text = $"{PlayerName(info.Owner)} {info.Type}{(info.IsMerged ? " (merged)" : "")}\n" +
                          $"HP {info.Hp}/{info.MaxHp}    Damage {info.Damage}\n" +
                          $"Moves: {info.Pattern}";
            if (info.Summoned) text += "\nJust arrived: can't act yet";
            GUI.Label(new Rect(x, y, w, 80), text, wrapStyle);
            y += 84f;
        }

        // Hint + last action
        string hint;
        switch (mode)
        {
            case Mode.Piece: hint = "Green = move, red = attack. Click one."; break;
            case Mode.Deploy: hint = "Click a green cell in your home zone."; break;
            case Mode.Zap: hint = "Click a red enemy piece to zap it."; break;
            case Mode.Heal: hint = "Click a green friendly piece to heal it."; break;
            case Mode.MergeFirst: hint = "Click the piece that will remain."; break;
            case Mode.MergeSecond: hint = "Click the adjacent piece to absorb."; break;
            default: hint = "Click a piece of yours, or pick a card."; break;
        }
        float remaining = area.yMax - y - 6f;
        if (remaining > 20f)
            GUI.Label(new Rect(x, y, w, remaining), hint + (lastAction.Length > 0 ? "\n\nLast: " + lastAction : ""), wrapStyle);
    }

    void DrawHandBar(float W, float H)
    {
        var area = new Rect(0, H - BottomBarH, W, BottomBarH);
        DrawRect(area, BarColor);

        PlayerState me = state.Me;
        bool ongoing = Rules.GetOutcome(state) == Outcome.Ongoing;
        bool humanTurn = ongoing && !IsBotTurn();

        // Elixir segments
        float y0 = area.y + 8f;
        GUI.Label(new Rect(10, y0 - 3f, 70, 22), "Elixir", smallStyle);
        const float segW = 22f;
        for (int i = 0; i < GameConfig.ElixirCap; i++)
            DrawRect(new Rect(62f + i * (segW + 3f), y0 + 2f, segW, 12f), i < me.Elixir ? ElixirColor : EmptySegColor);
        GUI.Label(new Rect(62f + GameConfig.ElixirCap * (segW + 3f) + 6f, y0 - 3f, 60, 22), me.Elixir.ToString(), smallStyle);

        // Hand cards
        float cardW = Mathf.Min(140f, (W - 48f) / 4.8f);
        float y1 = area.y + 34f;
        float cardH = BottomBarH - 42f;
        for (int i = 0; i < me.Hand.Count; i++)
        {
            PieceType card = me.Hand[i];
            int cost = PieceStats.Get(card).Cost;
            var r = new Rect(10f + i * (cardW + 8f), y1, cardW, cardH);
            bool affordable = cost <= me.Elixir;
            bool selected = mode == Mode.Deploy && selectedHandIndex == i;
            if (ActionButton(r, $"{card}\n{cost} elixir", humanTurn && affordable, selected)) OnCardPressed(i);
        }

        var next = new Rect(10f + me.Hand.Count * (cardW + 8f) + 6f, y1, cardW * 0.8f, cardH);
        GUI.Box(next, $"Next\n{me.Queue[0]}");
    }

    void DrawGameOver(float W, float H, Outcome outcome)
    {
        float cx = (W - RightPanelW) / 2f;
        float cy = TopBarH + (H - TopBarH - BottomBarH) / 2f;
        var box = new Rect(cx - 170f, cy - 70f, 340f, 140f);
        DrawRect(new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f), Color.black);
        DrawRect(box, PanelColor);

        string headline;
        if (outcome == Outcome.P1Wins) headline = "Player 1 (blue) wins!";
        else if (outcome == Outcome.P2Wins) headline = "Player 2 (red) wins!";
        else headline = "Draw";

        bool kingDown = state.KingOf(Owner.P1) == null || state.KingOf(Owner.P2) == null;
        string reason = kingDown ? "King destroyed" : "Turn limit reached";

        GUI.Label(new Rect(box.x + 15f, box.y + 12f, box.width - 30f, 30f), headline, titleStyle);
        GUI.Label(new Rect(box.x + 15f, box.y + 44f, box.width - 30f, 24f), reason, smallStyle);
        if (GUI.Button(new Rect(box.x + 15f, box.y + 86f, box.width - 30f, 36f), "Play again"))
            StartNewMatch();
    }
}