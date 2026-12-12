using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

[RequireComponent(typeof(HexBoardView))]
public class GameController : MonoBehaviour
{
    [Header("Turn label (optional TextMeshPro text in the scene)")]
    [SerializeField] TMP_Text turnLabel;
    [SerializeField] TMP_Text modelLabel;   // shows what the bot thinks your play style is

    [Header("Options")]
    [SerializeField] bool useMeter = true;
    [SerializeField] bool player2IsRandomBot = false;
    [SerializeField] float botDelay = 0.6f;
    [SerializeField] AiLevel botLevel = AiLevel.Medium;
    [SerializeField] bool logAiSearch = true;
    [SerializeField] bool logMatches = true;          // save every match to CSV files (see the log folder in the Console)
    [SerializeField] bool useOpponentModel = true;   // bot learns your play style and adapts its heuristic

    bool adaptiveMode;          // set from the menu: bot level goes up when you win, down when you lose
    string adaptiveNote = "";  // shown on the game-over box

    [Header("Animations")]
    [SerializeField] bool playAnimations = true;
    [SerializeField, Range(0.05f, 0.4f)] float lungeOut = 0.12f;
    [SerializeField, Range(0.05f, 0.4f)] float lungeBack = 0.14f;
    [SerializeField, Range(0.1f, 1.5f)] float lungeReach = 0.5f;
    [SerializeField, Range(0f, 0.3f)] float shakeSize = 0.08f;
    [SerializeField] Color hitFlash = new Color(1f, 0.25f, 0.25f);
    [SerializeField] Color damageColor = new Color(1f, 0.35f, 0.3f);
    [SerializeField] Color healColor = new Color(0.4f, 1f, 0.5f);

    [Header("Effect sprite sheets (optional, played on top of the code animation)")]
    [SerializeField] EffectSheet attackEffect;
    [SerializeField] EffectSheet zapEffect;
    [SerializeField] EffectSheet healEffect;
    [SerializeField] EffectSheet deathEffect;

    [Header("Sounds (optional, leave a slot empty for silence)")]
    [SerializeField] AudioClip deploySound;
    [SerializeField] AudioClip moveSound;
    [SerializeField] AudioClip attackSound;
    [SerializeField] AudioClip killSound;
    [SerializeField] AudioClip mergeSound;
    [SerializeField] AudioClip zapSound;
    [SerializeField] AudioClip healSound;
    [SerializeField] AudioClip passSound;
    [SerializeField] AudioClip winSound;
    [SerializeField, Range(0f, 1f)] float sfxVolume = 0.8f;
    [SerializeField, Range(0f, 0.2f)] float pitchVariation = 0.05f;

    [Header("Piece art (leave a slot empty to use the placeholder circle)")]
    [SerializeField] PieceSpriteSet player1Sprites;
    [SerializeField] PieceSpriteSet player2Sprites;
    [SerializeField, Range(0.5f, 1.1f)] float pieceFill = 0.85f;
    [SerializeField] bool showHpText = true;

    [Header("Hand cards")]
    [SerializeField] Texture2D cardTemplate;
    [SerializeField] Texture2D zapButtonArt;
    [SerializeField] Texture2D healButtonArt;
    [SerializeField] Texture2D mergeButtonArt;

    [Header("Piece frames (optional, drawn behind each piece)")]
    [SerializeField] Sprite player1Frame;
    [SerializeField] Sprite player2Frame;
    [Tooltip("Frame size as a fraction of the hex's width. About 0.72 keeps a square frame's " +
             "corners inside the hex; raise it to let frames overlap neighboring hexes.")]
    [SerializeField, Range(0.4f, 1.2f)] float frameFill = 0.72f;

    [Header("Player / enemy corner panels (optional)")]
    [SerializeField] Sprite player1Panel;
    [SerializeField] Sprite player2Panel;
    [SerializeField] Texture2D elixirContainer;
    [SerializeField, Range(0f, 1f)] float elixirLiquidOpacity = 0.94f;
    float displayedElixirFill;
    float elixirFillVelocity;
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

    HexBoardView board;
    Camera cam;
    GameState state;
    readonly List<Move> legal = new List<Move>();
    readonly HashSet<Move> legalSet = new HashSet<Move>();
    readonly List<string> moveLog = new List<string>();
    readonly System.Random rng = new System.Random();

    public IReadOnlyList<string> MoveLog => moveLog;

    enum Mode { None, Piece, Deploy, Zap, Heal, MergeFirst, MergeSecond }
    Mode mode = Mode.None;
    int selectedPieceId = -1;
    int selectedHandIndex = -1;
    int hoveredHandIndex = -1;
    int inspectId = -1;

    float turnDeadline;
    float botActAt;
    string lastAction = "";

    readonly Dictionary<int, SpriteRenderer> pieceViews = new Dictionary<int, SpriteRenderer>();
    readonly Dictionary<int, SpriteRenderer> frameViews = new Dictionary<int, SpriteRenderer>();

    SpriteRenderer panel1View, panel2View;
    Vector3 panel1Center, panel2Center;
    float panelSide;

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

    const float TopBarH = 64f;
    const float BottomBarH = 176f;
    const float RightPanelW = 240f;
    const float MinHudWidth = 840f;
    const float MinHudHeight = 540f;

    static readonly Color BarColor = new Color(0.10f, 0.12f, 0.18f);
    static readonly Color PanelColor = new Color(0.14f, 0.16f, 0.23f);
    static readonly Color ElixirColor = new Color(0.67f, 0.02f, 1f);
    static readonly Color EmptySegColor = new Color(0.28f, 0.30f, 0.38f);

    GUIStyle labelStyle, rightStyle, titleStyle, smallStyle, wrapStyle, pieceStyle;
    GUIStyle cardTextStyle;
    GUIStyle powerButtonStyle;

    float UiScale => Mathf.Min(
        Mathf.Clamp(Screen.height / 720f, 0.8f, 2.5f),
        Screen.width / MinHudWidth,
        Screen.height / MinHudHeight);

    void Start()
    {
        board = GetComponent<HexBoardView>();
        cam = Camera.main;

        ApplyMenuSettings();

        circleSprite = MakeCircleSprite();
        board.OnCellClicked += HandleCellClicked;
        FitGameplayArea();
        StartNewMatch();
    }

    // Reads the choices made in the menus (timer, difficulty, mode). Called at the start of the scene,
    // at the start of every match, and every frame for the timer so the in-game Settings panel works too.
    void ApplyMenuSettings()
    {
        if (!GameSettings.HasChoice) return;
        player2IsRandomBot = GameSettings.VsBot;
        useMeter = SettingsData.UseMeter;
        botLevel = SettingsData.Level;
        adaptiveMode = SettingsData.IsAdaptive && player2IsRandomBot;
    }

    void OnDestroy()
    {
        if (board != null) board.OnCellClicked -= HandleCellClicked;
        CancelBotSearch();
        if (recorder != null) recorder.Abandon(ModelForLog);
    }

    readonly OpponentModel opponentModel = new OpponentModel();
    MatchRecorder recorder;
    SearchResult lastBotSearch;

    OpponentModel ModelForLog => useOpponentModel && player2IsRandomBot ? opponentModel : null;

    void LogMove(GameState before, Move m)
    {
        SearchResult bot = null;
        if (player2IsRandomBot && before.Current == Owner.P2)
        {
            bot = lastBotSearch;
            lastBotSearch = null;
        }
        recorder.RecordMove(before, m, state, bot, ModelForLog);

        Outcome result = Rules.GetOutcome(state);
        if (result != Outcome.Ongoing)
        {
            recorder.EndMatch(state, result, ModelForLog);
            Debug.Log("Match saved to: " + recorder.Directory);
        }
    }

    [ContextMenu("Show log folder")]
    void ShowLogFolder()
    {
        string dir = System.IO.Path.Combine(Application.persistentDataPath, "Logs");
        Debug.Log("Match logs are saved in: " + dir);
        Application.OpenURL("file:///" + dir.Replace("\\", "/"));
    }

    void OnApplicationQuit()
    {
        if (recorder != null) recorder.Abandon(ModelForLog);
    }
    Task<SearchResult> aiTask;
    MinimaxAI aiRunner;

    void StartBotSearch()
    {
        GameState snapshot = state.Clone();
        AiConfig config = AiConfig.ForLevel(botLevel);
        if (useOpponentModel)
        {
            config.Weights = opponentModel.Adapt(snapshot, config.Weights);
            if (logAiSearch) Debug.Log("Opponent model: " + opponentModel);
        }
        MinimaxAI runner = new MinimaxAI(config, new System.Random(rng.Next()));
        aiRunner = runner;
        aiTask = Task.Run(() => runner.ChooseMove(snapshot));
    }

    void CancelBotSearch()
    {
        if (aiRunner != null) aiRunner.CancelRequested = true;
        aiRunner = null;
        aiTask = null;
    }

    void StartNewMatch()
    {
        CancelBotSearch();
        ApplyMenuSettings();
        if (logMatches)
        {
            if (recorder == null) recorder = new MatchRecorder(System.IO.Path.Combine(Application.persistentDataPath, "Logs"));
            recorder.Abandon(ModelForLog);
        }
        opponentModel.Reset();
        lastBotSearch = null;
        adaptiveNote = "";
        state = Rules.NewMatch(GameSettings.TurnLimit);
        displayedElixirFill = (float)state.Me.Elixir / GameConfig.ElixirCap;
        elixirFillVelocity = 0f;
        moveLog.Clear();
        lastAction = "";
        inspectId = -1;
        StopAllCoroutines();
        animHold.Clear();
        floaters.Clear();
        busyUntil = 0f;
        AfterStateChange();
        if (logMatches) recorder.StartMatch(player2IsRandomBot ? "VsBot" : "TwoPlayer", player2IsRandomBot ? botLevel.ToString() : "-", useOpponentModel && player2IsRandomBot);
    }

    void Update()
    {
        if (GameSettings.HasChoice) useMeter = SettingsData.UseMeter;
        FitGameplayArea();
        float targetFill = (float)state.Me.Elixir / GameConfig.ElixirCap;
        displayedElixirFill = Mathf.SmoothDamp(displayedElixirFill, targetFill, ref elixirFillVelocity,
            0.4f, 1f, Time.deltaTime);
        if (Mathf.Abs(displayedElixirFill - targetFill) < 0.001f)
        {
            displayedElixirFill = targetFill;
            elixirFillVelocity = 0f;
        }
        if (PauseMenu.IsPaused) return;
        UpdateTurnLabel();
        UpdateModelLabel();
        if (Rules.GetOutcome(state) != Outcome.Ongoing) return;
        if (Busy) { turnDeadline += Time.deltaTime; botActAt += Time.deltaTime; return; }

        if (IsBotTurn())
        {
            if (aiTask == null)
            {
                if (Time.time >= botActAt) StartBotSearch();
            }
            else if (aiTask.IsCompleted)
            {
                Task<SearchResult> done = aiTask;
                aiTask = null;
                aiRunner = null;
                if (done.Status == TaskStatus.RanToCompletion)
                {
                    if (logAiSearch) Debug.Log("Bot search: " + done.Result);
                    lastBotSearch = done.Result;
                    Play(done.Result.Best);
                }
                else
                {
                    Debug.LogError("Bot search failed: " + done.Exception);
                    Play(RandomBot.Choose(state, rng));
                }
            }
            return;
        }

        if (useMeter && Time.time >= turnDeadline) Play(Move.Timeout());
    }

    void UpdateTurnLabel()
    {
        if (turnLabel == null) return;
        if (Rules.GetOutcome(state) != Outcome.Ongoing) { turnLabel.text = ""; return; }

        int round = Mathf.Min(state.Me.TurnsTaken + 1, state.TurnLimit);
        string who = state.Current == Owner.P1 ? "Player 1" : (player2IsRandomBot ? "Bot" : "Player 2");
        string text = $"Round {round} of {state.TurnLimit}\n{who}'s turn";
        if (IsBotTurn() && aiTask != null) text += " (thinking...)";
        turnLabel.text = text;
    }

    void UpdateModelLabel()
    {
        if (modelLabel == null) return;

        if (!player2IsRandomBot || !useOpponentModel)
        {
            modelLabel.text = "";
            return;
        }

        if (opponentModel.Observations < 3)
        {
            modelLabel.text = "Bot is studying your moves...";
            return;
        }

        modelLabel.text = $"Bot reads you as:\n<color=#F2CC4D>{opponentModel.MostLikely} {opponentModel.Confidence * 100:F0}%</color>";
    }

    void FitGameplayArea()
    {
        board.SetBottomViewportInset(BottomBarH * UiScale / Screen.height);
    }

    bool IsBotTurn() =>
        player2IsRandomBot && state.Current == Owner.P2 && Rules.GetOutcome(state) == Outcome.Ongoing;

    void Play(Move m)
    {
        string who = PlayerName(state.Current);
        lastAction = $"{who} {Describe(m)}";
        moveLog.Add($"{who}\tturn {state.Me.TurnsTaken + 1}\t{m}");
        Debug.Log(lastAction);

        if (player2IsRandomBot && state.Current == Owner.P1) opponentModel.Observe(state, m);

        GameState beforeMove = logMatches ? state.Clone() : null;

        AnimPlan plan = PlanAnimation(m);
        Rules.ApplyInPlace(state, m);
        if (logMatches) LogMove(beforeMove, m);
        AfterStateChange();
        StartAnimation(plan);
        PlayMoveSounds(m, plan);
        if (Rules.GetOutcome(state) != Outcome.Ongoing) OnMatchFinished();
    }

    // Adaptive difficulty: win -> harder bot, loss -> easier bot, draw -> same level.
    void OnMatchFinished()
    {
        if (!adaptiveMode) return;

        Outcome result = Rules.GetOutcome(state);
        AiLevel old = botLevel;
        if (result == Outcome.P1Wins && botLevel != AiLevel.Hard) botLevel = (AiLevel)((int)botLevel + 1);
        else if (result == Outcome.P2Wins && botLevel != AiLevel.Easy) botLevel = (AiLevel)((int)botLevel - 1);

        SettingsData.AdaptiveLevel = (int)botLevel;
        SettingsData.Save();

        if (botLevel != old)
            adaptiveNote = $"Adaptive: bot level {(botLevel > old ? "raised" : "lowered")} to {botLevel}";
        else
            adaptiveNote = $"Adaptive: bot level stays at {botLevel}";
        Debug.Log(adaptiveNote);
    }

    AudioSource sfx;

    void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;
        if (sfx == null)
        {
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
        }
        sfx.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        sfx.PlayOneShot(clip, sfxVolume);
    }

    IEnumerator PlaySfxAfter(AudioClip clip, float delay)
    {
        yield return new WaitForSeconds(delay);
        PlaySfx(clip);
    }

    void PlayMoveSounds(Move m, AnimPlan plan)
    {
        switch (m.Kind)
        {
            case MoveKind.Deploy: PlaySfx(deploySound); break;
            case MoveKind.Step:   PlaySfx(moveSound); break;
            case MoveKind.Merge:  PlaySfx(mergeSound); break;
            case MoveKind.Pass:
            case MoveKind.Timeout: PlaySfx(passSound); break;
            case MoveKind.Attack:
            case MoveKind.Zap:
            case MoveKind.Heal:
                if (plan == null)
                {
                    PlaySfx(m.Kind == MoveKind.Attack ? attackSound : m.Kind == MoveKind.Zap ? zapSound : healSound);
                }
                break;
        }

        if (Rules.GetOutcome(state) != Outcome.Ongoing)
            StartCoroutine(PlaySfxAfter(winSound, plan != null && plan.Killed ? KillAnimTime : 0.2f));
    }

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

    readonly HashSet<int> animHold = new HashSet<int>();
    readonly List<Floater> floaters = new List<Floater>();
    float busyUntil;

    bool Busy => Time.time < busyUntil;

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

        if (plan.Killed) animHold.Add(plan.TargetId);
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
        sr.sortingOrder = 5;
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

        if (plan.Kind == MoveKind.Heal)
        {
            SpawnEffect(healEffect, plan.TargetWorld);
            PlaySfx(healSound);
            if (plan.Amount > 0) AddFloater(plan.TargetWorld, "+" + plan.Amount, healColor);
            yield break;
        }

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
            HitReaction(plan);
        }

        yield return ShakeAndFade(plan, hexW);
    }

    void HitReaction(AnimPlan plan)
    {
        SpawnEffect(plan.Kind == MoveKind.Zap ? zapEffect : attackEffect, plan.TargetWorld);
        PlaySfx(plan.Kind == MoveKind.Zap ? zapSound : attackSound);
        if (plan.Killed) PlaySfx(killSound);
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

    void DrawFloaters(float s)
    {
        for (int i = floaters.Count - 1; i >= 0; i--)
        {
            Floater f = floaters[i];
            float age = (Time.time - f.Start) / FloaterLife;
            if (age >= 1f) { floaters.RemoveAt(i); continue; }

            Vector3 sp = cam.WorldToScreenPoint(f.World);
            float gx = sp.x / s;
            float gy = (Screen.height - sp.y) / s - 18f - age * 40f;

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

    void HandleCellClicked(Hex cell)
    {
        if (PauseMenu.IsPaused || Rules.GetOutcome(state) != Outcome.Ongoing || IsBotTurn() || Busy) return;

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

    void OnCardPressed(int handIndex)
    {
        if (mode == Mode.Deploy && selectedHandIndex == handIndex) return;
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
                float alpha = Mathf.Clamp01(radius - dist);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
    }

    const float PanelPad = 0.2f;

    void LateUpdate()
    {
        UpdatePanels();
    }

    void UpdatePanels()
    {
        if (board == null || cam == null || state == null) return;

        panel1View = EnsurePanelView(panel1View, player1Panel, "Panel Player 1");
        panel2View = EnsurePanelView(panel2View, player2Panel, "Panel Player 2");
        if (panel1View == null && panel2View == null) return;

        float insetHeight = cam.orthographicSize * board.BottomViewportInset;
        float halfH = cam.orthographicSize - insetHeight;
        float halfW = cam.orthographicSize * cam.aspect;
        Vector3 c = cam.transform.position + Vector3.up * insetHeight;

        panelSide = FitPanelSide(c, halfW, halfH);
        float half = panelSide / 2f;
        panel2Center = new Vector3(c.x + halfW - PanelPad - half, c.y + halfH - PanelPad - half, 0f);
        panel1Center = new Vector3(c.x - halfW + PanelPad + half, c.y - halfH + PanelPad + half, 0f);

        PlacePanel(panel1View, panel1Center, Owner.P1);
        PlacePanel(panel2View, panel2Center, Owner.P2);

        SyncKingBar(ref kingBar1, panel1View, panel1Center, Owner.P1);
        SyncKingBar(ref kingBar2, panel2View, panel2Center, Owner.P2);
    }

    bool HasHpBars => hpBarSteps != null && hpBarSteps.Length >= 2 && hpBarSteps[0] != null;

    Sprite HpBarFor(int hp, int maxHp)
    {
        if (!HasHpBars) return null;
        int n = hpBarSteps.Length;
        float f = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
        int idx = Mathf.RoundToInt((1f - f) * (n - 1));
        if (hp > 0) idx = Mathf.Min(idx, n - 2);
        return hpBarSteps[Mathf.Clamp(idx, 0, n - 1)];
    }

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
            v.sortingOrder = 4;
            hpBarViews[p.Id] = v;
        }

        Vector3 pos = board.HexToWorld(p.Pos);
        v.sprite = bar;
        v.transform.position = new Vector3(pos.x, pos.y - hexWidth * hpBarDrop, 0f);
        v.transform.localScale = Vector3.one * (hexWidth * hpBarWidth / bar.bounds.size.x);
        v.color = p.Summoned ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
    }

    void SyncKingBar(ref SpriteRenderer view, SpriteRenderer panel, Vector3 center, Owner owner)
    {
        Sprite bar = null;
        if (panel != null && HasHpBars)
        {
            Piece king = state.KingOf(owner);
            bar = king != null
                ? HpBarFor(king.Hp, king.MaxHp)
                : HpBarFor(0, PieceStats.Get(PieceType.King).Hp);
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
            view.sortingOrder = 1;
        }

        view.sprite = bar;
        view.transform.position = new Vector3(center.x, center.y - panelSide * 0.03f, 0f);
        view.transform.localScale = Vector3.one * (panelSide * 0.58f / bar.bounds.size.x);
        view.color = panel.color;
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
        // Keep the panel available for king-bar positioning while hiding its backdrop.
        view.forceRenderingOff = true;
        return view;
    }

    float fitHalfW, fitHalfH, fitPanelSize, fitSide;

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

        bool active = state.Current == owner && Rules.GetOutcome(state) == Outcome.Ongoing;
        view.color = active ? Color.white : new Color(1f, 1f, 1f, 0.6f);
    }

    void DrawCornerPanel(float s, Owner owner, SpriteRenderer view, Vector3 center)
    {
        if (view == null) return;

        Vector3 sp = cam.WorldToScreenPoint(center);
        Vector3 edge = cam.WorldToScreenPoint(center + new Vector3(panelSide, 0f, 0f));
        float px = Mathf.Abs(edge.x - sp.x) / s;
        float gx = sp.x / s;
        float gy = (Screen.height - sp.y) / s;

        PlayerState ps = state.Player(owner);
        Piece king = state.KingOf(owner);
        string label = owner == Owner.P1 ? "Player 1" : (player2IsRandomBot ? "Bot" : "Player 2");
        string kingText = king != null ? $"King {king.Hp}/{king.MaxHp}" : "King down";

        pieceStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(px * 0.16f));
        ShadowLabel(new Rect(gx - px / 2f, gy - px * 0.30f, px, px * 0.2f), label);

        pieceStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(px * 0.12f));
        if (!HasHpBars)
            ShadowLabel(new Rect(gx - px / 2f, gy - px * 0.06f, px, px * 0.18f), kingText);
        ShadowLabel(new Rect(gx - px / 2f, gy + px * 0.14f, px, px * 0.18f), $"Elixir {ps.Elixir}");
    }

    Sprite ArtFor(Piece p) => ArtFor(p.Type, p.Owner);

    Sprite ArtFor(PieceType type, Owner owner)
    {
        PieceSpriteSet set = owner == Owner.P1 ? player1Sprites : player2Sprites;
        return set?.Get(type);
    }

    Sprite FrameFor(Piece p) => p.Owner == Owner.P1 ? player1Frame : player2Frame;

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
            fr.sortingOrder = 2;
            frameViews[p.Id] = fr;
        }

        float longest = Mathf.Max(frame.bounds.size.x, frame.bounds.size.y);
        fr.sprite = frame;
        fr.transform.position = board.HexToWorld(p.Pos);
        fr.transform.localScale = Vector3.one * (side / longest);
        fr.color = p.Summoned ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
    }

    void SyncPieces()
    {
        var alive = new HashSet<int>();

        for (int i = 0; i < state.Pieces.Count; i++)
        {
            Piece p = state.Pieces[i];
            alive.Add(p.Id);

            Sprite art = ArtFor(p);
            Sprite frame = FrameFor(p);

            if (!pieceViews.TryGetValue(p.Id, out SpriteRenderer sr))
            {
                var go = new GameObject($"Piece {p.Id} {p.Type}");
                go.transform.SetParent(transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = art == null ? circleSprite : art;
                sr.sortingOrder = 3;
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
                float longest = Mathf.Max(art.bounds.size.x, art.bounds.size.y);
                float target = frame != null
                    ? hexWidth * frameFill * (p.IsMerged ? 0.92f : 0.80f)
                    : hexWidth * (p.IsMerged ? pieceFill + 0.1f : pieceFill);
                sr.transform.localScale = Vector3.one * (target / longest);
                c = Color.white;
            }
            if (p.Summoned) c.a = 0.55f;
            sr.color = c;

            SyncFrame(p, frame, hexWidth * frameFill);
            SyncHpBar(p, hexWidth);
        }

        var dead = new List<int>();
        foreach (var kv in pieceViews)
            if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
        for (int i = 0; i < dead.Count; i++)
        {
            if (animHold.Contains(dead[i])) continue;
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

    void EnsureStyles()
    {
        if (labelStyle != null) return;

        labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false };
        labelStyle.normal.textColor = Color.white;

        rightStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight };

        titleStyle = new GUIStyle(labelStyle) { fontSize = 17, fontStyle = FontStyle.Bold };

        smallStyle = new GUIStyle(labelStyle) { fontSize = 12 };
        powerButtonStyle = new GUIStyle(smallStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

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
        //DrawCornerPanel(s, Owner.P1, panel1View, panel1Center);
        //DrawCornerPanel(s, Owner.P2, panel2View, panel2Center);
        //DrawTopBar(W);
        //DrawRightPanel(W, H);
        GUI.enabled = !PauseMenu.IsPaused;
        DrawHandBar(W, H);
        GUI.enabled = true;

        Outcome outcome = Rules.GetOutcome(state);
        if (outcome != Outcome.Ongoing) DrawGameOver(W, H, outcome);
    }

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

    GUIStyle rowStyle, chipStyle;

    string TopBarName(Owner o) =>
        o == Owner.P2 && player2IsRandomBot ? "Bot" : PlayerName(o);

    void DrawTopBar(float W)
    {
        if (rowStyle == null)
        {
            rowStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleLeft, fontSize = 14 };
            chipStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 13, fontStyle = FontStyle.Bold };
        }

        DrawRect(new Rect(0, 0, W, TopBarH), BarColor);
        DrawPlayerRow(W, 2f, Owner.P2);
        DrawPlayerRow(W, 32f, Owner.P1);
        DrawRect(new Rect(0, 31f, W, 1f), new Color(1f, 1f, 1f, 0.08f));

        int round = Mathf.Min(state.Me.TurnsTaken + 1, state.TurnLimit);
        GUI.Label(new Rect(W - 130, 4, 120, 56), $"Round {round} of {state.TurnLimit}",
            new GUIStyle(rightStyle) { alignment = TextAnchor.MiddleRight });
    }

    void DrawText(Rect r, string text, Color c, GUIStyle st)
    {
        Color old = st.normal.textColor;
        st.normal.textColor = c;
        GUI.Label(r, text, st);
        st.normal.textColor = old;
    }

    void DrawPlayerRow(float W, float y, Owner o)
    {
        PlayerState p = state.Player(o);
        bool active = state.Current == o && Rules.GetOutcome(state) == Outcome.Ongoing;
        Color team = o == Owner.P1 ? P1Color : P2Color;
        var dim = new Color(1f, 1f, 1f, 0.45f);
        var ready = new Color(0.55f, 0.95f, 0.65f);
        float h = 28f;

        if (active) DrawRect(new Rect(0, y, W - 140, h), new Color(team.r, team.g, team.b, 0.22f));
        DrawRect(new Rect(0, y, 6f, h), team);

        DrawText(new Rect(16, y, 100, h), TopBarName(o), active ? Color.white : dim, rowStyle);

        DrawText(new Rect(120, y, 60, h), "Elixir", dim, rowStyle);
        DrawText(new Rect(172, y, 40, h), p.Elixir.ToString(), ElixirColor, rowStyle);

        bool zr = p.ZapCooldown <= 0, hr = p.HealCooldown <= 0;
        DrawText(new Rect(225, y, 100, h), zr ? "Zap  ready" : "Zap  " + p.ZapCooldown + " turns", zr ? ready : dim, rowStyle);
        DrawText(new Rect(335, y, 110, h), hr ? "Heal  ready" : "Heal  " + p.HealCooldown + " turns", hr ? ready : dim, rowStyle);

        DrawText(new Rect(460, y, 50, h), "Hand", dim, rowStyle);
        float x = 505f;
        for (int i = 0; i < p.Hand.Count; i++)
        {
            DrawChip(new Rect(x, y + 3f, 24f, 22f), Initial(p.Hand[i]), false);
            x += 28f;
        }

        DrawText(new Rect(x + 14f, y, 50, h), "Next", dim, rowStyle);
        DrawChip(new Rect(x + 56f, y + 3f, 24f, 22f), Initial(p.Queue[0]), true);

        if (o == Owner.P2 && player2IsRandomBot && useOpponentModel && opponentModel.Observations > 0 && W > 960f)
        {
            string read = $"Bot reads you as: {opponentModel.MostLikely} {opponentModel.Confidence * 100:F0}%";
            DrawText(new Rect(x + 100f, y, 260, h), read, new Color(0.95f, 0.8f, 0.3f), rowStyle);
        }
    }

    void DrawChip(Rect r, string letter, bool faded)
    {
        DrawRect(r, faded ? new Color(0.22f, 0.25f, 0.34f) : new Color(0.32f, 0.38f, 0.55f));
        DrawText(r, letter, faded ? new Color(1f, 1f, 1f, 0.6f) : Color.white, chipStyle);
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
        PlayerState me = state.Me;
        bool ongoing = Rules.GetOutcome(state) == Outcome.Ongoing;
        bool humanTurn = ongoing && !IsBotTurn() && !Busy;

        const float cardLift = 10f;
        const float nextWidthRatio = 0.8f;
        const float meterGap = 12f;
        const float meterWidth = 54f;
        const float nextGap = 22f;
        const float powerGap = 8f;
        const float powerSize = 48f;
        float y1 = H - BottomBarH + 34f;
        const float meterHeight = 106f;
        float aspect = cardTemplate != null ? (float)cardTemplate.width / cardTemplate.height : 140f / meterHeight;
        int cardCount = me.Hand.Count;
        float fanStride = Mathf.Max(0, cardCount - 1) * 0.83f;
        float fixedWidth = nextGap + meterGap + meterWidth + 3f * (powerSize + powerGap);
        float cardW = Mathf.Min(120f * aspect, (W - fixedWidth - 24f) / (fanStride + 1f + nextWidthRatio));
        float cardH = cardW / aspect;
        float fanWidth = cardW * (fanStride + 1f);
        float groupWidth = fanWidth + cardW * nextWidthRatio + fixedWidth;
        float groupLeft = (W - groupWidth) / 2f;
        if (ongoing)
            DrawHandTurnTimer(new Rect(groupLeft, H - BottomBarH - 18f, 132f, 26f),
                useMeter && humanTurn);
        var fanCenter = new Vector2(groupLeft + fanWidth / 2f, H - 87f);
        var cardRect = new Rect(-cardW / 2f, -cardH / 2f, cardW, cardH);
        int selectedIndex = mode == Mode.Deploy ? selectedHandIndex : -1;

        EventType eventType = Event.current.type;
        int hoveredIndex = -1;
        Vector2 mousePosition = PauseMenu.IsPaused ? new Vector2(-9999f, -9999f) : Event.current.mousePosition;
        // The cards on the right are painted on top where the fan overlaps.
        for (int i = cardCount - 1; i >= 0; i--)
        {
            Matrix4x4 pose = HandCardPose(fanCenter, cardW, i, cardCount, 0f);
            bool raised = i == selectedIndex || i == hoveredHandIndex;
            if (raised)
            {
                Matrix4x4 raisedPose = HandCardPose(fanCenter, cardW, i, cardCount, cardLift);
                if (cardRect.Contains(raisedPose.inverse.MultiplyPoint3x4(mousePosition)))
                {
                    hoveredIndex = i;
                    break;
                }
            }
            if (cardRect.Contains(pose.inverse.MultiplyPoint3x4(mousePosition)))
            {
                hoveredIndex = i;
                break;
            }
        }
        hoveredHandIndex = hoveredIndex;

        Matrix4x4 handMatrix = GUI.matrix;
        bool repaint = eventType == EventType.Repaint;
        for (int i = 0; i < cardCount; i++)
        {
            PieceType card = me.Hand[i];
            int cost = PieceStats.Get(card).Cost;
            bool selected = i == selectedIndex;
            bool enabled = humanTurn && cost <= me.Elixir;
            float lift = selected || i == hoveredIndex ? cardLift : 0f;
            if (repaint)
            {
                GUI.matrix = handMatrix * HandCardPose(fanCenter, cardW, i, cardCount, lift);
                if (cardTemplate == null)
                {
                    Color oldColor = GUI.color;
                    Color oldBackground = GUI.backgroundColor;
                    if (!enabled) GUI.color *= new Color(1f, 1f, 1f, 0.55f);
                    if (selected) GUI.backgroundColor = SelectedColor;
                    GUI.skin.button.Draw(cardRect, new GUIContent($"{card}\n{cost} elixir"),
                        i == hoveredIndex, false, false, false);
                    GUI.backgroundColor = oldBackground;
                    GUI.color = oldColor;
                }
                else
                {
                    DrawCardImage(cardRect, card, enabled, selected);
                }
                GUI.matrix = handMatrix;
            }

            // Capture the mouse until release so crossing into another card cancels the click.
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            Event input = Event.current;
            bool canPress = GUI.enabled && enabled && i == hoveredIndex;
            if (input.GetTypeForControl(controlId) == EventType.MouseDown &&
                input.button == 0 && canPress && GUIUtility.hotControl == 0)
            {
                GUIUtility.hotControl = controlId;
                input.Use();
            }
            else if (input.GetTypeForControl(controlId) == EventType.MouseUp &&
                input.button == 0 && GUIUtility.hotControl == controlId)
            {
                GUIUtility.hotControl = 0;
                input.Use();
                if (canPress) OnCardPressed(i);
            }
        }

        var next = new Rect(groupLeft + fanWidth + nextGap, y1, cardW * nextWidthRatio, cardH);
        if (cardTemplate == null)
        {
            GUI.Box(next, $"Next\n{me.Queue[0]}");
        }
        else
        {
            GUI.Label(new Rect(next.x, next.y - 22f, next.width, 22f), "Next", smallStyle);
            DrawCardImage(new Rect(next.x, next.y, next.width, cardH * nextWidthRatio), me.Queue[0]);
        }
        var meter = new Rect(next.xMax + meterGap, next.y, meterWidth, meterHeight);
        DrawElixirMeter(meter, me.Elixir);

        var power = new Rect(meter.xMax + powerGap, meter.center.y - powerSize / 2f, powerSize, powerSize);
        float powerLeft = power.x;
        string zapStatus = PowerStatus(humanTurn, me.Elixir, GameConfig.ZapCost, me.ZapCooldown,
            MoveKind.Zap, "No enemy within zap range.");
        bool zapHovered = DrawPowerButton(power, "Zap", GameConfig.ZapCost, zapButtonArt, new Color(0.39f, 0.19f, 0.68f),
            zapStatus == null, mode == Mode.Zap, Mode.Zap);
        power.x += powerSize + powerGap;
        power.y -= 12f;
        string healStatus = PowerStatus(humanTurn, me.Elixir, GameConfig.HealCost, me.HealCooldown,
            MoveKind.Heal, "No damaged friendly piece.");
        bool healHovered = DrawPowerButton(power, "Heal", GameConfig.HealCost, healButtonArt, new Color(0.13f, 0.43f, 0.28f),
            healStatus == null, mode == Mode.Heal, Mode.Heal);
        power.x += powerSize + powerGap;
        power.y += 12f;
        string mergeStatus = PowerStatus(humanTurn, me.Elixir, GameConfig.MergeCost, 0,
            MoveKind.Merge, "No eligible adjacent pair adds movement.");
        bool mergeHovered = DrawPowerButton(power, "Merge", GameConfig.MergeCost, mergeButtonArt, new Color(0.22f, 0.34f, 0.57f),
            mergeStatus == null, mode == Mode.MergeFirst || mode == Mode.MergeSecond, Mode.MergeFirst);

        var pass = new Rect(powerLeft, power.yMax + 7f, power.xMax - powerLeft, 24f);
        if (ActionButton(pass, "Pass", humanTurn && HasLegal(MoveKind.Pass), false))
            Play(Move.Pass());

        string status = zapHovered ? zapStatus : healHovered ? healStatus : mergeHovered ? mergeStatus : null;
        if (status != null)
        {
            float statusWidth = powerButtonStyle.CalcSize(new GUIContent(status)).x + 12f;
            var hint = new Rect(Mathf.Clamp(power.xMax - statusWidth, 0f, W - statusWidth),
                pass.yMax + 4f, statusWidth, 22f);
            DrawRect(hint, BarColor);
            GUI.Label(hint, status, powerButtonStyle);
        }
    }

    void DrawHandTurnTimer(Rect area, bool showCountdown)
    {
        string text = $"{PlayerName(state.Current)}'s turn";
        if (showCountdown)
        {
            float total = Rules.MeterSeconds(state);
            float remaining = Mathf.Clamp(turnDeadline - Time.time, 0f, total);
            text += $"  {Mathf.CeilToInt(remaining)}s";
            var track = new Rect(area.x + 5f, area.yMax - 7f, area.width - 10f, 3f);
            DrawRect(track, EmptySegColor);
            track.width *= remaining / total;
            DrawRect(track, remaining < 4f ? AttackColor : SelectedColor);
        }
        DrawText(new Rect(area.x, area.y, area.width, 18f), text, BarColor, powerButtonStyle);
    }

    string PowerStatus(bool humanTurn, int elixir, int cost, int cooldown, MoveKind kind, string noTarget)
    {
        if (!humanTurn) return "Wait until you can act.";
        if (elixir < cost) return $"Requires {cost} elixir.";
        if (cooldown > 0) return $"Cooldown: {cooldown} turn{(cooldown == 1 ? "" : "s")}.";
        return HasLegal(kind) ? null : noTarget;
    }

    bool DrawPowerButton(Rect bounds, string label, int cost, Texture2D art, Color fill, bool enabled, bool selected, Mode powerMode)
    {
        Event input = Event.current;
        float radius = bounds.width / 2f;
        bool hovered = !PauseMenu.IsPaused && (input.mousePosition - bounds.center).sqrMagnitude <= radius * radius;
        bool interactive = GUI.enabled && enabled;
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        switch (input.GetTypeForControl(controlId))
        {
            case EventType.MouseDown:
                if (input.button == 0 && hovered && interactive && GUIUtility.hotControl == 0)
                {
                    GUIUtility.hotControl = controlId;
                    input.Use();
                }
                break;
            case EventType.MouseUp:
                if (input.button == 0 && GUIUtility.hotControl == controlId)
                {
                    GUIUtility.hotControl = 0;
                    input.Use();
                    if (hovered && interactive)
                    {
                        if (selected) ClearSelection();
                        else ToggleMode(powerMode);
                    }
                }
                break;
            case EventType.Repaint:
                Color oldColor = GUI.color;
                Color opacity = interactive ? Color.white : new Color(1f, 1f, 1f, 0.48f);
                if (art != null)
                {
                    if (selected)
                    {
                        GUI.color = oldColor * opacity * SelectedColor;
                        GUI.DrawTexture(new Rect(bounds.x - 2f, bounds.y - 2f, bounds.width + 4f, bounds.height + 4f),
                            circleSprite.texture);
                    }
                    float brightness = interactive && !hovered && !selected ? 0.9f : 1f;
                    GUI.color = oldColor * opacity * new Color(brightness, brightness, brightness);
                    GUI.DrawTexture(bounds, art, ScaleMode.ScaleToFit, true);

                    var badge = new Rect(bounds.xMax - 15f, bounds.yMax - 15f, 15f, 15f);
                    GUI.color = oldColor * opacity * BarColor;
                    GUI.DrawTexture(badge, circleSprite.texture);
                    GUI.color = oldColor * opacity;
                    powerButtonStyle.Draw(badge, new GUIContent(cost.ToString()), false, false, false, false);
                    GUI.color = oldColor;
                    break;
                }

                GUI.color = oldColor * opacity * (selected ? SelectedColor : BarColor);
                GUI.DrawTexture(bounds, circleSprite.texture);
                var inside = new Rect(bounds.x + 2f, bounds.y + 2f, bounds.width - 4f, bounds.height - 4f);
                Color face = hovered && interactive ? Color.Lerp(fill, Color.white, 0.15f) : fill;
                GUI.color = oldColor * opacity * face;
                GUI.DrawTexture(inside, circleSprite.texture);
                GUI.color = oldColor * opacity;
                powerButtonStyle.Draw(bounds, new GUIContent($"{label}\n{cost}"), false, false, false, false);
                GUI.color = oldColor;
                break;
        }
        return hovered;
    }

    static Matrix4x4 HandCardPose(Vector2 fanCenter, float cardWidth, int index, int count, float lift)
    {
        float slot = index - (count - 1) / 2f;
        float fanPosition = count > 1 ? slot * 2f / (count - 1) : 0f;
        Vector2 center = fanCenter + new Vector2(slot * cardWidth * 0.83f, 10f * fanPosition * fanPosition - lift);
        return Matrix4x4.TRS(center, Quaternion.Euler(0f, 0f, 16f * fanPosition), Vector3.one);
    }

    void DrawCardImage(Rect card, PieceType piece, bool enabled = true, bool selected = false)
    {
        if (Event.current.type != EventType.Repaint) return;

        if (cardTextStyle == null)
            cardTextStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        if (selected)
            DrawRect(new Rect(card.x - 2f, card.y - 2f, card.width + 4f, card.height + 4f), SelectedColor);

        Color oldColor = GUI.color;
        if (!enabled) GUI.color *= new Color(1f, 1f, 1f, 0.55f);
        GUI.DrawTexture(card, cardTemplate);

        // The coordinates are measured from the top left of CardTemplate.png.
        Rect name = CardRegion(card, 50, 115, 402, 83);
        cardTextStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(name.height * 0.85f));
        DrawText(name, piece.ToString(), Color.white, cardTextStyle);

        Rect cost = CardRegion(card, 398, 21, 84, 84);
        cardTextStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(cost.height * 0.72f));
        DrawText(cost, PieceStats.Get(piece).Cost.ToString(), Color.black, cardTextStyle);

        Rect art = CardRegion(card, 62, 220, 377, 420);
        Sprite sprite = ArtFor(piece, Owner.P1) ?? ArtFor(piece, Owner.P2);
        if (sprite != null)
        {
            Rect source = sprite.rect;
            Texture2D texture = sprite.texture;
            float scale = Mathf.Min(art.width / source.width, art.height / source.height);
            Vector2 size = source.size * scale;
            var destination = new Rect(art.center - size / 2f, size);
            var uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            GUI.DrawTextureWithTexCoords(destination, texture, uv);
        }
        GUI.color = oldColor;
    }

    static Rect CardRegion(Rect card, float x, float y, float width, float height)
    {
        float scaleX = card.width / 501f;
        float scaleY = card.height / 702f;
        return new Rect(card.x + x * scaleX, card.y + y * scaleY, width * scaleX, height * scaleY);
    }

    void DrawElixirMeter(Rect area, int elixir)
    {
        float containerWidth = elixirContainer != null
            ? area.height * elixirContainer.width / elixirContainer.height
            : 19f;
        var container = new Rect(area.x, area.y, containerWidth, area.height);
        GUI.Label(new Rect(area.x, area.y - 22f, area.width, 22f), "Elixir", smallStyle);
        if (elixirContainer != null)
            GUI.DrawTexture(container, elixirContainer, ScaleMode.StretchToFill, true);

        // Keep the liquid inside the rim and the rounded base of the artwork.
        float top = container.y + container.height * (5f / 321f);
        float bottom = container.y + container.height * (318f / 321f);
        float curveTop = container.y + container.height * (280f / 321f);
        float liquidTop = Mathf.Lerp(bottom, top, displayedElixirFill);
        float halfWidth = container.width * (37f / 80f);
        Color liquidColor = ElixirColor;
        liquidColor.a = elixirLiquidOpacity;
        if (liquidTop < curveTop)
            DrawElixirLiquid(new Rect(container.center.x - halfWidth, liquidTop, halfWidth * 2f, curveTop - liquidTop),
                container, liquidColor);

        const int curveRows = 16;
        float rowHeight = (bottom - curveTop) / curveRows;
        for (int i = 0; i < curveRows; i++)
        {
            float rowBottom = curveTop + (i + 1) * rowHeight;
            float rowTop = Mathf.Max(liquidTop, rowBottom - rowHeight);
            if (rowTop >= rowBottom) continue;

            float depth = (i + 1f) / curveRows;
            float rowHalfWidth = halfWidth * Mathf.Sqrt(1f - depth * depth * 0.94f);
            DrawElixirLiquid(new Rect(container.center.x - rowHalfWidth, rowTop, rowHalfWidth * 2f, rowBottom - rowTop),
                container, liquidColor);
        }

        float valueX = container.xMax + 4f;
        GUI.Label(new Rect(valueX, area.center.y - 11f, area.xMax - valueX, 22f), elixir.ToString(), smallStyle);
    }

    void DrawElixirLiquid(Rect fill, Rect container, Color color)
    {
        DrawRect(fill, color);
        if (elixirContainer == null || color.a <= 0f) return;

        // Tint only the submerged glass, preserving its highlights and graduation marks.
        var uv = new Rect((fill.x - container.x) / container.width, (container.yMax - fill.yMax) / container.height,
            fill.width / container.width, fill.height / container.height);
        Color oldColor = GUI.color;
        GUI.color *= new Color(0.89f, 0.12f, 1f, color.a);
        GUI.DrawTextureWithTexCoords(fill, elixirContainer, uv);
        GUI.color = oldColor;
    }

    void DrawGameOver(float W, float H, Outcome outcome)
    {
        float cx = W / 2f;
        float cy = (H - BottomBarH) / 2f;
        var box = new Rect(cx - 170f, cy - 70f, 340f, 190f);
        DrawRect(new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f), Color.black);
        DrawRect(box, PanelColor);

        string headline;
        if (outcome == Outcome.P1Wins) headline = "You win!";
        else if (outcome == Outcome.P2Wins) headline = "Bot wins!";
        else headline = "Draw";

        bool kingDown = state.KingOf(Owner.P1) == null || state.KingOf(Owner.P2) == null;
        string reason = kingDown ? "King destroyed" : "Turn limit reached";

        GUI.Label(new Rect(box.x + 15f, box.y + 12f, box.width - 30f, 30f), headline, titleStyle);
        GUI.Label(new Rect(box.x + 15f, box.y + 40f, box.width - 30f, 22f), reason, smallStyle);
        if (adaptiveNote.Length > 0)
            GUI.Label(new Rect(box.x + 15f, box.y + 62f, box.width - 30f, 22f), adaptiveNote, smallStyle);
        if (GUI.Button(new Rect(box.x + 15f, box.y + 86f, box.width - 30f, 36f), "Play again"))
            StartNewMatch();
        if (GUI.Button(new Rect(box.x + 15f, box.y + 132f, box.width - 30f, 36f), "Main menu"))
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene("MainMenu");
        }
    }
}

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