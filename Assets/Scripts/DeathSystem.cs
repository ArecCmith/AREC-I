using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class DeathSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public ProgressionSystem progression;
    public SaveSystem saveSystem;
    public Camera cam;
    public Material markerMaterial;   // Marker (Sprites/Default)

    [Header("O'yinchi")]
    public string playerName = "Sayyoh";

    [Header("Qayta tug'ilish")]
    [Range(0.1f, 1f)] public float respawnHealthPart = 0.5f;
    public float respawnFood = 40f;
    public float respawnWater = 40f;

    [Header("Yo'qotish qoidalari")]
    public int lossLevel1 = 50;
    [Range(0f, 1f)] public float loss1 = 0.1f;   // butunlay yo'qoladi
    [Range(0f, 1f)] public float drop1 = 0.1f;   // qopda qoladi
    public int lossLevel2 = 100;
    [Range(0f, 1f)] public float loss2 = 0.2f;
    [Range(0f, 1f)] public float drop2 = 0.2f;
    public float bagLifeDays = 30f;
    public int maxTokens = 30;

    static readonly string[] Countable = { "food", "drink", "med", "ammo", "misc" };

    class Token
    {
        public int cell;
        public float day;
        public string date, cause, name;
        public int level;
        public Transform marker;
    }

    bool hasBag;
    int bagCell = -1;
    string bagItems = "";
    float bagDay;
    bool deathDone;
    bool pickupArmed;
    string lastLossNote = "";
    Transform bagMarker;
    readonly List<Token> tokens = new List<Token>();
    GameObject popup;
    Text popupText;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (travel != null) travel.TapHook = TryTapToken;
        BuildPopup();
    }

    void OnDestroy()
    {
        if (travel != null && travel.TapHook == (Func<Vector3, bool>)TryTapToken) travel.TapHook = null;
    }

    void Update()
    {
        if (travel == null || stats == null || inventory == null) return;

        if (stats.IsDead)
        {
            if (!deathDone)
            {
                deathDone = true;
                ApplyDeath();
                if (saveSystem != null) saveSystem.Save(false);
            }
            return;
        }
        deathDone = false;

        float s = cam != null ? cam.orthographicSize * 0.04f : 1f;
        if (bagMarker != null) bagMarker.localScale = Vector3.one * s * 1.1f;
        foreach (var t in tokens) if (t.marker != null) t.marker.localScale = Vector3.one * s;

        if (!hasBag) return;
        if (travel.Days - bagDay > bagLifeDays)
        {
            RemoveBag();
            travel.SetMessage("O'lja qopingiz yo'qoldi: juda uzoq qolib ketdi");
            return;
        }
        if (!pickupArmed && travel.PlayerCell != bagCell) pickupArmed = true;
        if (pickupArmed && !travel.IsMoving && !travel.locked && travel.PlayerCell == bagCell) PickUp();
    }

    void ApplyDeath()
    {
        int lvl = progression != null ? progression.Level : 1;
        string cause = string.IsNullOrEmpty(stats.lastDamageSource) ? "Noma'lum" : stats.lastDamageSource;
        AddToken(travel.PlayerCell, travel.Days, lvl, cause, DateTime.Now.ToString("yyyy-MM-dd"), playerName);
        Debug.Log("Halokat qayd etildi: " + cause + ", daraja " + lvl);

        float lossP = 0f, dropP = 0f;
        if (lvl >= lossLevel2) { lossP = loss2; dropP = drop2; }
        else if (lvl >= lossLevel1) { lossP = loss1; dropP = drop1; }
        if (lossP <= 0f && dropP <= 0f)
        {
            lastLossNote = lossLevel1 + "-darajagacha narsalar yo'qolmaydi.";
            return;
        }

        int lost = 0, dropped = 0;
        var bag = new List<string>();
        foreach (var part in inventory.SaveString().Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv.Length < 2) continue;
            int n;
            if (!int.TryParse(kv[1], out n) || n <= 0) continue;
            var d = ItemDatabase.Get(kv[0].Trim());
            if (d == null || Array.IndexOf(Countable, d.type) < 0) continue;

            int l = Mathf.Min(n, Mathf.CeilToInt(n * lossP));
            int dr = Mathf.Min(n - l, Mathf.CeilToInt(n * dropP));
            if (l + dr <= 0) continue;
            inventory.Remove(d.id, l + dr);
            lost += l;
            dropped += dr;
            if (dr > 0) bag.Add(d.id + ":" + dr);
        }

        if (bag.Count > 0)
        {
            hasBag = true;
            bagCell = travel.PlayerCell;
            bagItems = string.Join(";", bag);
            bagDay = travel.Days;
            pickupArmed = false;
            ShowBag();
        }
        lastLossNote = lost + " ta narsa yo'qoldi" +
                       (dropped > 0 ? ", " + dropped + " tasi halok bo'lgan joyda qoldi (qizil belgi)." : ".");
    }

    public void Respawn()
    {
        if (stats == null || !stats.IsDead) return;

        int cell = travel.PlayerCell;
        float lat = cell / 360 + 0.5f - 90f;
        float lon = cell % 360 + 0.5f - 180f;
        PlaceDef best = null;
        float bestD = float.MaxValue;
        foreach (var p in PlaceDatabase.All)
        {
            if (p.type != "city" && p.type != "landmark") continue;
            float d = PlaceDatabase.DistanceKm(lat, lon, p.lat, p.lon);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }
        }

        stats.LoadState(stats.maxHealth * respawnHealthPart, respawnFood, respawnWater, false);
        stats.energy = Mathf.Max(stats.energy, stats.maxEnergy * 0.5f);
        if (best != null) travel.Teleport(best.lat, best.lon);
        deathDone = false;
        stats.lastDamageSource = "";
        pickupArmed = hasBag && travel.PlayerCell != bagCell;

        string where = best != null ? best.name : "yaqin joy";
        travel.SetMessage("Siz " + where + " yaqinida o'zingizga keldingiz. " + lastLossNote);
    }
    // ---------- qop ----------

    void PickUp()
    {
        var found = new List<string>();
        foreach (var part in bagItems.Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv.Length < 2) continue;
            int n;
            if (!int.TryParse(kv[1], out n)) continue;
            var d = ItemDatabase.Get(kv[0].Trim());
            if (d == null) continue;
            inventory.Add(d.id, n);
            found.Add(d.name + " x" + n);
        }
        RemoveBag();
        travel.SetMessage("O'lja qopingizni topdingiz! " + string.Join(", ", found));
    }

    void ShowBag()
    {
        if (bagMarker == null) bagMarker = MakeMarker("LootBag", new Color(0.65f, 0.1f, 0.1f), 10, bagCell);
        bagMarker.gameObject.SetActive(true);
        bagMarker.position = travel.CellWorldPos(bagCell) + new Vector3(0f, 0f, 0.05f);
    }

    void RemoveBag()
    {
        hasBag = false;
        bagCell = -1;
        bagItems = "";
        if (bagMarker != null) bagMarker.gameObject.SetActive(false);
    }

    // ---------- jetonlar ----------

    Transform MakeMarker(string n, Color col, int order, int cell)
    {
        var go = new GameObject(n);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = UiKit.Circle;
        sr.color = col;
        sr.sortingOrder = order;
        if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
        go.transform.position = travel.CellWorldPos(cell) + new Vector3(0f, 0f, 0.08f);
        return go.transform;
    }

    void AddToken(int cell, float day, int lvl, string cause, string date, string name)
    {
        var t = new Token { cell = cell, day = day, level = lvl, cause = cause, date = date, name = name };
        t.marker = MakeMarker("DeathToken", new Color(0.72f, 0.72f, 0.7f), 9, cell);
        tokens.Add(t);
        while (tokens.Count > maxTokens)
        {
            if (tokens[0].marker != null) Destroy(tokens[0].marker.gameObject);
            tokens.RemoveAt(0);
        }
    }

    bool TryTapToken(Vector3 w)
    {
        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            var t = tokens[i];
            if (t.marker == null) continue;
            Vector3 p = t.marker.position;
            float r = t.marker.localScale.x * 0.6f;
            float dx = w.x - p.x, dy = w.y - p.y;
            if (dx * dx + dy * dy <= r * r)
            {
                ShowPopup(t);
                return true;
            }
        }
        return false;
    }

    void BuildPopup()
    {
        var canvas = UiKit.MakeCanvas("DeathTokenUI", 22);
        var panel = UiKit.NewImage("TokenPanel", canvas.transform, UiKit.PanelColor, null);
        UiKit.PlaceFixed(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 380f));

        var title = UiKit.NewText("Title", panel.transform, 40, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -80f), new Vector2(-20f, -10f));
        title.text = "Halokat joyi";

        popupText = UiKit.NewText("Info", panel.transform, 30, TextAnchor.UpperLeft);
        UiKit.Place(popupText.rectTransform, Vector2.zero, Vector2.one, new Vector2(40f, 110f), new Vector2(-40f, -90f));

        Image cb;
        UiKit.MakeButton(panel.transform, "Yopish", () => popup.SetActive(false), 34, out cb);
        UiKit.Place(cb.rectTransform, new Vector2(0.25f, 0f), new Vector2(0.75f, 0f), new Vector2(0f, 20f), new Vector2(0f, 100f));

        popup = panel.gameObject;
        popup.SetActive(false);
    }

    void ShowPopup(Token t)
    {
        popupText.text = "Kim: " + t.name + " (" + t.level + "-daraja)\n" +
                         "Qachon: " + (Mathf.FloorToInt(t.day) + 1) + "-kun (" + t.date + ")\n" +
                         "Sabab: " + t.cause;
        popup.SetActive(true);
    }

    // ---------- saqlash ----------

    static string Clean(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace("|", " ").Replace("~", " ");
    }

    public void GetSave(out int cell, out string items, out float day, out string tokenData, out bool done)
    {
        cell = hasBag ? bagCell : -1;
        items = hasBag ? bagItems : "";
        day = bagDay;
        done = deathDone;
        var parts = new List<string>();
        foreach (var t in tokens)
            parts.Add(string.Join("|", t.cell.ToString(), t.day.ToString(CultureInfo.InvariantCulture),
                                  Clean(t.date), Clean(t.cause), t.level.ToString(), Clean(t.name)));
        tokenData = string.Join("~", parts);
    }

    public void LoadSave(int cell, string items, float day, string tokenData, bool done)
    {
        hasBag = cell >= 0 && !string.IsNullOrEmpty(items);
        bagCell = hasBag ? cell : -1;
        bagItems = hasBag ? items : "";
        bagDay = day;
        deathDone = done;
        if (hasBag)
        {
            ShowBag();
            pickupArmed = travel.PlayerCell != bagCell;
        }
        else if (bagMarker != null) bagMarker.gameObject.SetActive(false);

        foreach (var t in tokens) if (t.marker != null) Destroy(t.marker.gameObject);
        tokens.Clear();
        if (string.IsNullOrEmpty(tokenData)) return;
        foreach (var e in tokenData.Split('~'))
        {
            string[] f = e.Split('|');
            if (f.Length < 6) continue;
            int c, lvl;
            float dday;
            int.TryParse(f[0], out c);
            float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out dday);
            int.TryParse(f[4], out lvl);
            AddToken(c, dday, lvl, f[3], f[2], f[5]);
        }
    }
}