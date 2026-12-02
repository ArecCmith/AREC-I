using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class WorldMapSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public LairSystem lairs;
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

    void Start()
    {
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
        if (lairs != null) lairs.MarkMapsSeen();
        mapUi.SetActive(true);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        travel.locked = false;
        camCtrl.topLat = 90f;
        ApplyPlayZoom();
        cam.orthographicSize = Mathf.Clamp(savedSize, playMin, playMax);
        var p = travel.CellWorldPos(travel.PlayerCell);
        cam.transform.position = new Vector3(p.x, p.y, cam.transform.position.z);
        mapUi.SetActive(false);
        foreach (var t in lairLabels.Values) t.gameObject.SetActive(false);
    }

    // ---------- belgi ----------

    void SetWaypoint(float lat, float lon)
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
            sr.sortingOrder = 12;
            if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
            wpMarker = go.transform;
        }
        wpMarker.gameObject.SetActive(true);
        wpMarker.position = LatLonToWorld(lat, lon);
    }

    public void ClearWaypoint()
    {
        hasWaypoint = false;
        if (wpMarker != null) wpMarker.gameObject.SetActive(false);
    }

    static bool OverUi()
    {
        var es = EventSystem.current;
        if (es == null) return false;
        if (Input.touchCount > 0) return es.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
        return es.IsPointerOverGameObject();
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
        if (WorldToLatLon(w, out lat, out lon)) SetWaypoint(lat, lon);
    }
    // ---------- yangilanish ----------

    void Update()
    {
        if (globeBtn == null) return;
        bool dead = stats != null && stats.IsDead;
        bool showGlobe = !open && !travel.locked && !dead;
        if (globeBtn.activeSelf != showGlobe) globeBtn.SetActive(showGlobe);
        bool newMaps = lairs != null && lairs.NewMaps > 0;
        if (badge.gameObject.activeSelf != newMaps) badge.gameObject.SetActive(newMaps);

        if (wpMarker != null) wpMarker.localScale = Vector3.one * cam.orthographicSize * 0.06f;

        if (open)
        {
            if (dead) { Close(); return; }
            HandleMapTap();
            UpdateLairLabels();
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

    void UpdateLairLabels()
    {
        if (lairs == null) return;
        foreach (var l in lairs.Lairs)
        {
            Text t;
            bool known = lairs.State(l.id).discovered;
            if (!lairLabels.TryGetValue(l.id, out t))
            {
                if (!known) continue;
                t = UiKit.NewText("Lair_" + l.id, canvasRt, 26, TextAnchor.MiddleCenter);
                t.rectTransform.sizeDelta = new Vector2(320f, 40f);
                t.color = new Color(1f, 0.45f, 0.35f);
                t.text = l.name;
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
                sh.effectDistance = new Vector2(2f, -2f);
                lairLabels[l.id] = t;
            }
            Vector3 sp = cam.WorldToScreenPoint(LatLonToWorld(l.lat, l.lon));
            bool on = known && sp.z > 0f && sp.x > 0f && sp.x < Screen.width && sp.y > 0f && sp.y < Screen.height;
            t.gameObject.SetActive(on);
            if (on) t.rectTransform.anchoredPosition = ScreenToCanvas(sp) + new Vector2(0f, 34f);
        }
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
        UiKit.PlaceFixed(gb.rectTransform, Vector2.one, new Vector2(-90f, -190f), new Vector2(130f, 130f));
        var btn = gb.gameObject.AddComponent<Button>();
        btn.targetGraphic = gb;
        btn.onClick.AddListener(Open);
        var gIc = IconDatabase.Load("Icons/ui_icon_globe");
        if (gIc != null)
        {
            var ic = UiKit.NewImage("Icon", gb.transform, Color.white, gIc);
            ic.raycastTarget = false;
            ic.preserveAspect = true;
            UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
        }
        else
        {
            var t = UiKit.NewText("Label", gb.transform, 26, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.text = "Xarita";
        }
        badge = UiKit.NewText("Badge", gb.transform, 42, TextAnchor.MiddleCenter);
        UiKit.PlaceFixed(badge.rectTransform, Vector2.one, new Vector2(-14f, -14f), new Vector2(44f, 44f));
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

        var top = UiKit.NewImage("MapTop", mapRoot, new Color(0.1f, 0.09f, 0.08f, 0.85f), null);
        UiKit.Place(top.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -110f), Vector2.zero);
        var title = UiKit.NewText("Title", top.transform, 40, TextAnchor.MiddleLeft);
        UiKit.Place(title.rectTransform, Vector2.zero, Vector2.one, new Vector2(30f, 0f), new Vector2(-600f, 0f));
        title.text = "Dunyo xaritasi";
        var hint = UiKit.NewText("Hint", top.transform, 26, TextAnchor.MiddleRight);
        UiKit.Place(hint.rectTransform, Vector2.zero, Vector2.one, new Vector2(400f, 0f), new Vector2(-30f, 0f));
        hint.text = "Belgi qo'yish uchun xaritani bosing, o'chirish uchun belgini yana bosing";

        Image cb, xb;
        UiKit.MakeButton(mapRoot, "Belgini o'chirish", ClearWaypoint, 32, out xb);
        UiKit.PlaceFixed(xb.rectTransform, new Vector2(0.5f, 0f), new Vector2(-220f, 70f), new Vector2(400f, 100f));
        UiKit.MakeButton(mapRoot, "Yopish", Close, 34, out cb);
        UiKit.PlaceFixed(cb.rectTransform, new Vector2(0.5f, 0f), new Vector2(220f, 70f), new Vector2(400f, 100f));
        mapUi.SetActive(false);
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