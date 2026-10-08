using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Draws the 61-cell hex board (pointy-top, horizontal rows) from Board.Radius.
// Player 1 is at the bottom (r = +Radius), Player 2 at the top (r = -Radius).
// It only draws cells, tints them on request, and reports clicks.
// It never decides game rules: GameController does that.
public class HexBoardView : MonoBehaviour
{
    [Header("Assign in Inspector")]
    [SerializeField] Sprite hexSprite;   // pointy-top hex, e.g. HexSprite.png

    [Header("Layout")]
    [SerializeField] float hexSize = 0.6f;                 
    [SerializeField, Range(0.8f, 1f)] float fill = 0.96f;  
    [SerializeField] float cameraMargin = 0.5f;          

    [Header("Colors")]
    [SerializeField] Color backgroundColor = new Color(0.96f, 0.96f, 0.97f);
    [SerializeField] Color neutralColor = new Color(1f, 1f, 1f);
    [SerializeField] Color p1HomeColor = new Color(0.86f, 0.90f, 0.98f);   
    [SerializeField] Color p2HomeColor = new Color(0.98f, 0.88f, 0.88f);   

    static readonly float Sqrt3 = Mathf.Sqrt(3f);

    readonly Dictionary<Hex, SpriteRenderer> cells = new Dictionary<Hex, SpriteRenderer>();
    readonly Dictionary<Hex, Color> overlays = new Dictionary<Hex, Color>();
    Camera cam;
    float lastAspect;

    public float HexSize => hexSize;

    public System.Action<Hex> OnCellClicked;

    void Awake()
    {
        cam = Camera.main;
        BuildBoard();
        FitCamera();
    }

    Color BaseColor(Hex h)
    {
        if (Board.IsHomeZone(Owner.P1, h)) return p1HomeColor;
        if (Board.IsHomeZone(Owner.P2, h)) return p2HomeColor;
        return neutralColor;
    }

    Color CellColor(Hex h) => overlays.TryGetValue(h, out Color c) ? c : BaseColor(h);

    void BuildBoard()
    {
        // A pointy-top hex is sqrt(3)*size wide and 2*size tall.
        float scale = fill * Sqrt3 * hexSize / hexSprite.bounds.size.x;

        foreach (Hex h in Board.AllCells())
        {
            var go = new GameObject($"Hex {h.Q},{h.R}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = HexToLocal(h);
            go.transform.localScale = Vector3.one * scale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = hexSprite;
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

        float sizeForHeight = boardHeight / 2f + cameraMargin;
        float sizeForWidth = (boardWidth / 2f + cameraMargin) / cam.aspect;
        cam.orthographicSize = Mathf.Max(sizeForHeight, sizeForWidth);

        cam.transform.position = transform.position + new Vector3(0f, 0f, -10f);
        lastAspect = cam.aspect;
    }

    // ---------- Highlighting ----------

    // Tint a cell (move targets, attack targets, selection...). Overlays win over base colors.
    public void SetOverlay(Hex h, Color c)
    {
        overlays[h] = c;
        Paint(h);
    }

    public void ClearOverlays()
    {
        if (overlays.Count == 0) return;
        var keys = new List<Hex>(overlays.Keys);
        overlays.Clear();
        foreach (Hex h in keys) Paint(h);
    }

    void Paint(Hex h)
    {
        if (cells.TryGetValue(h, out SpriteRenderer sr)) sr.color = CellColor(h);
    }

    // ---------- Coordinate conversion (keep all of it here) ----------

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

    // Round fractional axial coordinates to the nearest hex.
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

    // ---------- Input ----------

    void Update()
    {
        // Refit if the Game window (or the camera's viewport) changed shape.
        if (!Mathf.Approximately(cam.aspect, lastAspect)) FitCamera();

        if (!ClickedThisFrame(out Vector2 screenPos)) return;

        // Clicks outside the board's viewport belong to the UI panels.
        if (!cam.pixelRect.Contains(screenPos)) return;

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