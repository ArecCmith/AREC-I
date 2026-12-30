using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class WorldMapSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    
    public Camera cam;
    public MapCameraController camCtrl;
    public Transform mapQuad;        // BiomeGround (Quad)
    public Material markerMaterial;  // Marker (Sprites/Default)

    [Header("O'yin ko'rinishi (ekran yarim balandligi, km)")]
    public float playMinKm = 60f;
    public float playMaxKm = 250f;

    [Header("Dunyo xaritasi")]
    public float worldMaxSize = 32f;
    public float tapMaxMove = 15f;
    public float tapMaxTime = 0.35f;

    bool open;
    float playMin, playMax;
    float savedSize;

    bool hasWaypoint;
    float wpLat, wpLon;
    Transform wpMarker;

    GameObject globeBtn, mapUi, arrowGo;
    Text badge, arrowText;
    RectTransform arrowRt, arrowTextRt, canvasRt;
    readonly Dictionary<string, Text> lairLabels = new Dictionary<string, Text>();

    Vector2 downPos;
    float downTime;
    bool wasMulti;

    public bool IsOpen { get { return open; } }

    // ---------- dunyo xaritasidagi qatlamlar (chap pastdagi uyalar) ----------
    public enum Layer { City, Faction, Lair, Base, Mark }
    static readonly string[] LayerNames = { "Shaharlar", "Fraksiyalar", "Kuchli\nraqiblar", "Bazalar", "Belgilar" };
    static readonly string[] LayerIcons = { "ui_filter_city", "ui_filter_faction", "ui_filter_lair", "ui_filter_base", "ui_filter_mark" };
    public const float NearHalfKm = 6500f;      // shundan yaqinda yirik shaharlar, inlar va bazalar ham chiqadi
    static WorldMapSystem inst;
    static int off;                             // o'chirilgan qatlamlar

    public static bool WorldOpen { get { return inst != null && inst.open; } }
    // oddiy xaritada hammasi ko'rinadi, uyalar faqat dunyo xaritasiga ta'sir qiladi
    public static bool Shown(Layer l) { return !WorldOpen || (off >> (int)l & 1) == 0; }
    static float HalfKm { get { return inst.cam.orthographicSize / (inst.mapQuad.lossyScale.y / (180f * 111f)); } }
    public static bool Near { get { return WorldOpen && HalfKm < NearHalfKm; } }
    // 0: eng uzoq, 1: eng yaqin
    static float Detail { get { return Mathf.InverseLerp(9000f, 2500f, HalfKm); } }
    // dunyo xaritasidagi rasm (ekran pikselida) va yozuv o'lchami: uzoqda kichik
    public static float Px(float far, float near) { return Mathf.Lerp(far, near, Detail) * Mathf.Max(1f, Screen.height / 1080f); }
    public static int FontSize(int far, int near) { return Mathf.RoundToInt(Mathf.Lerp(far, near, Detail)); }

    void OnDestroy() { if (inst == this) inst = null; }

    void Start()
    {
        inst = this;
        off = PlayerPrefs.GetInt("map_layers_off", 0);
        if (cam == null) cam = Camera.main;
        if (travel == null || mapQuad == null || camCtrl == null)
        {
            Debug.LogError("WorldMapSystem: Travel, Map Quad yoki Cam Ctrl ulanmagan");
            enabled = false;
            return;
        }
        float unitsPerKm = mapQuad.lossyScale.y / (180f * 111f);
        playMin = playMinKm * unitsPerKm;
        playMax = playMaxKm * unitsPerKm;
        ApplyPlayZoom();
        BuildUi();
        StartCoroutine(PreloadPaint());
    }

    void ApplyPlayZoom()
    {
        camCtrl.minSize = playMin;
        camCtrl.maxSize = playMax;
        cam.orthographicSize = Mathf.Clamp(cam.orthographicSize, playMin, playMax);
    }

    Vector3 LatLonToWorld(float lat, float lon)
    {
        Vector3 s = mapQuad.lossyScale;
        float u = (lon + 180f) / 360f;
        float v = (lat + 90f) / 180f;
        return new Vector3(mapQuad.position.x + (u - 0.5f) * s.x, mapQuad.position.y + (v - 0.5f) * s.y, -1.1f);
    }

    bool WorldToLatLon(Vector3 w, out float lat, out float lon)
    {
        Vector3 s = mapQuad.lossyScale;
        float u = (w.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (w.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        lat = v * 180f - 90f;
        lon = u * 360f - 180f;
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    void PlayerLatLon(out float lat, out float lon)
    {
        int cell = travel.PlayerCell;
        lat = cell / 360 + 0.5f - 90f;
        lon = cell % 360 + 0.5f - 180f;
    }

    // ---------- ochish va yopish ----------

    public void Open()
    {
        if (open || travel.locked || travel.IsMoving || (stats != null && stats.IsDead)) return;
        open = true;
        travel.locked = true;
        savedSize = cam.orthographicSize;
        camCtrl.minSize = playMax;
        camCtrl.maxSize = worldMaxSize;
        camCtrl.topLat = travel.mysteryLat;   // sirli orol dunyo xaritasida ko'rinmaydi
        cam.orthographicSize = Mathf.Min(worldMaxSize, playMax * 8f);
        
        mapUi.SetActive(true);
        // juda erta ochilsa ham kutib turiladi, eski xarita ko'rsatilmaydi
        for (int i = 0; i < 2; i++) if (paint[i] == null) MakePaint(i, Resources.Load<Texture2D>(PaintNames[i]));
        SetPaint(true);
    }

    // ---------- chizilgan xarita: ikki yarmi alohida rasm (Resources/Map) ----------
    // Rasm o'yin yuklanayotgan paytda oldindan tayyorlanadi: globus ochilganda ostidagi eski yer ko'rinmaydi
    static readonly string[] PaintNames = { "Map/world_w", "Map/world_e" };
    readonly GameObject[] paint = new GameObject[2];

    System.Collections.IEnumerator PreloadPaint()
    {
        for (int i = 0; i < 2; i++)
        {
            var rq = Resources.LoadAsync<Texture2D>(PaintNames[i]);
            yield return rq;
            MakePaint(i, rq.asset as Texture2D);
        }
        SetPaint(open);
    }

    void MakePaint(int i, Texture2D tex)
    {
        if (paint[i] != null) return;
        if (tex == null) { Debug.LogWarning("Dunyo xaritasi rasmi topilmadi: " + PaintNames[i]); return; }
        var go = new GameObject("WorldPaint" + i);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        sr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "WorldPaint" + i, mainTexture = tex };
        sr.sortingOrder = 3;
        Vector3 s = mapQuad.lossyScale, p = mapQuad.position;
        go.transform.position = new Vector3(p.x + (i == 0 ? -0.25f : 0.25f) * s.x, p.y, -0.35f);
        go.transform.localScale = new Vector3(s.x * 0.5003f / (tex.width / 100f), s.y / (tex.height / 100f), 1f);
        go.SetActive(false);
        paint[i] = go;
    }

    void SetPaint(bool on)
    {
        on &= paint[0] != null && paint[1] != null;
        foreach (var g in paint) if (g != null && g.activeSelf != on) g.SetActive(on);
        var ground = mapQuad.GetComponent<Renderer>();      // ostidagi yer chizilmaydi: telefon qizimaydi
        if (ground != null && ground.enabled == on) ground.enabled = !on;
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        SetPaint(false);
        travel.locked = false;
        camCtrl.topLat = 90f;
        ApplyPlayZoom();
        cam.orthographicSize = Mathf.Clamp(savedSize, playMin, playMax);
        var p = travel.MarkerPos;
        cam.transform.position = new Vector3(p.x, p.y, cam.transform.position.z);
        mapUi.SetActive(false);
        foreach (var t in lairLabels.Values) t.gameObject.SetActive(false);
    }

    // ---------- belgi ----------

    public void SetWaypoint(float lat, float lon)
    {
        hasWaypoint = true;
        wpLat = lat;
        wpLon = lon;
        if (wpMarker == null)
        {
            var go = new GameObject("Waypoint");
            var sr = go.AddComponent<SpriteRenderer>();
            var ic = IconDatabase.Load("Icons/ui_icon_waypoint");
            sr.sprite = ic != null ? ic : UiKit.Circle;
            sr.color = ic != null ? Color.white : new Color(1f, 0.82f, 0.3f);
            sr.sortingOrder = 13;
            // o'z materiali: umumiy materialda rasmi o'yinchi nuqtasiniki bilan almashib qolardi
            sr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Waypoint", mainTexture = sr.sprite.texture };
            wpMarker = go.transform;
        }
        wpMarker.gameObject.SetActive(true);
        wpMarker.position = LatLonToWorld(lat, lon);
    }

    // belgi shu joyda bo'lsagina o'chiriladi (o'yinchi o'zi qo'ygani qoladi)
    public void ClearWaypointAt(float lat, float lon)
    {
        if (hasWaypoint && Mathf.Abs(wpLat - lat) < 0.01f && Mathf.Abs(wpLon - lon) < 0.01f) ClearWaypoint();
    }

    public void ClearWaypoint()
    {
        hasWaypoint = false;
        if (wpMarker != null) wpMarker.gameObject.SetActive(false);
    }

    static bool OverUi()
    {
        return UiBlocker.IsOver(Input.mousePosition);
    }

    void HandleMapTap()
    {
        if (Input.touchCount >= 2) wasMulti = true;
        if (Input.GetMouseButtonDown(0))
        {
            downPos = Input.mousePosition;
            downTime = Time.time;
            wasMulti = Input.touchCount >= 2;
        }
        if (!Input.GetMouseButtonUp(0)) return;
        bool isTap = !wasMulti && ((Vector2)Input.mousePosition - downPos).magnitude < tapMaxMove && Time.time - downTime < tapMaxTime;
        if (!isTap || OverUi()) return;

        Vector3 w = cam.ScreenToWorldPoint(Input.mousePosition);
        if (hasWaypoint && wpMarker != null &&
            ((Vector2)(w - wpMarker.position)).magnitude < cam.orthographicSize * 0.06f)
        {
            ClearWaypoint();
            return;
        }
        float lat, lon;
        if (WorldToLatLon(w, out lat, out lon))
        {
            if (!Shown(Layer.Mark)) Toggle((int)Layer.Mark);     // belgi qo'yilsa, qatlami ham yoqiladi
            SetWaypoint(lat, lon);
        }
    }
    // ---------- yangilanish ----------

    void Update()
    {
        if (globeBtn == null) return;
        bool dead = stats != null && stats.IsDead;
        bool showGlobe = !open && !travel.locked && !dead;
        if (globeBtn.activeSelf != showGlobe) globeBtn.SetActive(showGlobe);
        bool newMaps = false;
        if (badge.gameObject.activeSelf != newMaps) badge.gameObject.SetActive(newMaps);

        if (wpMarker != null && hasWaypoint)
        {
            bool vis = Shown(Layer.Mark);
            if (wpMarker.gameObject.activeSelf != vis) wpMarker.gameObject.SetActive(vis);
            float k = cam.orthographicSize * 0.06f;
            wpMarker.localScale = Vector3.one * k;
            wpMarker.position = LatLonToWorld(wpLat, wpLon) + new Vector3(0f, 1.45f * k, 0f);      // uchi aynan joyni ko'rsatadi
        }

        if (open)
        {
            if (dead) { Close(); return; }
            HandleMapTap();
            
            arrowGo.SetActive(false);
            return;
        }
        UpdateArrow();
    }

    Vector2 ScreenToCanvas(Vector2 screen)
    {
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out local);
        return local;
    }

    

    void UpdateArrow()
    {
        bool show = hasWaypoint && !travel.locked && !(stats != null && stats.IsDead);
        if (!show) { if (arrowGo.activeSelf) arrowGo.SetActive(false); return; }

        Vector3 vp = cam.WorldToViewportPoint(LatLonToWorld(wpLat, wpLon));
        bool inside = vp.x > 0.08f && vp.x < 0.92f && vp.y > 0.16f && vp.y < 0.85f;
        if (arrowGo.activeSelf == inside) arrowGo.SetActive(!inside);
        if (inside) return;

        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        var d = new Vector2((vp.x - 0.5f) * aspect, vp.y - 0.5f);
        if (d.sqrMagnitude < 1e-6f) d = Vector2.up;
        d.Normalize();
        float tx = Mathf.Abs(d.x) > 1e-4f ? (0.42f * aspect) / Mathf.Abs(d.x) : float.MaxValue;
        float ty = Mathf.Abs(d.y) > 1e-4f ? 0.33f / Mathf.Abs(d.y) : float.MaxValue;
        float k = Mathf.Min(tx, ty);
        var screen = new Vector2((0.5f + d.x * k / aspect) * Screen.width, (0.5f + d.y * k) * Screen.height);
        var local = ScreenToCanvas(screen);
        arrowRt.anchoredPosition = local;
        arrowRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
        arrowTextRt.anchoredPosition = local - d * 80f;

        float lat, lon;
        PlayerLatLon(out lat, out lon);
        arrowText.text = Mathf.RoundToInt(PlaceDatabase.DistanceKm(lat, lon, wpLat, wpLon)) + " km";
    }

    // ---------- ko'rinish ----------

    static Sprite MakeArrow()
    {
        int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            float half = (1f - y / (float)(s - 1)) * s * 0.5f;   // tepaga qarab torayadi
            for (int x = 0; x < s; x++)
            {
                bool inTri = Mathf.Abs(x - (s - 1) * 0.5f) <= half;
                px[y * s + x] = inTri ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }

    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("WorldMapUI", 12);
        canvasRt = (RectTransform)canvas.transform;

        // globus tugmasi
        var roundSp = IconDatabase.Load("Icons/ui_round_frame");
        var gb = UiKit.NewImage("Globe", canvas.transform, roundSp != null ? Color.white : UiKit.ButtonColor, roundSp != null ? roundSp : UiKit.Circle);
        UiKit.PlaceFixed(gb.rectTransform, Vector2.one, new Vector2(-90f, -181f), new Vector2(96f, 96f));
        var btn = gb.gameObject.AddComponent<Button>();
        btn.targetGraphic = gb;
        btn.onClick.AddListener(Open);
        var gIc = IconDatabase.Load("Icons/ui_icon_globe");
        if (gIc != null)
        {
            var ic = UiKit.NewImage("Icon", gb.transform, Color.white, gIc);
            ic.raycastTarget = false;
            ic.preserveAspect = true;
            UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(13f, 13f), new Vector2(-13f, -13f));
        }
        else
        {
            var t = UiKit.NewText("Label", gb.transform, 26, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.text = "Xarita";
        }
        badge = UiKit.NewText("Badge", gb.transform, 32, TextAnchor.MiddleCenter);
        UiKit.PlaceFixed(badge.rectTransform, Vector2.one, new Vector2(-10f, -10f), new Vector2(44f, 44f));
        badge.color = new Color(1f, 0.3f, 0.25f);
        badge.text = "!";
        globeBtn = gb.gameObject;

        // strelka
        var holder = UiKit.NewRect("ArrowGroup", canvas.transform);
        UiKit.Place(holder, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        arrowGo = holder.gameObject;

        var arrow = UiKit.NewImage("Arrow", holder, new Color(1f, 0.82f, 0.3f), MakeArrow());
        arrow.raycastTarget = false;
        arrowRt = arrow.rectTransform;
        arrowRt.anchorMin = arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
        arrowRt.sizeDelta = new Vector2(56f, 56f);
        arrow.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);

        arrowText = UiKit.NewText("Distance", holder, 26, TextAnchor.MiddleCenter);
        arrowTextRt = arrowText.rectTransform;
        arrowTextRt.anchorMin = arrowTextRt.anchorMax = new Vector2(0.5f, 0.5f);
        arrowTextRt.sizeDelta = new Vector2(200f, 40f);
        arrowText.color = new Color(1f, 0.85f, 0.4f);
        var ash = arrowText.gameObject.AddComponent<Shadow>();
        ash.effectColor = new Color(0f, 0f, 0f, 0.9f);
        arrowGo.SetActive(false);

        // dunyo xaritasi oynasi
        var mapRoot = UiKit.NewRect("MapUI", canvas.transform);
        UiKit.Place(mapRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        mapUi = mapRoot.gameObject;

        Image cb, xb;
        var light = IconDatabase.Load("Icons/ui_btn_light");
        var xt = UiKit.MakeButton(mapRoot, "Belgini o'chirish", ClearWaypoint, 32, out xb);
        DuelBattle.Skin(xb, xt, light);
        UiKit.PlaceFixed(xb.rectTransform, new Vector2(0.5f, 0f), new Vector2(-130f, 66f), new Vector2(310f, 92f));
        var ct = UiKit.MakeButton(mapRoot, "Yopish", Close, 34, out cb);
        DuelBattle.Skin(cb, ct, light);
        UiKit.PlaceFixed(cb.rectTransform, new Vector2(0.5f, 0f), new Vector2(200f, 66f), new Vector2(310f, 92f));
        for (int i = 0; i < LayerNames.Length; i++) LayerSlot(mapRoot, i);
        mapUi.SetActive(false);
        }
    // ---------- filtr uyalari ----------
    readonly List<Image> slotBg = new List<Image>(), slotIcon = new List<Image>();
    readonly List<Text> slotText = new List<Text>();
    static readonly Color SlotOn = new Color(0.86f, 0.68f, 0.32f, 1f), SlotOff = new Color(0.32f, 0.3f, 0.27f, 0.9f);

    void LayerSlot(Transform parent, int i)
    {
        var edge = UiKit.NewImage("Layer" + i, parent, SlotOn, null);           // hoshiyasi: yoqilgan bo'lsa oltinrang
        UiKit.PlaceFixed(edge.rectTransform, Vector2.zero, new Vector2(74f + i * 116f, 84f), new Vector2(108f, 132f));
        var b = edge.gameObject.AddComponent<Button>();
        b.targetGraphic = edge;
        b.transition = Selectable.Transition.None;
        int k = i;
        b.onClick.AddListener(() => Toggle(k));
        var bg = UiKit.NewImage("Bg", edge.transform, new Color(0.13f, 0.11f, 0.08f, 1f), null);
        bg.raycastTarget = false;
        UiKit.Place(bg.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
        var ic = UiKit.NewImage("Icon", edge.transform, Color.white, WindowArt.Picture(LayerIcons[i]));
        ic.enabled = ic.sprite != null;
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 44f), new Vector2(-12f, -8f));
        var t = UiKit.NewText("Name", edge.transform, 18, TextAnchor.MiddleCenter);
        t.text = LayerNames[i];
        t.raycastTarget = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 11;
        t.resizeTextMaxSize = 18;
        UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(6f, 6f), new Vector2(-6f, 44f));
        slotBg.Add(edge);
        slotIcon.Add(ic);
        slotText.Add(t);
        PaintSlot(i);
    }

    void Toggle(int i)
    {
        off ^= 1 << i;
        PlayerPrefs.SetInt("map_layers_off", off);
        PaintSlot(i);
    }

    void PaintSlot(int i)
    {
        bool on = (off >> i & 1) == 0;
        slotBg[i].color = on ? SlotOn : SlotOff;
        slotIcon[i].color = on ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.45f);
        slotText[i].color = on ? new Color(0.95f, 0.9f, 0.78f) : new Color(0.55f, 0.52f, 0.47f);
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        return hasWaypoint ? wpLat.ToString(CultureInfo.InvariantCulture) + "|" + wpLon.ToString(CultureInfo.InvariantCulture) : "";
    }

    public void LoadSave(string s)
    {
        ClearWaypoint();
        if (string.IsNullOrEmpty(s)) return;
        string[] f = s.Split('|');
        float lat, lon;
        if (f.Length >= 2 &&
            float.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
            float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lon))
            SetWaypoint(lat, lon);
    }
}