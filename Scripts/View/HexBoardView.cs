using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// 61-cell hex board (pointy top, horizontal rows) from Board.Radius.
// Player 1 is at the bottom (r = +Radius), Player 2 at the top (r = -Radius).
// It draws tiles, shows highlights on request, and reports clicks
// Never decides game rules: GameController does that.
public class HexBoardView : MonoBehaviour
{
    public enum TilePattern
    {
        ThreeShade,   // cell shade follows the 3-coloring 
        Random        // responsible for tile pattern colors
    } // HAVE TO CHANGE THIS, USING NEW SPRITES INSTEAD OF COLORS

    [Header("Tile sprites (all pointy-top hexes, cropped tight to the hex)")]
    [Tooltip("Fallback tile. Used when 'Neutral Tiles' is empty.")]
    [SerializeField] Sprite hexSprite;
    [Tooltip("One or more tiles for the middle of the board. Add 3 for a three-shade board.")]
    [SerializeField] Sprite[] neutralTiles;
    [SerializeField] TilePattern pattern = TilePattern.ThreeShade;
    [Tooltip("Optional. If set, Player 1's home cells use this sprite (untinted).")]
    [SerializeField] Sprite p1HomeTile;
    [Tooltip("Optional. If set, Player 2's home cells use this sprite (untinted).")]
    [SerializeField] Sprite p2HomeTile;
    [Tooltip("Optional white hex used for highlights. Leave empty to use a built-in one.")]
    [SerializeField] Sprite highlightSprite;
    [Tooltip("Tick this if your tile art has points on the LEFT and RIGHT (flat top and bottom). " +
             "The board is pointy-top, so the tiles are rotated a quarter turn to fit. " +
             "Also applies to a custom Highlight Sprite.")]
    [SerializeField] bool tilesAreFlatTop = false;

    [Header("Layout")]
    [SerializeField] float hexSize = 0.6f;                 // center-to-corner, world units
    [SerializeField, Range(0.8f, 1.05f)] float fill = 0.96f; // <1 leaves a thin gap between cells
    [SerializeField] float cameraMargin = 3f;            // empty space around the board

    [Header("Colors")]
    [SerializeField] Color backgroundColor = new Color(0.96f, 0.96f, 0.97f);
    [Tooltip("Tint on neutral tiles. Keep white to show your art untouched.")]
    [SerializeField] Color neutralColor = new Color(1f, 1f, 1f);
    [Tooltip("Tint on home cells that have NO dedicated home sprite. Set to white to disable.")]
    [SerializeField] Color p1HomeColor = new Color(0.86f, 0.90f, 0.98f);   // light blue
    [SerializeField] Color p2HomeColor = new Color(0.98f, 0.88f, 0.88f);   // light red
    [Tooltip("How strongly highlights (selection, moves, attacks) cover the tile art.")]
    [SerializeField, Range(0.1f, 1f)] float highlightAlpha = 0.55f;

    static readonly float Sqrt3 = Mathf.Sqrt(3f);

    readonly Dictionary<Hex, SpriteRenderer> cells = new Dictionary<Hex, SpriteRenderer>();
    readonly Dictionary<Hex, SpriteRenderer> highlights = new Dictionary<Hex, SpriteRenderer>();
    readonly HashSet<Hex> activeHighlights = new HashSet<Hex>();
    Sprite builtInHighlight;
    Camera cam;
    float lastAspect;

    public float HexSize => hexSize;
    public float BottomViewportInset { get; private set; }

    public void SetBottomViewportInset(float inset)
    {
        if (Mathf.Approximately(BottomViewportInset, inset) && Mathf.Approximately(cam.aspect, lastAspect))
            return;

        BottomViewportInset = inset;
        FitCamera();
    }

    // GameController event
    public System.Action<Hex> OnCellClicked;

    // Awake (not Start) so the board exists before any other script's Start runs.
    void Awake()
    {
        cam = Camera.main;
        BuildBoard();
        FitCamera();
    }

    // Building 

    static int ThreeShadeIndex(Hex h) => ((h.Q - h.R) % 3 + 3) % 3;

    static int HashIndex(Hex h) => unchecked((h.Q * 73856093) ^ (h.R * 19349663)) & 0x7fffffff;

    // when cell has its own dedicated sprite 
    bool HasDedicatedHomeTile(Hex h) =>
        (Board.IsHomeZone(Owner.P1, h) && p1HomeTile != null) ||
        (Board.IsHomeZone(Owner.P2, h) && p2HomeTile != null);

    Sprite NeutralTileFor(Hex h)
    {
        if (neutralTiles == null || neutralTiles.Length == 0) return hexSprite;
        int idx = pattern == TilePattern.ThreeShade ? ThreeShadeIndex(h) : HashIndex(h);
        Sprite s = neutralTiles[idx % neutralTiles.Length];
        return s != null ? s : hexSprite;
    }

    Sprite TileFor(Hex h)
    {
        if (Board.IsHomeZone(Owner.P1, h) && p1HomeTile != null) return p1HomeTile;
        if (Board.IsHomeZone(Owner.P2, h) && p2HomeTile != null) return p2HomeTile;
        return NeutralTileFor(h);
    }

    Color BaseColor(Hex h)
    {
        if (HasDedicatedHomeTile(h)) return Color.white;
        if (Board.IsHomeZone(Owner.P1, h)) return p1HomeColor;
        if (Board.IsHomeZone(Owner.P2, h)) return p2HomeColor;
        return neutralColor;
    }

    // Pointy-top hex is sqrt(3)*size wide and 2*size tall
    // Each sprite scaled by own width so tiles of different pixel sizes still line up
    // For a flat-top sprite the flat-to-flat distance is its HEIGHT (it gets rotated 90 degrees).
    float ScaleFor(Sprite s, bool flatTop) =>
        fill * Sqrt3 * hexSize / (flatTop ? s.bounds.size.y : s.bounds.size.x);

    static Quaternion TileRotation(bool flatTop) =>
        flatTop ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;

    void BuildBoard()
    {
        if (hexSprite == null && (neutralTiles == null || neutralTiles.Length == 0 || neutralTiles[0] == null))
        {
            Debug.LogError("HexBoardView: assign 'Hex Sprite' or at least one 'Neutral Tiles' sprite.");
            return;
        }
        if (hexSprite == null) hexSprite = neutralTiles[0];

        foreach (Hex h in Board.AllCells())
        {
            Sprite tile = TileFor(h);

            var go = new GameObject($"Hex {h.Q},{h.R}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = HexToLocal(h);
            go.transform.localScale = Vector3.one * ScaleFor(tile, tilesAreFlatTop);
            go.transform.localRotation = TileRotation(tilesAreFlatTop);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = tile;
            sr.sortingOrder = 0;
            sr.color = BaseColor(h);
            cells[h] = sr;
        }
    }

    // Fits the whole board in the camera for any window shape: uses whichever of
    // height or width is the tighter constraint.
    void FitCamera()
    {
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = backgroundColor;

        float boardHeight = (3f * Board.Radius + 2f) * hexSize;
        float boardWidth = (2f * Board.Radius + 1f) * Sqrt3 * hexSize;

        float sizeForHeight = (boardHeight / 2f + cameraMargin) / (1f - BottomViewportInset);
        float sizeForWidth = (boardWidth / 2f + cameraMargin) / cam.aspect;
        cam.orthographicSize = Mathf.Max(sizeForHeight, sizeForWidth);

        cam.transform.position = transform.position + new Vector3(0f, -cam.orthographicSize * BottomViewportInset, -10f);
        lastAspect = cam.aspect;
    }

    // Highlighting 

    // Show a colored highlight on a cell (select, move target, attack target)
    public void SetOverlay(Hex h, Color c)
    {
        SpriteRenderer sr = GetHighlight(h);
        if (sr == null) return;
        c.a = highlightAlpha;
        sr.color = c;
        sr.enabled = true;
        activeHighlights.Add(h);
    }

    public void ClearOverlays()
    {
        foreach (Hex h in activeHighlights)
            if (highlights.TryGetValue(h, out SpriteRenderer sr)) sr.enabled = false;
        activeHighlights.Clear();
    }

    // First use, only cells that actually get highlighted pay for one
    SpriteRenderer GetHighlight(Hex h)
    {
        if (highlights.TryGetValue(h, out SpriteRenderer existing)) return existing;
        if (!cells.ContainsKey(h)) return null;

        bool custom = highlightSprite != null;
        Sprite s = custom ? highlightSprite : BuiltInHighlight();
        bool flat = custom && tilesAreFlatTop;   // the built in highlight is always pointy top

        var go = new GameObject($"Highlight {h.Q},{h.R}");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = HexToLocal(h);
        go.transform.localScale = Vector3.one * ScaleFor(s, flat);
        go.transform.localRotation = TileRotation(flat);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = 1;   // above tiles (0), below pieces (2)
        sr.enabled = false;
        highlights[h] = sr;
        return sr;
    }

    // White pointy-top hexagon with a soft edge, generated in code
    Sprite BuiltInHighlight()
    {
        if (builtInHighlight != null) return builtInHighlight;

        const int w = 128;
        int hgt = Mathf.RoundToInt(w * 2f / Sqrt3);
        float radius = hgt / 2f;     // center-to-corner
        float apothem = w / 2f;      // center-to-flat-side

        var tex = new Texture2D(w, hgt, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < hgt; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - w / 2f);
                float dy = Mathf.Abs(y + 0.5f - hgt / 2f);
                float sideDist = apothem - dx;                                  // vertical flat sides
                float slantDist = (radius - dy - dx / Sqrt3) * (Sqrt3 / 2f);    // slanted edges
                float alpha = Mathf.Clamp01(Mathf.Min(sideDist, slantDist));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();

        builtInHighlight = Sprite.Create(tex, new Rect(0, 0, w, hgt), new Vector2(0.5f, 0.5f), w);
        return builtInHighlight;
    }

    // Coordinate conversion (keep all of it here) 

    Vector3 HexToLocal(Hex h) =>
        new Vector3(hexSize * Sqrt3 * (h.Q + h.R / 2f), -1.5f * hexSize * h.R, 0f);

    public Vector3 HexToWorld(Hex h) => transform.TransformPoint(HexToLocal(h));

    public Hex WorldToHex(Vector3 world)
    {
        Vector3 local = transform.InverseTransformPoint(world);
        float r = -local.y / (1.5f * hexSize);
        float q = local.x / (Sqrt3 * hexSize) - r / 2f;
        return HexRound(q, r);
    }

    // Round fractional axial coordinates to the nearest hex
    static Hex HexRound(float q, float r)
    {
        float x = q, z = r, y = -x - z;
        int rx = Mathf.RoundToInt(x);
        int ry = Mathf.RoundToInt(y);
        int rz = Mathf.RoundToInt(z);

        float dx = Mathf.Abs(rx - x), dy = Mathf.Abs(ry - y), dz = Mathf.Abs(rz - z);
        if (dx > dy && dx > dz) rx = -ry - rz;
        else if (dy > dz) ry = -rx - rz;
        else rz = -rx - ry;

        return new Hex(rx, rz);
    }

    // Input 

    void Update()
    {
        // Refit if the Game window changed shape.
        if (!Mathf.Approximately(cam.aspect, lastAspect)) FitCamera();

        if (!ClickedThisFrame(out Vector2 screenPos)) return;

        // Leave input in the bottom inset to the hand bar.
        Rect playArea = cam.pixelRect;
        playArea.yMin += playArea.height * BottomViewportInset;
        if (!playArea.Contains(screenPos)) return;

        Hex cell = WorldToHex(cam.ScreenToWorldPoint(screenPos));
        if (!Board.IsOnBoard(cell)) return;

        OnCellClicked?.Invoke(cell);
    }

    bool ClickedThisFrame(out Vector2 pos)
    {
#if ENABLE_INPUT_SYSTEM
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            pos = mouse.position.ReadValue();
            return true;
        }
#else
        if (Input.GetMouseButtonDown(0))
        {
            pos = Input.mousePosition;
            return true;
        }
#endif
        pos = default;
        return false;
    }
}
