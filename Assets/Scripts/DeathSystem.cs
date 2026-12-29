using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class DeathSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public ProgressionSystem progression;
    public SaveSystem saveSystem;
    public Camera cam;
    public Material markerMaterial;   // ishlatilmaydi (har bir rasm o'z materialida)
    public DeathTokenWindow window;

    [Header("O'yinchi")]
    public string playerName = "Sayyoh";

    [Header("Qayta tug'ilish")]
    [Range(0.1f, 1f)] public float respawnHealthPart = 0.5f;
    public float respawnFood = 40f;
    public float respawnWater = 40f;
    public float lairGapKm = 15f;       // boss ini chetidan shuncha km ichidagi shaharda tirilmaydi

    [Header("Yo'qotish qoidalari")]
    public int lossLevel1 = 50;
    [Range(0f, 1f)] public float loss1 = 0.1f;   // butunlay yo'qoladi
    [Range(0f, 1f)] public float drop1 = 0.1f;   // qopda qoladi
    public int lossLevel2 = 100;
    [Range(0f, 1f)] public float loss2 = 0.2f;
    [Range(0f, 1f)] public float drop2 = 0.2f;
    public float bagLifeDays = 30f;

    [Header("Jeton va qop (km, o'zgarmaydi)")]
    public float tokenKm = 4f;          // jeton balandligi
    public float bagKm = 3f;            // qop balandligi
    public float mergeKm = 1f;          // shu radiusdagi o'limlar bitta jetonga yoziladi
    public float cityGapKm = 1f;        // shahar doirasidan va bir-biridan eng kam masofa
    public float hideHalfKm = 200f;     // ekran yarmi shundan katta bo'lsa yashiriladi
    public float bagHideHalfKm = 2500f; // qop uzoqdan ham ko'rinadi (GroundPiles bilan bir xil)
    [Range(0.01f, 0.15f)] public float bagMinScreen = 0.045f;
    public int tokenOrder = 7, bagOrder = 8;
    public float nearExtraKm = 2f;      // jeton/qop rasmi chetidan shuncha km ichida bo'lsa "ustida"

    static readonly string[] Countable = { "food", "drink", "med", "ammo", "misc" };

    class Token
    {
        public float lat, lon;
        public Vector3 pos;
        public readonly List<DeathEntry> entries = new List<DeathEntry>();   // eng yangisi boshida
        public Transform marker;
    }

    bool hasBag;
    int bagCell = -1;
    string bagItems = "";
    float bagDay;
    Vector3 bagPos;
    bool deathDone;
    bool pickupArmed;
    string lastLossNote = "";
    Transform bagMarker;
    GroundSystem groundRef;
    readonly List<Token> tokens = new List<Token>();
    readonly Dictionary<Texture, Material> mats = new Dictionary<Texture, Material>();
    bool shown = true;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (window == null) window = FindFirstObjectByType<DeathTokenWindow>();
        if (window == null) window = gameObject.AddComponent<DeathTokenWindow>();
        if (travel != null) travel.TapHook = TryTapToken;
    }

    void OnDestroy()
    {
        if (travel != null && travel.TapHook == (Func<Vector3, bool>)TryTapToken) travel.TapHook = null;
        foreach (var m in mats.Values) if (m != null) Destroy(m);
    }

    void Update()
    {
        if (travel == null || stats == null || inventory == null) return;

        // daraxtlar kabi: hajmi o'zgarmaydi, uzoqlashganda yashiriladi
        bool vis = cam != null && travel.mapQuad != null && cam.orthographicSize / Upk <= hideHalfKm;
        if (vis != shown)
        {
            shown = vis;
            foreach (var t in tokens) if (t.marker != null) t.marker.gameObject.SetActive(vis);
        }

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

        if (!hasBag) return;
        if (travel.Days - bagDay > bagLifeDays)
        {
            RemoveBag();
            travel.SetMessage("O'lja qopingiz yo'qoldi: juda uzoq qolib ketdi");
            return;
        }
        if (BagOpened)
        {
            if (groundRef == null) groundRef = FindFirstObjectByType<GroundSystem>();
            if (groundRef != null && !BagLeftOnGround(groundRef)) RemoveBag();   // hammasi olindi
        }

    }

    // qop belgisi yerda qolgan narsalar belgisi bilan bir xil: uzoqdan ham ko'rinadi.
    // Ochilgach ichidagilar yerga tushadi va ularning o'z belgisi chiqadi, shuning uchun bu yashiriladi
    void LateUpdate()
    {
        if (bagMarker == null || cam == null || travel == null || travel.mapQuad == null) return;
        float half = cam.orthographicSize;
        bool show = hasBag && !BagOpened && half / Upk <= bagHideHalfKm;
        if (bagMarker.gameObject.activeSelf != show) bagMarker.gameObject.SetActive(show);
        if (!show) return;
        var sr = bagMarker.GetComponent<SpriteRenderer>();
        float k = Mathf.Max(bagKm * Upk, half * 2f * bagMinScreen) / Mathf.Max(sr.sprite.bounds.size.y, 1e-4f);
        bagMarker.localScale = new Vector3(k, k, 1f);
    }

    void ApplyDeath()
    {
        int lvl = progression != null ? progression.Level : 1;
        string cause = string.IsNullOrEmpty(stats.lastDamageSource) ? "Noma'lum" : stats.lastDamageSource;
        var entry = new DeathEntry { name = GameSettings.PlayerName, cause = cause, date = DateTime.Now.ToString("dd.MM.yyyy HH:mm") };
        var tk = AddDeath(travel.MarkerPos, entry);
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
            bagPos = BagSpot(tk.pos);
            pickupArmed = false;
            ShowBag();
        }
        lastLossNote = lost + " ta narsa yo'qoldi" +
                       (dropped > 0 ? ", " + dropped + " tasi halok bo'lgan joy yaqinidagi qopda qoldi." : ".");
    }

    public void Respawn()
    {
        if (stats == null || !stats.IsDead || ScreenBlink.Busy) return;
        ScreenBlink.Play(DoRespawn);   // ko'z yumiladi, yangi joyda ochiladi
    }

    void DoRespawn()
    {
        if (stats == null || !stats.IsDead) return;

        float lat, lon;
        WorldToLatLon(travel.MarkerPos, out lat, out lon);
        CityInfo city = FindRespawnCity(lat, lon);

        stats.LoadState(stats.maxHealth * respawnHealthPart, respawnFood, respawnWater, false);
        stats.energy = Mathf.Max(stats.energy, stats.maxEnergy * 0.5f);
        string msg = "O'zingizga keldingiz. ";
        if (city != null)
        {
            travel.TeleportWorld(LatLonToWorld(city.lat, city.lon), city.lat, city.lon);
            int km = Mathf.RoundToInt(PlaceDatabase.DistanceKm(lat, lon, city.lat, city.lon));
            msg = "Sizni " + city.name + (city.size == 0 ? " qishlog'ida" : " shahrida") + " davolashdi" +
                  (km > 0 ? " (halok bo'lgan joydan " + km + " km). " : ". ");
        }
        else travel.Teleport(lat, lon);
        deathDone = false;
        stats.lastDamageSource = "";
        pickupArmed = hasBag && travel.PlayerCell != bagCell;
        travel.SetMessage(msg + lastLossNote);
    }

    // halok bo'lgan joyga eng yaqin aholi punkti (qishloq ham). Radiatsiya va boss inlari yonidagilar o'tkazib yuboriladi
    CityInfo FindRespawnCity(float lat, float lon)
    {
        CityInfo best = null, any = null;
        float bestD = float.MaxValue, anyD = float.MaxValue;
        var rad = RadiationSystem.Instance;
        float cos = Mathf.Cos(lat * Mathf.Deg2Rad);
        foreach (var c in CityData.All)
        {
            // 180-meridian atrofida ham to'g'ri: farq har doim qisqa tomondan
            float dx = Mathf.Repeat(c.lon - lon + 180f, 360f) - 180f, dy = c.lat - lat;
            dx *= Mathf.Lerp(cos, Mathf.Cos(c.lat * Mathf.Deg2Rad), 0.5f);
            float d = dx * dx + dy * dy;
            if (d < anyD) { anyD = d; any = c; }
            if (d >= bestD) continue;
            if (rad != null && rad.InZone(c.cell)) continue;
            if (NearLair(c.lat, c.lon)) continue;
            bestD = d;
            best = c;
        }
        return best ?? any;
    }

    bool NearLair(float lat, float lon)
    {
        var sys = BossLairSystem.Instance;
        if (sys == null) return false;
        foreach (var l in sys.Lairs)
            if (PlaceDatabase.DistanceKm(lat, lon, l.lat, l.lon) < l.radiusKm + lairGapKm) return true;
        return false;
    }

    // ---------- qop ----------

    // o'yinchi qop ustidami (qidiruv tugmasidagi belgi uchun)
    public bool BagHere()
    {
        if (!hasBag || travel == null || travel.mapQuad == null) return false;
        Vector3 mp = travel.MarkerPos;
        return ((Vector2)(mp - bagPos)).magnitude <= (bagKm * 0.5f + nearExtraKm) * Upk;
    }

    bool BagOpened { get { return bagItems.StartsWith("!"); } }

    // qidiruv oynasi birinchi ochilganda: qopdagi narsalar "Shu joyda" ga tushadi, qop esa qoladi
    public void EmptyBagTo(GroundSystem g)
    {
        if (!hasBag || g == null || BagOpened) return;
        foreach (var part in bagItems.Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv.Length < 2) continue;
            int n;
            if (!int.TryParse(kv[1], out n) || n <= 0) continue;
            g.AddToGround(travel.PlayerCell, kv[0].Trim(), n);
        }
        bagCell = travel.PlayerCell;
        bagItems = "!" + bagItems;     // ochilgan: ikkinchi marta tushmaydi
    }

    // ochilgan qopdagi narsalardan birortasi yerda qoldimi
    bool BagLeftOnGround(GroundSystem g)
    {
        foreach (var part in bagItems.TrimStart('!').Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv.Length >= 2 && g.HasOnGround(bagCell, kv[0].Trim())) return true;
        }
        return false;
    }

    int TokenIndexHere()
    {
        if (travel == null || travel.mapQuad == null) return -1;
        Vector3 mp = travel.MarkerPos;
        float r = (tokenKm * 0.5f + nearExtraKm) * Upk;
        for (int i = tokens.Count - 1; i >= 0; i--)
            if (((Vector2)(mp - tokens[i].pos)).magnitude <= r) return i;
        return -1;
    }

    public bool TokenHere() { return TokenIndexHere() >= 0; }

    public void OpenTokenHere()
    {
        int i = TokenIndexHere();
        if (i >= 0 && window != null) window.Show(tokens[i].entries);
    }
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
        if (bagMarker == null) bagMarker = MakeSprite("LootBag", "Icons/map_pile", new Color(0.65f, 0.1f, 0.1f), bagOrder, bagKm);
        bagMarker.position = bagPos;
        bagMarker.gameObject.SetActive(true);
    }

    void RemoveBag()
    {
        hasBag = false;
        bagCell = -1;
        bagItems = "";
        if (bagMarker != null) bagMarker.gameObject.SetActive(false);
    }

    // qop jetondan va shaharlardan uzoqroqqa qo'yiladi
    Vector3 BagSpot(Vector3 tokenPos)
    {
        float upk = Upk;
        float tr = tokenKm * 0.5f * upk, br = bagKm * 0.5f * upk, gap = cityGapKm * upk;
        float[] angs = { 0f, 180f, 315f, 225f, 45f, 135f, 270f, 90f };
        for (int ring = 1; ring <= 4; ring++)
            foreach (float a in angs)
            {
                float d = (tr + br + gap) * ring, rad = a * Mathf.Deg2Rad;
                var p = OutOfCities(tokenPos + new Vector3(Mathf.Cos(rad) * d, Mathf.Sin(rad) * d, 0f), br);
                if (((Vector2)(p - tokenPos)).magnitude >= tr + br + gap * 0.5f) return p;
            }
        return tokenPos + new Vector3(tr + br + gap, 0f, 0f);
    }

    // ---------- jetonlar ----------

    float Upk { get { return travel.mapQuad.lossyScale.y / (180f * 111f); } }

    Vector3 LatLonToWorld(float lat, float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        return new Vector3(p.x + ((lon + 180f) / 360f - 0.5f) * s.x, p.y + ((lat + 90f) / 180f - 0.5f) * s.y, -0.42f);
    }

    void WorldToLatLon(Vector3 w, out float lat, out float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        lon = ((w.x - p.x) / s.x + 0.5f) * 360f - 180f;
        lat = ((w.y - p.y) / s.y + 0.5f) * 180f - 90f;
    }

    // shahar doirasi ichida bo'lsa, eng yaqin chetidan tashqariga suradi
    Vector3 OutOfCities(Vector3 p, float r)
    {
        var mv = CityMapView.Instance;
        if (mv == null) return p;
        float gap = cityGapKm * Upk;
        float lat, lon;
        WorldToLatLon(p, out lat, out lon);
        int cx = Mathf.FloorToInt(lon + 180f), cy = Mathf.FloorToInt(lat + 90f);
        for (int iter = 0; iter < 4; iter++)
        {
            bool moved = false;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int y = cy + dy;
                    if (y < 0 || y > 179) continue;
                    int x = (cx + dx + 360) % 360;
                    foreach (var c in CityData.InCell(y * 360 + x))
                    {
                        Vector3 cc = mv.Center(c);
                        float need = mv.Radius(c) + r + gap;
                        Vector2 d = (Vector2)(p - cc);
                        if (d.magnitude >= need) continue;
                        Vector2 dir = d.sqrMagnitude < 1e-12f ? Vector2.down : d.normalized;
                        p = new Vector3(cc.x + dir.x * need, cc.y + dir.y * need, p.z);
                        moved = true;
                    }
                }
            if (!moved) break;
        }
        return p;
    }

    Material MatFor(Sprite sp)
    {
        Material m;
        if (!mats.TryGetValue(sp.texture, out m))
        {
            m = new Material(Shader.Find("Sprites/Default")) { name = "Death_" + sp.texture.name };
            m.mainTexture = sp.texture;
            mats[sp.texture] = m;
        }
        return m;
    }

    // km da qat'iy balandlikdagi rasm (rasm bo'lmasa rangli doira)
    Transform MakeSprite(string n, string path, Color fallback, int order, float km)
    {
        var go = new GameObject(n);
        var sr = go.AddComponent<SpriteRenderer>();
        var sp = IconDatabase.Load(path);
        sr.sprite = sp != null ? sp : UiKit.Circle;
        sr.color = sp != null ? Color.white : fallback;
        sr.sortingOrder = order;
        sr.sharedMaterial = MatFor(sr.sprite);
        float h = Mathf.Max(sr.sprite.bounds.size.y, 1e-4f);
        go.transform.localScale = Vector3.one * (km * Upk / h);
        return go.transform;
    }

    // yangi o'lim: 1 km ichida jeton bo'lsa unga qator qo'shiladi, bo'lmasa yangi jeton
    Token AddDeath(Vector3 at, DeathEntry e)
    {
        var p = OutOfCities(new Vector3(at.x, at.y, -0.42f), tokenKm * 0.5f * Upk);
        float merge = mergeKm * Upk;
        foreach (var t in tokens)
            if (((Vector2)(t.pos - p)).magnitude <= merge)
            {
                t.entries.Insert(0, e);
                return t;
            }
        float lat, lon;
        WorldToLatLon(p, out lat, out lon);
        var nt = NewToken(lat, lon);
        nt.entries.Add(e);
        return nt;
    }

    Token NewToken(float lat, float lon)
    {
        var t = new Token { lat = lat, lon = lon, pos = LatLonToWorld(lat, lon) };
        t.marker = MakeSprite("DeathToken", "Icons/death_token", new Color(0.72f, 0.72f, 0.7f), tokenOrder, tokenKm);
        t.marker.position = t.pos;
        t.marker.gameObject.SetActive(shown);
        tokens.Add(t);
        return t;
    }

    // jeton ustida ham erkin yuriladi; oyna faqat qidiruv oynasidagi «Jeton» tugmasi orqali ochiladi
    bool TryTapToken(Vector3 w)
    {
        return window != null && window.IsOpen;
    }

    // ---------- saqlash ----------
    // v2: "v2~B|lat|lon~lat|lon|ism^sabab^sana`ism^sabab^sana~..." (eng yangisi birinchi)

    static string Clean(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace("|", " ").Replace("~", " ").Replace("^", " ").Replace("`", " ");
    }

    static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }

    static float P(string s)
    {
        float v;
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        return v;
    }

    public void GetSave(out int cell, out string items, out float day, out string tokenData, out bool done)
    {
        cell = hasBag ? bagCell : -1;
        items = hasBag ? bagItems : "";
        day = bagDay;
        done = deathDone;
        var parts = new List<string> { "v2" };
        if (hasBag)
        {
            float bl, bo;
            WorldToLatLon(bagPos, out bl, out bo);
            parts.Add("B|" + F(bl) + "|" + F(bo));
        }
        foreach (var t in tokens)
        {
            var es = new List<string>();
            foreach (var e in t.entries) es.Add(Clean(e.name) + "^" + Clean(e.cause) + "^" + Clean(e.date));
            parts.Add(F(t.lat) + "|" + F(t.lon) + "|" + string.Join("`", es));
        }
        tokenData = string.Join("~", parts);
    }

    public void LoadSave(int cell, string items, float day, string tokenData, bool done)
    {
        foreach (var t in tokens) if (t.marker != null) Destroy(t.marker.gameObject);
        tokens.Clear();
        bool bagPosLoaded = false;

        if (!string.IsNullOrEmpty(tokenData))
        {
            var groups = tokenData.Split('~');
            if (groups[0] == "v2")
            {
                for (int gi = 1; gi < groups.Length; gi++)
                {
                    var f = groups[gi].Split('|');
                    if (f.Length >= 3 && f[0] == "B")
                    {
                        bagPos = LatLonToWorld(P(f[1]), P(f[2]));
                        bagPosLoaded = true;
                        continue;
                    }
                    if (f.Length < 3) continue;
                    var t = NewToken(P(f[0]), P(f[1]));
                    foreach (var es in f[2].Split('`'))
                    {
                        var ef = es.Split('^');
                        if (ef.Length >= 3) t.entries.Add(new DeathEntry { name = ef[0], cause = ef[1], date = ef[2] });
                    }
                }
            }
            else
            {
                // eski saqlash: katak markazi, har o'lim alohida (eskisi birinchi)
                foreach (var e in groups)
                {
                    string[] f = e.Split('|');
                    if (f.Length < 6) continue;
                    int c;
                    if (!int.TryParse(f[0], out c)) continue;
                    var w = LatLonToWorld(c / 360 + 0.5f - 90f, c % 360 + 0.5f - 180f);
                    AddDeath(w, new DeathEntry { name = f[5], cause = f[3], date = f[2] });
                }
            }
        }

        hasBag = cell >= 0 && !string.IsNullOrEmpty(items);
        bagCell = hasBag ? cell : -1;
        bagItems = hasBag ? items : "";
        bagDay = day;
        deathDone = done;
        if (hasBag)
        {
            if (!bagPosLoaded) bagPos = BagSpot(travel.CellWorldPos(cell));
            ShowBag();
            pickupArmed = travel.PlayerCell != bagCell;
        }
        else if (bagMarker != null) bagMarker.gameObject.SetActive(false);
    }
}