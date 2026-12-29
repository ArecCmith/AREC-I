using System.Collections.Generic;
using UnityEngine;

public class TravelController : MonoBehaviour
{
    [Header("Ulanishlar")]
    public Camera cam;
    public Transform mapQuad;        // BiomeGround (Quad)
    public Texture2D landMap;        // LandMask
    public Texture2D biomeMap;       // BiomeMap
    public Texture2D biomeIdMap;     // BiomeIdMap (9 biom)
    public Material markerMaterial;  // Shader: Sprites/Default

    [Header("Sozlamalar")]
    public float startLat = 48.8f;
    public float startLon = 2.3f;
    public float kmPerDay = 40f;
    public float[] biomeSpeed = { 0.7f, 1.0f, 0.7f, 0.6f, 0.4f }; // cho'l, dasht, o'rmon, tundra, muz
    [Range(0.05f, 0.9f)] public float landThreshold = 0.3f;
    // muz, tog', o'rmon, botqoq, tundra, dasht, quruq yer, cho'l, sahro
    public float[] biomeIdSpeed = { 0.4f, 0.5f, 0.7f, 0.5f, 0.6f, 1.0f, 0.9f, 0.75f, 0.6f };
    public static readonly string[] BiomeIdNames =
        { "Qorli dasht", "Dasht", "O'rmon", "Botqoqlik", "Dasht", "Dasht", "Dasht", "Dasht", "Dasht" };
    static readonly byte[] IdToGroup = { 4, 3, 2, 2, 3, 1, 0, 0, 0 };   // eski 5 guruh
    public float animCellsPerSecond = 8f;
    public float gameMinutesPerSecond = 1f;   // 1 real soniya = 1 o'yin daqiqasi
    public bool followCamera = true;          // yurganda kamera o'yinchini kuzatadi
    public float tapMaxMove = 15f;
    public float tapMaxTime = 0.35f;
    public float mysteryLat = 84f;   // bundan shimoli (sirli orol) yurish uchun yopiq

    const int Cols = 360;
    const int Rows = 180;

    bool ready;
    bool[] land = new bool[Cols * Rows];
    readonly Dictionary<int, Vector2> coast = new Dictionary<int, Vector2>();   // qirg'oqdagi katak -> uning quruq nuqtasi (u, v)
    byte[] biome = new byte[Cols * Rows];
    byte[] biomeId = new byte[Cols * Rows];
    float maxSpeed = 1f;

    int playerCell;
    int pendingGoal = -1;
    List<int> path;
    bool moving;
    bool pathBlocked;   // yo'l suvga yetib to'xtaydi
    bool flight;          // vertolyotda uchish
    bool driving;         // velosiped yoki motorli aravada
    float wearAcc;        // transport chidamliligi uchun yig'ilgan km
    Vector3 startPos, goalPos;   // yo'lning aniq boshi va oxiri (katak markazi emas)
    public Vector3 MarkerPos { get { return marker != null ? marker.position : Vector3.zero; } }
    float fuelAcc;        // sarflangan, lekin hali olinmagan yoqilg'i
    Inventory inv;
    int stepIndex;
    float progress;
    float days;
    float totalKm;
    float tickAcc;
    string msg = "Boradigan joyni bosing";

    Transform marker;
    LineRenderer line;
    Transform goalRing, goalArrow;   // bosilgan joy: yashil doira va tepadan ko'rsatuvchi belgi
    float[] cumKm;                   // yo'l bo'ylab to'plangan km (to'g'ri chiziqda yurish uchun)
    Vector2 downPos;
    float downTime;
    bool wasMulti;
    // --- M3.2 uchun ochiq maydonlar ---
    public System.Action<float, int> TimePassed;   // (kunlar, biom)
    public System.Func<bool> ShouldInterrupt;      // true bo'lsa, yo'l to'xtaydi
    public bool locked;                            // true bo'lsa, sayohat qilib bo'lmaydi
    public bool interruptRequested;  //true bo'lsa, yo'l to'xtaydi (to'qnashuv)
    public float Days { get { return days; } }
    public bool IsMoving { get { return moving; } }
    public int PlayerCell { get { return playerCell; } }
    // o'yinchi turgan aniq nuqtadagi, ekranda ko'rinib turgan biom
    public int CurrentBiome { get { bool rad; int id = Here(out rad); return id >= 0 ? IdToGroup[id] : biome[playerCell]; } }
    public int CurrentBiomeId { get { bool rad; int id = Here(out rad); return id >= 0 ? id : biomeId[playerCell]; } }
    public string CurrentBiomeName
    {
        get
        {
            bool rad;
            int id = Here(out rad);
            if (id < 0) id = biomeId[playerCell];
            string n = BiomeIdNames[Mathf.Clamp(id, 0, BiomeIdNames.Length - 1)];
            return rad ? "Radioaktiv " + n.ToLower() : n;
        }
    }

    // ekranda o'yinchi ostidagi yer radioaktivmi
    public bool CurrentRad { get { bool rad; Here(out rad); return rad; } }
    // qor hisobi uchun xaritadagi asl raqam (tog'larda qor boshqacha yog'adi)
    public int SnowBiomeId { get { bool rad; int id = RawHere(out rad); return id >= 0 ? id : CurrentBiomeId; } }

    // o'yinda faqat dasht (5), o'rmon (2), botqoqlik (3) va qutbdagi qorli dasht (0) bor
    static int Canon(int id) { return id == 0 || id == 2 || id == 3 ? id : id < 0 ? id : 5; }

    int Here(out bool rad) { return Canon(RawHere(out rad)); }

    int RawHere(out bool rad)
    {
        rad = false;
        if (biomeIdMap == null || marker == null) return -1;
        Vector2 uv = ToUV(marker.position);
        int id;
        float elev;
        return MapLand.Biome(uv.x, uv.y, out id, out elev, out rad) ? id : -1;
    }

    public void AddDays(float d)
    {
        days += d;
        if (TimePassed != null) TimePassed(d, CurrentBiome);
    }

    // faqat soat suriladi: ochlik, radiatsiya, buzilish va to'qnashuvlar ishlamaydi (tranzit uchun)
    public void AddDaysQuiet(float d)
    {
        days += d;
    }

    public void SetMessage(string m) { msg = m; }
    public string Message { get { return msg; } }
    public RegionDef CurrentRegion
    {
        get
        {
            int cx = playerCell % Cols, cy = playerCell / Cols;
            return RegionDatabase.At(cy + 0.5f - 90f, cx + 0.5f - 180f);
        }
    }
    // --- o'lim tizimi uchun ---
    public Vector3 CellWorldPos(int cell) { return CellToWorld(cell); }
    public bool IsLandCell(int cell) { return cell >= 0 && cell < Cols * Rows && land[cell]; }
    public bool NearWater(int cell)
    {
        if (coast.ContainsKey(cell)) return true;
        int cx = cell % Cols, cy = cell / Cols;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if (nx < 0 || nx >= Cols || ny < 0 || ny >= Rows) continue;
                if (!land[ny * Cols + nx]) return true;
            }
        return false;
    }
    public System.Func<Vector3, bool> TapHook;   // xaritadagi belgilarga bosish uchun
    public readonly List<System.Func<Vector3, bool>> TapHooks = new List<System.Func<Vector3, bool>>();
    Vector3? markerOverride;

    // Shahar ichida o'yinchi belgisini katak markazidan boshqa joyga qo'yish
    public void SetMarkerOverride(Vector3? p)
    {
        markerOverride = p;
        if (p.HasValue && marker != null && !moving) marker.position = p.Value;
    }

    public void Teleport(float lat, float lon)
    {
        if (!ready) return;
        playerCell = FindLandCell(lat, lon);
        moving = false;
        markerOverride = null;
        ClearPreview();
        marker.position = CellToWorld(playerCell);
        cam.transform.position = new Vector3(marker.position.x, marker.position.y, cam.transform.position.z);
    }

    // aniq nuqtaga ko'chirish (tranzit: fraksiya belgisining yoniga)
    public void TeleportWorld(Vector3 p, float lat, float lon)
    {
        if (!ready) return;
        int cell;
        if (WorldToCell(p, out cell) && land[cell] && NearestDry(p, 60f, out p) && WorldToCell(p, out cell))
        {
            MakeLand(cell, p);
            playerCell = cell;
            markerOverride = new Vector3(p.x, p.y, -1f);
        }
        else
        {
            playerCell = FindLandCell(lat, lon);
            markerOverride = null;
        }
        moving = false;
        ClearPreview();
        marker.position = markerOverride.HasValue ? markerOverride.Value : CellToWorld(playerCell);
        cam.transform.position = new Vector3(marker.position.x, marker.position.y, cam.transform.position.z);
    }
    // --- saqlash va yuklash ---
    public void GetSaveData(out int cell, out float d, out float km)
    {
        cell = playerCell;
        d = days;
        km = totalKm;
    }

    public void LoadSaveData(int cell, float d, float km)
    {
        if (!ready) return;
        if (cell >= 0 && cell < Cols * Rows && land[cell]) playerCell = cell;
        else if (cell >= 0 && cell < Cols * Rows) playerCell = FindLandCell(cell / Cols + 0.5f - 90f, cell % Cols + 0.5f - 180f);   // eng yaqin quruqlik
        else Debug.LogWarning("Saqlangan joy noto'g'ri, boshlang'ich joy qoldirildi");

        days = Mathf.Max(0f, d);
        totalKm = Mathf.Max(0f, km);
        moving = false;
        ClearPreview();
        marker.position = CellToWorld(playerCell);
        cam.transform.position = new Vector3(marker.position.x, marker.position.y, cam.transform.position.z);
        msg = "O'yin davom ettirildi";
    }
    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null || mapQuad == null || landMap == null || biomeMap == null)
        {
            Debug.LogError("TravelController: maydonlar to'liq to'ldirilmagan");
            msg = "Sozlash to'liq emas";
            return;
        }
        BuildGrid();
        playerCell = FindLandCell(startLat, startLon);
        CreateVisuals();
        marker.position = CellToWorld(playerCell);
        ready = true;
        inv = GetComponent<Inventory>();
    }

    // ---------- Katakchalar ----------

    void BuildGrid()
    {
        maxSpeed = 0.05f;
        for (int i = 0; i < biomeSpeed.Length; i++) maxSpeed = Mathf.Max(maxSpeed, biomeSpeed[i]);
        if (biomeIdMap != null) { BuildGridFromMap(); return; }

        for (int cy = 0; cy < Rows; cy++)
        {
            for (int cx = 0; cx < Cols; cx++)
            {
                float sum = 0f;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                    {
                        float u = (cx + (sx + 0.5f) / 3f) / Cols;
                        float v = (cy + (sy + 0.5f) / 3f) / Rows;
                        sum += landMap.GetPixelBilinear(u, v).r;
                    }
                int idx = cy * Cols + cx;
                bool isLand = sum / 9f >= landThreshold;
                if (cy + 0.5f - 90f >= mysteryLat) isLand = false;
                land[idx] = isLand;
                if (isLand)
                {
                    int id = BiomeIdAt((cx + 0.5f) / Cols, (cy + 0.5f) / Rows);
                    if (id >= 0)
                    {
                        biomeId[idx] = (byte)id;
                        biome[idx] = IdToGroup[id];
                    }
                    else
                    {
                        biome[idx] = (byte)BiomeAt((cx + 0.5f) / Cols, (cy + 0.5f) / Rows);
                        biomeId[idx] = biome[idx] == 0 ? (byte)7 : biome[idx] == 1 ? (byte)5 : biome[idx] == 2 ? (byte)2 : biome[idx] == 3 ? (byte)4 : (byte)0;
                    }
                }
            }
        }
    }
    // ---------- Aniq qirg'oq: yurish ekranda ko'ringan quruqlik bilan bir xil ----------

    // qaysi kataklarda quruqlik bor: ekrandagi qirg'oq chizig'i bo'yicha (MapLand)
    void BuildGridFromMap()
    {
        MapLand.Ensure(biomeIdMap);
        coast.Clear();
        for (int cy = 0; cy < Rows; cy++)
            for (int cx = 0; cx < Cols; cx++)
            {
                int idx = cy * Cols + cx;
                land[idx] = false;
                if (cy + 0.5f - 90f >= mysteryLat) continue;
                float u0 = cx / (float)Cols, v0 = cy / (float)Rows;
                int area = MapLand.Area(u0, v0, u0 + 1f / Cols, v0 + 1f / Rows);
                if (area < 0) continue;
                Vector2 dry = new Vector2(u0 + 0.5f / Cols, v0 + 0.5f / Rows);
                if (area == 0)
                {
                    bool wet;
                    if (!DryPointIn(cx, cy, out dry, out wet)) continue;
                    if (wet) coast[idx] = dry;
                }
                SetLand(idx, dry.x, dry.y);
            }
    }

    // katak ichidagi markazga eng yaqin quruq nuqta; qirg'oqdan ichkariroqdagisi afzal
    static bool DryPointIn(int cx, int cy, out Vector2 best, out bool wet)
    {
        const int N = 9;
        best = Vector2.zero;
        wet = false;
        float bd = float.MaxValue;
        for (int sy = 0; sy < N; sy++)
            for (int sx = 0; sx < N; sx++)
            {
                float fx = (sx + 0.5f) / N, fy = (sy + 0.5f) / N;
                float u = (cx + fx) / Cols, v = (cy + fy) / Rows;
                if (!MapLand.IsLand(u, v)) { wet = true; continue; }
                float d = (fx - 0.5f) * (fx - 0.5f) + (fy - 0.5f) * (fy - 0.5f);
                if (d >= bd) continue;
                const float m = 0.03f;   // taxminan 3 km
                if (!MapLand.IsLand(u + m / Cols, v) || !MapLand.IsLand(u - m / Cols, v) ||
                    !MapLand.IsLand(u, v + m / Rows) || !MapLand.IsLand(u, v - m / Rows)) d += 10f;
                if (d < bd) { bd = d; best = new Vector2(u, v); }
            }
        return bd < float.MaxValue;
    }

    void SetLand(int idx, float u, float v)
    {
        int id = BiomeIdAt(u, v);
        // qirg'oq chizig'i egri-bugri: xaritaning o'zida bu nuqta suv bo'lsa, yonidagi quruqlik biomi olinadi
        for (int r = 1; r <= 4 && id < 0; r++)
            for (int k = 0; k < 8 && id < 0; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                id = BiomeIdAt(u + Mathf.Cos(a) * r / biomeIdMap.width, v + Mathf.Sin(a) * r / biomeIdMap.height);
            }
        if (id < 0) id = 5;
        land[idx] = true;
        biomeId[idx] = (byte)id;
        biome[idx] = IdToGroup[id];
    }

    // yurish yo'li juda kichik quruqlik ustidan o'tsa, uning katagi ham quruqlik bo'ladi
    void MakeLand(int cell, Vector3 w)
    {
        if (land[cell]) return;
        Vector2 uv = ToUV(w);
        coast[cell] = uv;
        if (biomeIdMap != null) SetLand(cell, uv.x, uv.y);
        else land[cell] = true;
    }

    Vector2 ToUV(Vector3 w)
    {
        Vector3 s = mapQuad.lossyScale;
        return new Vector2((w.x - mapQuad.position.x) / s.x + 0.5f, (w.y - mapQuad.position.y) / s.y + 0.5f);
    }

    float UnitsPerKm { get { return mapQuad.lossyScale.y / (180f * 111f); } }

    // shu nuqta ekranda quruqlikmi
    bool IsDry(Vector3 w)
    {
        Vector2 uv = ToUV(w);
        if (uv.x < 0f || uv.x >= 1f || uv.y < 0f || uv.y >= 1f || uv.y * 180f - 90f >= mysteryLat) return false;
        if (biomeIdMap == null) { int c; return WorldToCell(w, out c) && land[c]; }
        return MapLand.IsLand(uv.x, uv.y);
    }

    // suvda qolgan nuqtaga eng yaqin quruq joy
    bool NearestDry(Vector3 p, float maxKm, out Vector3 q)
    {
        q = p;
        if (IsDry(p)) return true;
        float km = UnitsPerKm;
        for (float r = 1f; r <= maxKm; r += 1f)
            for (int k = 0; k < 32; k++)
            {
                float a = k * Mathf.PI / 16f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                var w = new Vector3(p.x + c * r * km, p.y + s * r * km, p.z);
                if (!IsDry(w)) continue;
                var inner = new Vector3(p.x + c * (r + 1.5f) * km, p.y + s * (r + 1.5f) * km, p.z);   // sohilning o'zida, suvga tegmay
                q = IsDry(inner) ? inner : w;
                return true;
            }
        return false;
    }

    // piyoda va yer transporti: to'g'ri chiziq bo'ylab ekrandagi suvgacha
    List<int> DryPath(Vector3 from, Vector3 to, out Vector3 end, out bool blocked)
    {
        blocked = false;
        end = from;
        var res = new List<int> { playerCell };
        float len = ((Vector2)(to - from)).magnitude, step = 0.75f * UnitsPerKm;
        if (len < 1e-6f) return res;
        int n = Mathf.Max(1, Mathf.CeilToInt(len / step)), last = 0;
        for (int i = 1; i <= n; i++)
        {
            if (!IsDry(Vector3.Lerp(from, to, i / (float)n))) { blocked = true; break; }
            last = i;
        }
        if (blocked) last = Mathf.Max(0, last - 1);   // suvdan bir oz berida to'xtaydi
        for (int i = 1; i <= last; i++)
        {
            Vector3 w = Vector3.Lerp(from, to, i / (float)n);
            int c;
            if (!WorldToCell(w, out c)) break;
            end = new Vector3(w.x, w.y, -1f);
            if (c == res[res.Count - 1]) continue;
            MakeLand(c, w);
            res.Add(c);
        }
        return res;
    }

    // ekranda ko'rinadigan biom raqami (0..8), suvda -1
    int BiomeIdAt(float u, float v)
    {
        if (biomeIdMap == null) return -1;
        MapLand.Ensure(biomeIdMap);
        int id;
        float elev;
        bool rad;
        return MapLand.Biome(u, v, out id, out elev, out rad) ? Canon(id) : -1;
    }

    int BiomeAt(float u, float v)
    {
        Color c = biomeMap.GetPixelBilinear(u, v);
        float ice = Mathf.Clamp01(1f - (c.r + c.g + c.b + c.a));
        float[] w = { c.r, c.g, c.b, c.a, ice };
        int best = 0;
        for (int i = 1; i < 5; i++)
            if (w[i] > w[best]) best = i;
        return best;
    }

    int FindLandCell(float lat, float lon)
    {
        int cx = Mathf.Clamp((int)(lon + 180f), 0, Cols - 1);
        int cy = Mathf.Clamp((int)(lat + 90f), 0, Rows - 1);
        for (int r = 0; r < 30; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || x >= Cols || y < 0 || y >= Rows) continue;
                    if (land[y * Cols + x]) return y * Cols + x;
                }
        return cy * Cols + cx;
    }

    Vector3 CellToWorld(int cell)
    {
        int cx = cell % Cols, cy = cell / Cols;
        float u = (cx + 0.5f) / Cols;
        float v = (cy + 0.5f) / Rows;
        Vector2 dry;
        if (coast.TryGetValue(cell, out dry)) { u = dry.x; v = dry.y; }   // markazi suvda bo'lsa: quruq nuqtasi
        Vector3 s = mapQuad.lossyScale;
        return new Vector3(mapQuad.position.x + (u - 0.5f) * s.x,
                           mapQuad.position.y + (v - 0.5f) * s.y, -1f);
    }

    bool WorldToCell(Vector3 w, out int cell)
    {
        cell = -1;
        Vector3 s = mapQuad.lossyScale;
        float u = (w.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (w.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        cell = (int)(v * Rows) * Cols + (int)(u * Cols);
        return true;
    }

    // ---------- Yo'l hisobi ----------

    float SpeedOf(int cell)
    {
        float s;
        if (biomeIdMap != null)
        {
            int id = Mathf.Clamp(biomeId[cell], 0, biomeIdSpeed.Length - 1);
            s = biomeIdSpeed[id];
        }
        else
        {
            int b = biome[cell];
            if (b >= biomeSpeed.Length) b = biomeSpeed.Length - 1;
            s = biomeSpeed[b];
        }
        if (RoadSystem.Instance != null && RoadSystem.Instance.IsRoadCell(cell)) s *= RoadSystem.Instance.speedMul;
        s *= 1f + AbilityBonus.Get("travel_speed") / 100f;
        return Mathf.Max(0.05f, s);
    }

    float EdgeKm(int ax, int ay, int bx, int by)
    {
        float latMid = ((ay + by) * 0.5f + 0.5f - 90f) * Mathf.Deg2Rad;
        float dx = (bx - ax) * 111.32f * Mathf.Cos(latMid);
        float dy = (by - ay) * 110.57f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    // transport uyasidagi uchadigan transport (vertolyot)
    ItemDef FlyVehicle()
    {
        if (inv == null) return null;
        var v = ItemDatabase.Get(inv.Equipped("vehicle"));
        return v != null && Inventory.HasFlag(v, "fly") ? v : null;
    }

    // transport uyasidagi yer usti transporti (yoqilg'isi tugagan bo'lsa null)
    ItemDef DriveVehicle()
    {
        if (inv == null) return null;
        var v = ItemDatabase.Get(inv.Equipped("vehicle"));
        if (v == null || Inventory.HasFlag(v, "fly") || Inventory.Num(v, "speed") <= 0f) return null;
        string f = Inventory.Str(v, "fuel");
        if (f != null && !inv.Has(f)) return null;
        return v;
    }

    void WearVehicle(float km)
    {
        var v = DriveVehicle();
        if (v == null || Inventory.MaxDur(v) <= 0) return;
        wearAcc += km;
        while (wearAcc >= 1f)
        {
            wearAcc -= 1f;
            string b = inv.UseDurability(v.id);
            if (b != null) { msg = b + ". Piyoda davom etasiz"; Toast.Show(b); wearAcc = 0f; break; }
        }
    }

    void BurnFuel(float km)
    {
        var v = flight ? FlyVehicle() : driving ? DriveVehicle() : null;
        if (v == null || inv == null) return;
        string f = Inventory.Str(v, "fuel");
        if (f == null) return;
        fuelAcc += km * Inventory.Num(v, "fuel100") / 100f;
        while (fuelAcc >= 1f && inv.Has(f))
        {
            fuelAcc -= 1f;
            inv.Remove(f, 1);
        }
    }
    float EdgeKm(int a, int b)
    {
        return EdgeKm(a % Cols, a / Cols, b % Cols, b / Cols);
    }

    float EdgeDays(int a, int b)
    {
        if (flight)
        {
            var fv = FlyVehicle();
            float vs = fv != null ? Inventory.Num(fv, "speed") * (1f + AbilityBonus.Get("vehicle_speed") / 100f) : 0f;
            if (vs > 0f) return EdgeKm(a, b) / (vs * 24f);
        }
        float sp = 0.5f * (SpeedOf(a) + SpeedOf(b));
        if (driving)
        {
            var dv = DriveVehicle();
            float ds = dv != null ? Inventory.Num(dv, "speed") * (1f + AbilityBonus.Get("vehicle_speed") / 100f) : 0f;
            if (ds > 0f) return EdgeKm(a, b) / (ds * 24f * sp);   // km/soat, biom va yo'l ta'siri bilan
        }
        return EdgeKm(a, b) / (kmPerDay * sp);
    }

    float Heuristic(int a, int b)
    {
        return EdgeKm(a, b) / (kmPerDay * maxSpeed);
    }

    // to'g'ri chiziq bo'ylab kataklar; suvga yetsa, undan oldin to'xtaydi
    List<int> StraightPath(int start, int goal, out bool blocked)
    {
        blocked = false;
        var res = new List<int> { start };
        int x0 = start % Cols, y0 = start / Cols, x1 = goal % Cols, y1 = goal / Cols;
        int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx - dy, x = x0, y = y0;
        while (x != x1 || y != y1)
        {
            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }
            int c = y * Cols + x;
            if (y + 0.5f - 90f >= mysteryLat) { blocked = true; break; }   // sirli orolga uchib ham bo'lmaydi
            if (!land[c] && !flight) { blocked = true; break; }
            res.Add(c);
        }
        if (flight)
            while (res.Count > 1 && !land[res[res.Count - 1]]) { res.RemoveAt(res.Count - 1); blocked = true; }
        return res;
    }

    List<int> FindPath(int start, int goal)
    {
        int n = Cols * Rows;
        float[] g = new float[n];
        int[] prev = new int[n];
        for (int i = 0; i < n; i++)
        {
            g[i] = float.PositiveInfinity;
            prev[i] = -1;
        }

        var open = new SortedSet<(float f, int id)>();
        g[start] = 0f;
        open.Add((Heuristic(start, goal), start));

        while (open.Count > 0)
        {
            var cur = open.Min;
            open.Remove(cur);
            int id = cur.id;
            if (id == goal) break;

            int cx = id % Cols, cy = id / Cols;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || nx >= Cols || ny < 0 || ny >= Rows) continue;
                    int nid = ny * Cols + nx;
                    if (!land[nid]) continue;

                    float ng = g[id] + EdgeDays(id, nid);
                    if (ng < g[nid])
                    {
                        if (!float.IsInfinity(g[nid]))
                            open.Remove((g[nid] + Heuristic(nid, goal), nid));
                        g[nid] = ng;
                        prev[nid] = id;
                        open.Add((ng + Heuristic(nid, goal), nid));
                    }
                }
            }
        }

        if (prev[goal] < 0) return null;
        var result = new List<int>();
        for (int c = goal; c != -1; c = prev[c]) result.Add(c);
        result.Reverse();
        return result;
    }

    void Measure(List<int> p, out float d, out float km)
    {
        d = 0f;
        km = 0f;
        for (int i = 0; i < p.Count - 1; i++)
        {
            d += EdgeDays(p[i], p[i + 1]);
            km += EdgeKm(p[i], p[i + 1]);
        }
    }

    // ---------- Ko'rinish ----------

    void CreateVisuals()
    {
        var mgo = new GameObject("PlayerMarker");
        var sr = mgo.AddComponent<SpriteRenderer>();
        sr.sprite = MakeCircleSprite();
        sr.sortingOrder = 11;
        if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
        marker = mgo.transform;

        var lgo = new GameObject("PathLine");
        line = lgo.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 0;
        line.sortingOrder = 10;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.startColor = new Color(1f, 0.9f, 0.3f, 0.95f);
        line.endColor = new Color(1f, 0.9f, 0.3f, 0.95f);
        if (markerMaterial != null) line.sharedMaterial = markerMaterial;

        goalRing = MakeGoalSprite("GoalRing", MakeRingSprite(), 9);
        goalArrow = MakeGoalSprite("GoalArrow", MakeArrowSprite(), 12);
    }

    Transform MakeGoalSprite(string name, Sprite sp, int order)
    {
        var go = new GameObject(name);
        var r = go.AddComponent<SpriteRenderer>();
        r.sprite = sp;
        r.sortingOrder = order;
        if (markerMaterial != null) r.sharedMaterial = markerMaterial;
        go.SetActive(false);
        return go.transform;
    }

    static Sprite MakeRingSprite()
    {
        int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                float a = Mathf.Clamp01((1f - d) * 12f);
                Color32 col = d > 0.78f ? new Color32(40, 120, 40, 255) : new Color32(90, 220, 90, 150);
                col.a = (byte)Mathf.RoundToInt(a * col.a);
                px[y * s + x] = col;
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }

    // pastga qaragan uchburchak; pivot uchida, ya'ni doira markaziga tegib turadi
    static Sprite MakeArrowSprite()
    {
        int w = 48, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[w * h];
        float cx = (w - 1) * 0.5f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float half = (y / (float)(h - 1)) * (w * 0.5f);      // pastda 0, tepada keng
                float edge = half - Mathf.Abs(x - cx);
                float a = Mathf.Clamp01(edge * 0.8f);
                bool rim = edge < 4f || y > h - 5;
                Color32 col = rim ? new Color32(20, 70, 20, 255) : new Color32(110, 235, 90, 255);
                col.a = (byte)Mathf.RoundToInt(a * 255f);
                px[y * w + x] = col;
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), h);
    }

    void ShowGoal(bool on)
    {
        if (goalRing != null) goalRing.gameObject.SetActive(on);
        if (goalArrow != null) goalArrow.gameObject.SetActive(on);
    }

    static Sprite MakeCircleSprite()
    {
        int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                float a = Mathf.Clamp01((1f - d) * 12f);
                Color32 col = d > 0.7f ? new Color32(255, 255, 255, 255) : new Color32(230, 60, 50, 255);
                col.a = (byte)Mathf.RoundToInt(a * 255f);
                px[y * s + x] = col;
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }

    // chiziq chizilmaydi: faqat bosilgan joyda belgi
    void DrawPath()
    {
        line.positionCount = 0;
        cumKm = new float[path.Count];
        for (int i = 1; i < path.Count; i++) cumKm[i] = cumKm[i - 1] + EdgeKm(path[i - 1], path[i]);
        goalRing.position = new Vector3(goalPos.x, goalPos.y, -0.95f);
        ShowGoal(true);
    }

    void ClearPreview()
    {
        pendingGoal = -1;
        path = null;
        line.positionCount = 0;
        ShowGoal(false);
    }

    // ---------- Boshqaruv ----------

    void Update()
    {
        if (!ready) return;

        float size = cam.orthographicSize;
        marker.localScale = Vector3.one * size * 0.05f;
        line.widthMultiplier = size * 0.012f;
        if (goalRing != null && goalRing.gameObject.activeSelf)
        {
            goalRing.localScale = Vector3.one * size * 0.045f;
            goalArrow.localScale = Vector3.one * size * 0.05f;
            float bob = (0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) * size * 0.02f;
            goalArrow.position = goalRing.position + new Vector3(0f, size * 0.012f + bob, -0.02f);
        }
        if (!moving && markerOverride.HasValue) marker.position = markerOverride.Value;

        if (moving)
        {
            HandleStopTap();
            if (moving) UpdateMove();
            return;
        }

        if (Input.touchCount >= 2) wasMulti = true;
        if (Input.GetMouseButtonDown(0))
        {
            downPos = Input.mousePosition;
            downTime = Time.time;
            wasMulti = Input.touchCount >= 2;
        }
        if (Input.GetMouseButtonUp(0))
        {
            bool isTap = !wasMulti
                         && ((Vector2)Input.mousePosition - downPos).magnitude < tapMaxMove
                         && Time.time - downTime < tapMaxTime;
            if (isTap && !locked && !UiBlocker.IsOver(Input.mousePosition))
            {
                if (StorySystem.TravelLocked) Toast.Show("Hozir Sasha bilan birgasiz");
                else OnTap(Input.mousePosition);
            }
        }
    }

    void OnTap(Vector2 screenPos)
    {
        Vector3 w = cam.ScreenToWorldPoint(screenPos);
        if (TapHook != null && TapHook(w)) return;
        foreach (var h in TapHooks) if (h(w)) return;
        int cell;
        if (!WorldToCell(w, out cell)) { msg = "Xarita tashqarisi"; return; }
        bool canFly = FlyVehicle() != null;
        Vector3 from = marker.position;
        if (!canFly && !IsDry(from))   // eski saqlashdan suv ustida qolgan bo'lsa
        {
            if (!NearestDry(from, 80f, out from)) from = CellToWorld(playerCell);
            marker.position = from;
            markerOverride = from;
        }
        if (cell == playerCell)
        {
            ClearPreview();
            if (canFly)
            {
                Vector3 q;
                if (NearestDry(new Vector3(w.x, w.y, -1f), 5f, out q)) SetMarkerOverride(q);
                else Toast.Show("Vertolyot suvga qo'na olmaydi. Quruqlikni bosing");
            }
            else WalkInside(from, w);
            return;
        }

        if (cell == pendingGoal && path != null)
        {
            markerOverride = null;
            moving = true;
            stepIndex = 0;
            progress = 0f;
            tickAcc = 0f;
            msg = "Yo'lda...";
            return;
        }

        var flyV = FlyVehicle();
        flight = flyV != null;
        bool blocked;
        Vector3 end = w;
        var p = flight ? StraightPath(playerCell, cell, out blocked) : DryPath(from, new Vector3(w.x, w.y, -1f), out end, out blocked);
        if (p.Count < 2 && !flight) { ClearPreview(); WalkInside(from, w); return; }
        if (p.Count < 2)
        {
            ClearPreview();
            if (flight && cell / Cols + 0.5f - 90f >= mysteryLat) Toast.Show("Vertolyot suvga qo'na olmaydi. Quruqlikni bosing");
            else if (flight) Toast.Show("Vertolyot suvga qo'na olmaydi. Quruqlikni bosing");
            else Toast.Show("Oldinda suv bor");
            return;
        }
        pendingGoal = cell;
        path = p;
        pathBlocked = blocked;
        startPos = marker.position;
        if (!flight) goalPos = end;
        else if (blocked || !NearestDry(new Vector3(w.x, w.y, -1f), 60f, out goalPos)) goalPos = CellToWorld(path[path.Count - 1]);
        DrawPath();
        float d, km;
        driving = !flight && DriveVehicle() != null;
        string driveNote = "";
        if (driving)
        {
            var dv = DriveVehicle();
            Measure(path, out d, out km);
            string df = Inventory.Str(dv, "fuel");
            if (df != null)
            {
                int dneed = Mathf.CeilToInt(km * Inventory.Num(dv, "fuel100") / 100f);
                int dhave = inv.Count(df);
                if (dneed > dhave)
                {
                    driving = false;
                    var fdd = ItemDatabase.Get(df);
                    driveNote = "\n" + dv.name + "ga yoqilg'i yetmaydi (" + (fdd != null ? fdd.name : df) + " " + dneed + " kerak, sizda " + dhave + "), piyoda yuriladi";
                }
            }
            if (driving) driveNote = "\n" + dv.name + "da";
        }
        Measure(path, out d, out km);
        if (flight)
        {
            string fuel = Inventory.Str(flyV, "fuel");
            int need = Mathf.CeilToInt(km * Inventory.Num(flyV, "fuel100") / 100f);
            int have = fuel != null ? inv.Count(fuel) : 0;
            if (need > have)
            {
                ClearPreview();
                var fd = ItemDatabase.Get(fuel);
                msg = flyV.name + "ga yoqilg'i yetmaydi: " + (fd != null ? fd.name : fuel) + " " + need + " l kerak, sizda " + have + " l";
                Toast.Show("Yoqilg'i yetmaydi");
                return;
            }
        }
        float realMin = d * 1440f / Mathf.Max(0.01f, gameMinutesPerSecond) / 60f;
        msg = string.Format("Yo'l: {0:0} km, {1:0} soat (taxminan {2:0} real daqiqa).", km, d * 24f, realMin) + driveNote;
        // bir bosishda yo'lga chiqiladi
        markerOverride = null;
        moving = true;
        stepIndex = 0;
        progress = 0f;
        tickAcc = 0f;
    }

    // bitta katak ichidagi qisqa yurish: suvgacha boradi
    void WalkInside(Vector3 from, Vector3 w)
    {
        Vector3 end;
        bool blocked;
        DryPath(from, new Vector3(w.x, w.y, -1f), out end, out blocked);
        SetMarkerOverride(new Vector3(end.x, end.y, -1f));
        if (blocked) Toast.Show("Oldinda suv bor");
    }

    void FlushTime()
    {
        if (tickAcc <= 0f) return;
        float t = tickAcc;
        tickAcc = 0f;
        if (TimePassed != null) TimePassed(t, CurrentBiome);
    }

    void Arrive()
    {
        FlushTime();
        marker.position = goalPos;
        markerOverride = goalPos;
        moving = false;
        ClearPreview();
        msg = "Yetib keldingiz";
        if (pathBlocked) Toast.Show("Oldinda suv bor");
        pathBlocked = false;
    }

    void HandleStopTap()
    {
        if (Input.GetMouseButtonDown(0))
        {
            downPos = Input.mousePosition;
            downTime = Time.time;
        }
        if (!Input.GetMouseButtonUp(0)) return;
        bool isTap = ((Vector2)Input.mousePosition - downPos).magnitude < tapMaxMove && Time.time - downTime < tapMaxTime;
        if (!isTap || UiBlocker.IsOver(Input.mousePosition)) return;
        Vector3 w = cam.ScreenToWorldPoint(Input.mousePosition);
        bool onPlayer = ((Vector2)(w - marker.position)).magnitude <= cam.orthographicSize * 0.08f;
        if (!onPlayer && (locked || StorySystem.TravelLocked)) return;
        if (flight && !IsDry(marker.position)) { Toast.Show("Suv ustida to'xtab bo'lmaydi"); return; }

        FlushTime();
        moving = false;
        ClearPreview();
        markerOverride = marker.position;
        msg = "To'xtadingiz";
        if (!onPlayer) OnTap(Input.mousePosition);   // boshqa joy bosildi: yangi manzil tomon
    }

    // Real vaqtda yurish: 1 real soniya = gameMinutesPerSecond o'yin daqiqasi
    void UpdateMove()
    {
        if (stepIndex >= path.Count - 1) { Arrive(); return; }

        int a = path[stepIndex], b = path[stepIndex + 1];
        float ed = Mathf.Max(0.0001f, EdgeDays(a, b));
        float dDays = Time.deltaTime * gameMinutesPerSecond / 1440f;
        float frac = dDays / ed;
        if (progress + frac > 1f)
        {
            frac = 1f - progress;
            dDays = frac * ed;
        }
        progress += frac;
        days += dDays;
        totalKm += EdgeKm(a, b) * frac;
        if (flight || driving) BurnFuel(EdgeKm(a, b) * frac);
        if (driving) WearVehicle(EdgeKm(a, b) * frac);
        tickAcc += dDays;

        bool stepped = false;
        if (progress >= 0.99999f)
        {
            progress = 0f;
            playerCell = b;
            stepIndex++;
            stepped = true;
        }

        // har o'yin daqiqasida (yoki yangi katakka o'tganda) vaqtni boshqa tizimlarga xabar qilamiz
        if (stepped || tickAcc >= 1f / 1440f)
        {
            FlushTime();
            bool encounterStop = interruptRequested;
            if (encounterStop || (ShouldInterrupt != null && ShouldInterrupt()))
            {
                interruptRequested = false;
                moving = false;
                ClearPreview();
                markerOverride = marker.position;
                msg = encounterStop ? "Yo'lda to'qnashuv!" : "Yo'l to'xtadi: resurs kam";
                return;
            }
        }

        if (stepIndex >= path.Count - 1) { Arrive(); return; }

        // belgi tomon to'g'ri chiziq bo'ylab (kataklar zinapoyasisiz)
        float total = cumKm[cumKm.Length - 1];
        float done = cumKm[stepIndex] + (cumKm[stepIndex + 1] - cumKm[stepIndex]) * progress;
        marker.position = Vector3.Lerp(startPos, goalPos, total > 0f ? done / total : 1f);

        // kamerani endi MapCameraController ushlab turadi (yurganda o'yinchi doim markazda)
    }

    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) return;
        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var style = new GUIStyle(GUI.skin.box)
        {
            fontSize = 16,
            alignment = TextAnchor.UpperLeft,
            wordWrap = true
        };

        string text = msg;
        if (ready)
        {
            int cx = playerCell % Cols, cy = playerCell / Cols;
            var reg = CurrentRegion;
            text = string.Format("Kun: {0:0.0}   Yurilgan: {1:0} km\nJoy: {2:0.0}°, {3:0.0}°  {5}\n{4}",
                days, totalKm, cy + 0.5f - 90f, cx + 0.5f - 180f, msg, reg != null ? reg.name : "");
        }
        GUI.Box(new Rect(10, 110, 320, 130), text, style);
    }
}
