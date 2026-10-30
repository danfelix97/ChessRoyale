using System.Collections;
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

    [Header("Animations")]
    [SerializeField] bool playAnimations = true;         // lunge, hit flash, damage numbers
    [SerializeField, Range(0.05f, 0.4f)] float lungeOut = 0.12f;   // seconds to strike
    [SerializeField, Range(0.05f, 0.4f)] float lungeBack = 0.14f;  // seconds to return
    [SerializeField, Range(0.1f, 1.5f)] float lungeReach = 0.5f;   // fraction of the way to the target
    [SerializeField, Range(0f, 0.3f)] float shakeSize = 0.08f;     // hit shake, in hex widths
    [SerializeField] Color hitFlash = new Color(1f, 0.25f, 0.25f);
    [SerializeField] Color damageColor = new Color(1f, 0.35f, 0.3f);
    [SerializeField] Color healColor = new Color(0.4f, 1f, 0.5f);

    [Header("Effect sprite sheets (optional, played on top of the code animation)")]
    [SerializeField] EffectSheet attackEffect;           // slash on the target of an Attack
    [SerializeField] EffectSheet zapEffect;              // burst on the target of a Zap
    [SerializeField] EffectSheet healEffect;             // sparkle on a healed piece
    [SerializeField] EffectSheet deathEffect;            // puff when a piece is destroyed

    [Header("Piece art (leave a slot empty to use the placeholder circle)")]
    [SerializeField] PieceSpriteSet player1Sprites;      // Player 1, bottom of the board (White)
    [SerializeField] PieceSpriteSet player2Sprites;      // Player 2, top of the board (Black)
    [SerializeField, Range(0.5f, 1.1f)] float pieceFill = 0.85f;   // how much of its hex a piece covers
    [SerializeField] bool showHpText = true;             // "3/5" under each piece

    [Header("Piece frames (optional, drawn behind each piece)")]
    [SerializeField] Sprite player1Frame;                // frame behind Player 1's pieces
    [SerializeField] Sprite player2Frame;                // frame behind Player 2's pieces
    [Tooltip("Frame size as a fraction of the hex's width. About 0.72 keeps a square frame's " +
             "corners inside the hex; raise it to let frames overlap neighboring hexes.")]
    [SerializeField, Range(0.4f, 1.2f)] float frameFill = 0.72f;

    [Header("Player / enemy corner panels (optional)")]
    [SerializeField] Sprite player1Panel;                // bottom-left corner of the board view (you)
    [SerializeField] Sprite player2Panel;                // top-right corner of the board view (enemy)
    [Tooltip("Panel size as a fraction of the board view's height. Panels shrink automatically " +
             "if they would cover board cells.")]
    [SerializeField, Range(0.1f, 0.4f)] float panelSize = 0.26f;

    [Header("Health bars (optional, replace the HP numbers)")]
    [Tooltip("Bar sprites ordered FULL first and EMPTY last, for example 5 sprites: full, 3/4, 1/2, " +
             "1/4, empty. Tip: select all the files of one set in the Project window and drag them " +
             "onto this field's name. While bars are assigned, the HP numbers are hidden.")]
    [SerializeField] Sprite[] hpBarSteps;
    [Tooltip("Bar width as a fraction of the hex's width.")]
    [SerializeField, Range(0.3f, 1.2f)] float hpBarWidth = 0.62f;
    [Tooltip("How far below a piece's center the bar sits, in hex widths.")]
    [SerializeField, Range(0f, 0.6f)] float hpBarDrop = 0.40f;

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
    readonly Dictionary<int, SpriteRenderer> frameViews = new Dictionary<int, SpriteRenderer>();

    // Corner panels (player / enemy name plates)
    SpriteRenderer panel1View, panel2View;
    Vector3 panel1Center, panel2Center;
    float panelSide;

    // Health bars (one per piece, plus one per King in the corner panels)
    readonly Dictionary<int, SpriteRenderer> hpBarViews = new Dictionary<int, SpriteRenderer>();
    SpriteRenderer kingBar1, kingBar2;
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

        // Settings chosen in the main menu. Pressing Play directly in this scene keeps the
        // Inspector values above, so you can still test without going through the menu.
        if (GameSettings.HasChoice)
        {
            player2IsRandomBot = GameSettings.VsBot;
            useMeter = SettingsData.UseMeter;
        }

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
        StopAllCoroutines();
        animHold.Clear();
        floaters.Clear();
        busyUntil = 0f;
        AfterStateChange();
    }

    void Update()
    {
        FitCameraRect();
        if (Rules.GetOutcome(state) != Outcome.Ongoing) return;
        if (Busy) { turnDeadline += Time.deltaTime; botActAt += Time.deltaTime; return; }   // wait for the animation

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

        AnimPlan plan = PlanAnimation(m);
        Rules.ApplyInPlace(state, m);
        AfterStateChange();
        StartAnimation(plan);
    }

    // ======================================================================
    // Animations (all code-driven, no clips needed)
    // ======================================================================

    class AnimPlan
    {
        public MoveKind Kind;
        public int AttackerId = -1, TargetId = -1;
        public int Amount;
        public bool Killed;
        public Vector3 TargetWorld;
    }

    class Floater { public Vector3 World; public string Text; public Color Color; public float Start; }

    const float FloaterLife = 0.9f;
    const float HitAnimTime = 0.40f;
    const float KillAnimTime = 0.60f;

    readonly HashSet<int> animHold = new HashSet<int>();   // dead pieces whose views stay until faded out
    readonly List<Floater> floaters = new List<Floater>();
    float busyUntil;

    bool Busy => Time.time < busyUntil;

    // Looks at the move BEFORE it is applied, while the target still exists.
    AnimPlan PlanAnimation(Move m)
    {
        if (!playAnimations) return null;
        if (m.Kind != MoveKind.Attack && m.Kind != MoveKind.Zap && m.Kind != MoveKind.Heal) return null;

        Piece target = FindPiece(m.TargetId);
        if (target == null) return null;

        var plan = new AnimPlan { Kind = m.Kind, TargetId = target.Id, TargetWorld = board.HexToWorld(target.Pos) };
        if (m.Kind == MoveKind.Attack)
        {
            Piece attacker = FindPiece(m.PieceId);
            if (attacker == null) return null;
            plan.AttackerId = attacker.Id;
            plan.Amount = Mathf.Min(attacker.Damage, target.Hp);
            plan.Killed = target.Hp <= attacker.Damage;
        }
        else if (m.Kind == MoveKind.Zap)
        {
            plan.Amount = Mathf.Min(GameConfig.ZapDamage, target.Hp);
            plan.Killed = target.Hp <= GameConfig.ZapDamage;
        }
        else
        {
            plan.Amount = Mathf.Min(GameConfig.HealAmount, target.MaxHp - target.Hp);
        }

        if (plan.Killed) animHold.Add(plan.TargetId);   // keep the dead piece's sprites alive
        return plan;
    }

    void StartAnimation(AnimPlan plan)
    {
        if (plan == null) return;
        busyUntil = Time.time + (plan.Killed ? KillAnimTime : HitAnimTime);
        StartCoroutine(HitRoutine(plan));
    }

    void CollectViews(int id, List<Transform> list)
    {
        if (pieceViews.TryGetValue(id, out SpriteRenderer a)) list.Add(a.transform);
        if (frameViews.TryGetValue(id, out SpriteRenderer b)) list.Add(b.transform);
        if (hpBarViews.TryGetValue(id, out SpriteRenderer c)) list.Add(c.transform);
    }

    void RemoveViews(int id)
    {
        if (pieceViews.TryGetValue(id, out SpriteRenderer a)) { Destroy(a.gameObject); pieceViews.Remove(id); }
        if (frameViews.TryGetValue(id, out SpriteRenderer b)) { Destroy(b.gameObject); frameViews.Remove(id); }
        if (hpBarViews.TryGetValue(id, out SpriteRenderer c)) { Destroy(c.gameObject); hpBarViews.Remove(id); }
    }

    void AddFloater(Vector3 world, string text, Color color)
    {
        floaters.Add(new Floater { World = world, Text = text, Color = color, Start = Time.time });
    }

    // Plays a sprite-sheet effect once at a world position, then removes it.
    void SpawnEffect(EffectSheet e, Vector3 world)
    {
        if (!playAnimations || e == null) return;
        Sprite[] frames = e.GetFrames();
        if (frames == null || frames.Length == 0) return;
        StartCoroutine(EffectRoutine(e, frames, world));
    }

    IEnumerator EffectRoutine(EffectSheet e, Sprite[] frames, Vector3 world)
    {
        var go = new GameObject("Effect");
        go.transform.SetParent(transform, false);
        go.transform.position = world;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 5;   // above pieces (3) and HP bars (4)
        sr.sprite = frames[0];

        float hexW = board.HexSize * 1.7320508f;
        float spriteW = frames[0].bounds.size.x;
        float scale = spriteW > 0.0001f ? hexW * e.size / spriteW : 1f;
        go.transform.localScale = new Vector3(scale, scale, 1f);
        if (e.randomRotation) go.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

        float frameTime = 1f / Mathf.Max(1f, e.fps);
        for (int i = 0; i < frames.Length; i++)
        {
            if (sr == null) yield break;
            sr.sprite = frames[i];
            for (float t = 0f; t < frameTime; t += Time.deltaTime) yield return null;
        }
        if (go != null) Destroy(go);
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    IEnumerator HitRoutine(AnimPlan plan)
    {
        float hexW = board.HexSize * 1.7320508f;

        // ---- Heal: just a green number ----
        if (plan.Kind == MoveKind.Heal)
        {
            SpawnEffect(healEffect, plan.TargetWorld);
            if (plan.Amount > 0) AddFloater(plan.TargetWorld, "+" + plan.Amount, healColor);
            yield break;
        }

        // ---- Lunge (attacks only) ----
        if (plan.Kind == MoveKind.Attack)
        {
            var att = new List<Transform>();
            CollectViews(plan.AttackerId, att);
            var start = new List<Vector3>();
            for (int i = 0; i < att.Count; i++) start.Add(att[i].position);

            if (att.Count > 0)
            {
                Vector3 dir = plan.TargetWorld - start[0];
                float len = Mathf.Sqrt(dir.x * dir.x + dir.y * dir.y);
                Vector3 offset = len > 0.001f
                    ? dir * (Mathf.Min(len * lungeReach, hexW * 1.2f) / len)
                    : Vector3.zero;

                for (float t = 0f; t < lungeOut; t += Time.deltaTime)
                {
                    float k = Smooth(t / lungeOut);
                    for (int i = 0; i < att.Count; i++) if (att[i] != null) att[i].position = start[i] + offset * k;
                    yield return null;
                }
                for (int i = 0; i < att.Count; i++) if (att[i] != null) att[i].position = start[i] + offset;
            }

            HitReaction(plan);

            if (att.Count > 0)
            {
                Vector3 dir = plan.TargetWorld - start[0];
                float len = Mathf.Sqrt(dir.x * dir.x + dir.y * dir.y);
                Vector3 offset = len > 0.001f
                    ? dir * (Mathf.Min(len * lungeReach, hexW * 1.2f) / len)
                    : Vector3.zero;

                for (float t = 0f; t < lungeBack; t += Time.deltaTime)
                {
                    float k = 1f - Smooth(t / lungeBack);
                    for (int i = 0; i < att.Count; i++) if (att[i] != null) att[i].position = start[i] + offset * k;
                    yield return null;
                }
                for (int i = 0; i < att.Count; i++) if (att[i] != null) att[i].position = start[i];
            }
        }
        else
        {
            HitReaction(plan);   // Zap: no lunge
        }

        yield return ShakeAndFade(plan, hexW);
    }

    // Number pops up the moment the hit lands.
    void HitReaction(AnimPlan plan)
    {
        SpawnEffect(plan.Kind == MoveKind.Zap ? zapEffect : attackEffect, plan.TargetWorld);
        AddFloater(plan.TargetWorld, "-" + plan.Amount, damageColor);
    }

    IEnumerator ShakeAndFade(AnimPlan plan, float hexW)
    {
        var tv = new List<Transform>();
        CollectViews(plan.TargetId, tv);
        var basePos = new List<Vector3>();
        for (int i = 0; i < tv.Count; i++) basePos.Add(tv[i].position);

        SpriteRenderer body = null;
        pieceViews.TryGetValue(plan.TargetId, out body);
        Color original = body != null ? body.color : Color.white;

        const float shakeTime = 0.22f;
        for (float t = 0f; t < shakeTime; t += Time.deltaTime)
        {
            float k = t / shakeTime;
            float dx = Mathf.Sin(t * 70f) * shakeSize * hexW * (1f - k);
            if (body != null) body.color = Color.Lerp(hitFlash, original, k);
            for (int i = 0; i < tv.Count; i++) if (tv[i] != null) tv[i].position = basePos[i] + new Vector3(dx, 0f, 0f);
            yield return null;
        }
        for (int i = 0; i < tv.Count; i++) if (tv[i] != null) tv[i].position = basePos[i];

        if (plan.Killed)
        {
            SpawnEffect(deathEffect, plan.TargetWorld);
            // fade the dead piece out, then really remove it
            var all = new List<SpriteRenderer>();
            if (pieceViews.TryGetValue(plan.TargetId, out SpriteRenderer a)) all.Add(a);
            if (frameViews.TryGetValue(plan.TargetId, out SpriteRenderer b)) all.Add(b);
            if (hpBarViews.TryGetValue(plan.TargetId, out SpriteRenderer c)) all.Add(c);

            const float fadeTime = 0.25f;
            for (float t = 0f; t < fadeTime; t += Time.deltaTime)
            {
                float alpha = 1f - t / fadeTime;
                for (int i = 0; i < all.Count; i++)
                {
                    Color col = all[i].color;
                    col.a = alpha;
                    all[i].color = col;
                }
                yield return null;
            }
            RemoveViews(plan.TargetId);
            animHold.Remove(plan.TargetId);
        }
        else if (body != null)
        {
            body.color = original;
        }
    }

    // Floating damage / heal numbers, drawn in OnGUI.
    void DrawFloaters(float s)
    {
        for (int i = floaters.Count - 1; i >= 0; i--)
        {
            Floater f = floaters[i];
            float age = (Time.time - f.Start) / FloaterLife;
            if (age >= 1f) { floaters.RemoveAt(i); continue; }

            Vector3 sp = cam.WorldToScreenPoint(f.World);
            float gx = sp.x / s;
            float gy = (Screen.height - sp.y) / s - 18f - age * 40f;   // rises as it ages

            Color c = f.Color;
            c.a = 1f - age * age;
            var shadow = new Color(0f, 0f, 0f, c.a);

            GUI.Label(new Rect(gx - 59, gy - 11, 120, 30), f.Text, centerBigStyle(shadow));
            GUI.Label(new Rect(gx - 60, gy - 12, 120, 30), f.Text, centerBigStyle(c));
        }
    }

    GUIStyle floaterStyle;
    GUIStyle centerBigStyle(Color c)
    {
        if (floaterStyle == null)
        {
            floaterStyle = new GUIStyle(labelStyle) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }
        floaterStyle.normal.textColor = c;
        return floaterStyle;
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
        if (Rules.GetOutcome(state) != Outcome.Ongoing || IsBotTurn() || Busy) return;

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

    // ======================================================================
    // Player / enemy corner panels
    // ======================================================================

    const float PanelPad = 0.2f;   // world units between a panel and the edge of the board view

    void LateUpdate()
    {
        UpdatePanels();
    }

    // Keeps one framed panel in the bottom-left corner of the board view (Player 1) and one in
    // the top-right corner (Player 2). They follow the camera, so they stay in the corners when
    // the window is resized, and shrink if the view is so narrow they would cover board cells.
    void UpdatePanels()
    {
        if (board == null || cam == null || state == null) return;

        panel1View = EnsurePanelView(panel1View, player1Panel, "Panel Player 1");
        panel2View = EnsurePanelView(panel2View, player2Panel, "Panel Player 2");
        if (panel1View == null && panel2View == null) return;

        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;
        Vector3 c = cam.transform.position;

        panelSide = FitPanelSide(c, halfW, halfH);
        float half = panelSide / 2f;
        panel2Center = new Vector3(c.x + halfW - PanelPad - half, c.y + halfH - PanelPad - half, 0f);
        panel1Center = new Vector3(c.x - halfW + PanelPad + half, c.y - halfH + PanelPad + half, 0f);

        PlacePanel(panel1View, panel1Center, Owner.P1);
        PlacePanel(panel2View, panel2Center, Owner.P2);

        SyncKingBar(ref kingBar1, panel1View, panel1Center, Owner.P1);
        SyncKingBar(ref kingBar2, panel2View, panel2Center, Owner.P2);
    }

    // ======================================================================
    // Health bars
    // ======================================================================

    bool HasHpBars => hpBarSteps != null && hpBarSteps.Length >= 2 && hpBarSteps[0] != null;

    // Picks the bar sprite for a health value. Sprites are ordered full -> empty, and a piece that
    // is still alive never shows the "empty" sprite.
    Sprite HpBarFor(int hp, int maxHp)
    {
        if (!HasHpBars) return null;
        int n = hpBarSteps.Length;
        float f = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
        int idx = Mathf.RoundToInt((1f - f) * (n - 1));
        if (hp > 0) idx = Mathf.Min(idx, n - 2);
        return hpBarSteps[Mathf.Clamp(idx, 0, n - 1)];
    }

    // The bar under one piece: created when needed, swapped as HP changes, removed when unused.
    void SyncHpBar(Piece p, float hexWidth)
    {
        Sprite bar = HpBarFor(p.Hp, p.MaxHp);
        if (bar == null)
        {
            if (hpBarViews.TryGetValue(p.Id, out SpriteRenderer old))
            {
                Destroy(old.gameObject);
                hpBarViews.Remove(p.Id);
            }
            return;
        }

        if (!hpBarViews.TryGetValue(p.Id, out SpriteRenderer v))
        {
            var go = new GameObject($"HpBar {p.Id}");
            go.transform.SetParent(transform, false);
            v = go.AddComponent<SpriteRenderer>();
            v.sortingOrder = 4;   // above the piece art (3)
            hpBarViews[p.Id] = v;
        }

        Vector3 pos = board.HexToWorld(p.Pos);
        v.sprite = bar;
        v.transform.position = new Vector3(pos.x, pos.y - hexWidth * hpBarDrop, 0f);
        v.transform.localScale = Vector3.one * (hexWidth * hpBarWidth / bar.bounds.size.x);
        v.color = p.Summoned ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
    }

    // The King's bar inside a corner panel, between the name and the Elixir line.
    void SyncKingBar(ref SpriteRenderer view, SpriteRenderer panel, Vector3 center, Owner owner)
    {
        Sprite bar = null;
        if (panel != null && HasHpBars)
        {
            Piece king = state.KingOf(owner);
            bar = king != null
                ? HpBarFor(king.Hp, king.MaxHp)
                : HpBarFor(0, PieceStats.Get(PieceType.King).Hp);   // King destroyed: empty bar
        }

        if (bar == null)
        {
            if (view != null)
            {
                Destroy(view.gameObject);
                view = null;
            }
            return;
        }

        if (view == null)
        {
            var go = new GameObject($"King bar {owner}");
            go.transform.SetParent(transform, false);
            view = go.AddComponent<SpriteRenderer>();
            view.sortingOrder = 1;   // above the panel frame (0)
        }

        view.sprite = bar;
        view.transform.position = new Vector3(center.x, center.y - panelSide * 0.03f, 0f);
        view.transform.localScale = Vector3.one * (panelSide * 0.58f / bar.bounds.size.x);
        view.color = panel.color;   // dims together with its panel
    }

    SpriteRenderer EnsurePanelView(SpriteRenderer view, Sprite sprite, string objectName)
    {
        if (sprite == null)
        {
            if (view != null) Destroy(view.gameObject);
            return null;
        }
        if (view == null)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            view = go.AddComponent<SpriteRenderer>();
            view.sortingOrder = 0;
        }
        view.sprite = sprite;
        return view;
    }

    // Cached result, so the search below only reruns when the view shape or Panel Size changes.
    float fitHalfW, fitHalfH, fitPanelSize, fitSide;

    // Largest side (at most panelSize of the view height and 30% of its width) at which the
    // top-right panel covers no board cell. The board is symmetric under a half turn, so checking
    // the top-right panel is enough for the bottom-left one too.
    float FitPanelSide(Vector3 c, float halfW, float halfH)
    {
        if (Mathf.Approximately(halfW, fitHalfW) && Mathf.Approximately(halfH, fitHalfH) &&
            Mathf.Approximately(panelSize, fitPanelSize))
            return fitSide;

        float maxSide = Mathf.Min(2f * halfH * panelSize, 2f * halfW * 0.3f);
        float result = 0.4f;
        for (float side = maxSide; side > 0.4f; side *= 0.94f)
        {
            float x0 = c.x + halfW - PanelPad - side;
            float y0 = c.y + halfH - PanelPad - side;
            if (PanelClear(x0, y0, side)) { result = side; break; }
        }

        fitHalfW = halfW; fitHalfH = halfH; fitPanelSize = panelSize; fitSide = result;
        return result;
    }

    // True if no board cell lies under the square with lower-left corner (x0, y0). A 7x7 grid of
    // sample points is dense enough that a cell (about 1 unit wide) cannot slip between them.
    bool PanelClear(float x0, float y0, float side)
    {
        const int n = 7;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                if (OnBoard(x0 + side * i / (n - 1), y0 + side * j / (n - 1))) return false;
        return true;
    }

    bool OnBoard(float x, float y) => Board.IsOnBoard(board.WorldToHex(new Vector3(x, y, 0f)));

    void PlacePanel(SpriteRenderer view, Vector3 center, Owner owner)
    {
        if (view == null) return;
        float longest = Mathf.Max(view.sprite.bounds.size.x, view.sprite.bounds.size.y);
        view.transform.position = center;
        view.transform.localScale = Vector3.one * (panelSide / longest);

        // The side whose turn it is stays bright; the other one is dimmed.
        bool active = state.Current == owner && Rules.GetOutcome(state) == Outcome.Ongoing;
        view.color = active ? Color.white : new Color(1f, 1f, 1f, 0.6f);
    }

    // Name, King HP and Elixir, drawn on top of a corner panel.
    void DrawCornerPanel(float s, Owner owner, SpriteRenderer view, Vector3 center)
    {
        if (view == null) return;

        Vector3 sp = cam.WorldToScreenPoint(center);
        Vector3 edge = cam.WorldToScreenPoint(center + new Vector3(panelSide, 0f, 0f));
        float px = Mathf.Abs(edge.x - sp.x) / s;   // panel width in GUI units
        float gx = sp.x / s;
        float gy = (Screen.height - sp.y) / s;

        PlayerState ps = state.Player(owner);
        Piece king = state.KingOf(owner);
        string label = owner == Owner.P1 ? "Player 1" : (player2IsRandomBot ? "Bot" : "Player 2");
        string kingText = king != null ? $"King {king.Hp}/{king.MaxHp}" : "King down";

        pieceStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(px * 0.16f));
        ShadowLabel(new Rect(gx - px / 2f, gy - px * 0.30f, px, px * 0.2f), label);

        pieceStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(px * 0.12f));
        if (!HasHpBars)   // with bars assigned, the King's HP is drawn as a bar instead
            ShadowLabel(new Rect(gx - px / 2f, gy - px * 0.06f, px, px * 0.18f), kingText);
        ShadowLabel(new Rect(gx - px / 2f, gy + px * 0.14f, px, px * 0.18f), $"Elixir {ps.Elixir}");
    }

    // The sprite for this piece, or null if none is assigned (then the circle is drawn).
    Sprite ArtFor(Piece p)
    {
        PieceSpriteSet set = p.Owner == Owner.P1 ? player1Sprites : player2Sprites;
        return set != null ? set.Get(p.Type) : null;
    }

    // The frame behind this piece's owner's pieces, or null if none is assigned.
    Sprite FrameFor(Piece p) => p.Owner == Owner.P1 ? player1Frame : player2Frame;

    // Create, move, resize or remove the frame drawn behind one piece.
    void SyncFrame(Piece p, Sprite frame, float side)
    {
        if (frame == null)
        {
            if (frameViews.TryGetValue(p.Id, out SpriteRenderer old))
            {
                Destroy(old.gameObject);
                frameViews.Remove(p.Id);
            }
            return;
        }

        if (!frameViews.TryGetValue(p.Id, out SpriteRenderer fr))
        {
            var go = new GameObject($"Frame {p.Id}");
            go.transform.SetParent(transform, false);
            fr = go.AddComponent<SpriteRenderer>();
            fr.sortingOrder = 2;   // above highlights (1), below pieces (3)
            frameViews[p.Id] = fr;
        }

        float longest = Mathf.Max(frame.bounds.size.x, frame.bounds.size.y);
        fr.sprite = frame;
        fr.transform.position = board.HexToWorld(p.Pos);
        fr.transform.localScale = Vector3.one * (side / longest);
        fr.color = p.Summoned ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
    }

    // Make the sprites on screen match the GameState: create, move, recolor, remove.
    void SyncPieces()
    {
        var alive = new HashSet<int>();

        for (int i = 0; i < state.Pieces.Count; i++)
        {
            Piece p = state.Pieces[i];
            alive.Add(p.Id);

            Sprite art = ArtFor(p);       // null = no sprite assigned, draw the placeholder circle
            Sprite frame = FrameFor(p);   // null = no frame assigned

            if (!pieceViews.TryGetValue(p.Id, out SpriteRenderer sr))
            {
                var go = new GameObject($"Piece {p.Id} {p.Type}");
                go.transform.SetParent(transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = art == null ? circleSprite : art;
                sr.sortingOrder = 3;   // above tiles (0), highlights (1) and frames (2)
                pieceViews[p.Id] = sr;
            }

            float hexWidth = board.HexSize * Mathf.Sqrt(3f);
            sr.transform.position = board.HexToWorld(p.Pos);

            Color c;
            if (art == null)
            {
                sr.transform.localScale = Vector3.one * hexWidth * (p.IsMerged ? 0.95f : 0.80f);
                c = p.Owner == Owner.P1 ? P1Color : P2Color;
            }
            else
            {
                // Fit the art inside the hex whatever its pixel size, keeping its proportions.
                float longest = Mathf.Max(art.bounds.size.x, art.bounds.size.y);
                float target = frame != null
                    ? hexWidth * frameFill * (p.IsMerged ? 0.92f : 0.80f)   // sit inside the frame
                    : hexWidth * (p.IsMerged ? pieceFill + 0.1f : pieceFill);
                sr.transform.localScale = Vector3.one * (target / longest);
                c = Color.white;   // draw the art in its own colors
            }
            if (p.Summoned) c.a = 0.55f;   // can't act until its owner's next turn
            sr.color = c;

            SyncFrame(p, frame, hexWidth * frameFill);
            SyncHpBar(p, hexWidth);
        }

        var dead = new List<int>();
        foreach (var kv in pieceViews)
            if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
        for (int i = 0; i < dead.Count; i++)
        {
            if (animHold.Contains(dead[i])) continue;   // still playing its death animation
            Destroy(pieceViews[dead[i]].gameObject);
            pieceViews.Remove(dead[i]);
            if (frameViews.TryGetValue(dead[i], out SpriteRenderer deadFrame))
            {
                Destroy(deadFrame.gameObject);
                frameViews.Remove(dead[i]);
            }
            if (hpBarViews.TryGetValue(dead[i], out SpriteRenderer deadBar))
            {
                Destroy(deadBar.gameObject);
                hpBarViews.Remove(dead[i]);
            }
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
        DrawFloaters(s);
        DrawCornerPanel(s, Owner.P1, panel1View, panel1Center);
        DrawCornerPanel(s, Owner.P2, panel2View, panel2Center);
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

            if (ArtFor(p) == null)
            {
                // Placeholder circle: show the piece letter and HP.
                string letter = char.ToUpper(p.Symbol).ToString() + (p.IsMerged ? "+" : "");
                pieceStyle.fontSize = bigFont;
                ShadowLabel(new Rect(gx - cellPx / 2f, gy - cellPx * 0.42f, cellPx, cellPx * 0.6f), letter);

                if (!HasHpBars)
                {
                    pieceStyle.fontSize = smallFont;
                    ShadowLabel(new Rect(gx - cellPx / 2f, gy + cellPx * 0.04f, cellPx, cellPx * 0.3f), $"{p.Hp}/{p.MaxHp}");
                }
            }
            else
            {
                // Real art already shows the piece type, so draw only HP (low) and a merge badge.
                if (showHpText && !HasHpBars)
                {
                    pieceStyle.fontSize = smallFont;
                    ShadowLabel(new Rect(gx - cellPx / 2f, gy + cellPx * 0.24f, cellPx, cellPx * 0.3f), $"{p.Hp}/{p.MaxHp}");
                }
                if (p.IsMerged)
                {
                    pieceStyle.fontSize = bigFont;
                    ShadowLabel(new Rect(gx + cellPx * 0.10f, gy - cellPx * 0.52f, cellPx * 0.4f, cellPx * 0.4f), "+");
                }
            }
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
        bool humanTurn = ongoing && !IsBotTurn() && !Busy;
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
        bool humanTurn = ongoing && !IsBotTurn() && !Busy;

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

// One side's six piece sprites. Shows up in the Inspector as six labeled slots.
[System.Serializable]
public class PieceSpriteSet
{
    public Sprite pawn;
    public Sprite knight;
    public Sprite bishop;
    public Sprite rook;
    public Sprite queen;
    public Sprite king;

    public Sprite Get(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn:   return pawn;
            case PieceType.Knight: return knight;
            case PieceType.Bishop: return bishop;
            case PieceType.Rook:   return rook;
            case PieceType.Queen:  return queen;
            default:               return king;
        }
    }
}


// One row of a sprite sheet = one colour of an effect. Slice the sheet in Unity
// (Sprite Mode Multiple, Grid By Cell Size 64x64), then drag ALL its slices onto Sprites.
[System.Serializable]
public class EffectSheet
{
    [Tooltip("All slices of the sheet (select them in the Project window and drag onto this field).")]
    public Sprite[] sprites;
    [Tooltip("Frames per row in the sheet: 10 for a 640px-wide sheet, 9 for 576px, 8 for 512px.")]
    public int columns = 10;
    [Tooltip("Which colour row to play, counting from 0 at the top.")]
    public int row = 0;
    public float fps = 24f;
    [Tooltip("Size in hex widths.")]
    public float size = 1.2f;
    public bool randomRotation = false;

    [System.NonSerialized] Sprite[] cache;
    [System.NonSerialized] int cachedRow = -1, cachedColumns = -1;

    // Sorts the slices by the number at the end of their names (Sheet_0, Sheet_1, ... Sheet_10)
    // so the order is right no matter how they were dragged in, then returns one row.
    public Sprite[] GetFrames()
    {
        if (sprites == null || sprites.Length == 0 || columns < 1) return null;
        if (cache != null && cachedRow == row && cachedColumns == columns) return cache;

        var list = new List<Sprite>();
        for (int i = 0; i < sprites.Length; i++) if (sprites[i] != null) list.Add(sprites[i]);
        list.Sort((a, b) => IndexOf(a).CompareTo(IndexOf(b)));

        var frames = new List<Sprite>();
        for (int i = 0; i < list.Count; i++)
            if (i / columns == row) frames.Add(list[i]);

        cache = frames.ToArray();
        cachedRow = row;
        cachedColumns = columns;
        return cache;
    }

    static int IndexOf(Sprite sp)
    {
        string n = sp.name;
        int end = n.Length;
        int start = end;
        while (start > 0 && n[start - 1] >= '0' && n[start - 1] <= '9') start--;
        int v;
        return start < end && int.TryParse(n.Substring(start), out v) ? v : 0;
    }
}
