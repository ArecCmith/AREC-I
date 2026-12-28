using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HudBuilder : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public SaveSystem saveSystem;
    public PlaceLayer places;
    public RestSystem rest;
    public GroundSystem ground;
    public DeathSystem death;
    public CraftingSystem crafting;

    [Header("Yangi interfeys")]
    public ProfilePanel profile;
    public PetSystem pet;
    
    public RadiationSystem radiation;
    public QuickSlots quick;
    public PetWindow petWindow;

    [Header("Ranglar")]
    public Color panelColor = new Color(0.12f, 0.11f, 0.09f, 0.88f);
    public Color buttonColor = new Color(0.34f, 0.28f, 0.20f, 1f);
    public Color textColor = new Color(0.95f, 0.92f, 0.85f, 1f);
    public Color warnColor = new Color(1f, 0.35f, 0.3f, 1f);
    [Header("Yuqori panel (uyalar panelga nisbatan, 0..1)")]
    public float topBarHeight = 110f;
    public Rect healthSlot = new Rect(0.03f, 0.14f, 0.28f, 0.72f);
    public Rect foodSlot = new Rect(0.33f, 0.14f, 0.12f, 0.72f);
    public Rect waterSlot = new Rect(0.465f, 0.14f, 0.12f, 0.72f);
    public Rect energySlot = new Rect(0.60f, 0.14f, 0.12f, 0.72f);
    public Rect clockSlot = new Rect(0.735f, 0.14f, 0.2f, 0.72f);
    public Rect menuSlot = new Rect(0.945f, 0.08f, 0.045f, 0.84f);
    [Header("Pastki panel")]
    public float bottomMargin = 40f;   // panel chetlaridan tugmalargacha
    public float bottomGap = 18f;      // tugmalar orasidagi masofa
    public float radWeight = 1.8f;     // radiatsiya o'lchagichi boshqa tugmalardan necha baravar keng
    RectTransform topRt, hpRt, foodRt, waterRt, energyRt, clockRt, menuRt, hpFill;

    static readonly string[] BiomeNames = { "Cho'l", "Dasht", "O'rmon", "Tundra", "Muz" };
    static readonly Color ActiveIcon = new Color(0.22f, 0.17f, 0.12f, 1f);
    static readonly Color LockedIcon = new Color(1f, 1f, 1f, 0.4f);

    class BarBtn
    {
        public Image frame, icon;
        public Text label, badge;
        public Sprite iconSprite;
    }

    Font font;
    Sprite circle, frameSp, frameActiveSp, roundSp, lockSp;
    RectTransform safeRoot;
    Rect lastSafe;

    Text healthText, foodText, waterText, energyText, dayText, regionText, msgText;
    GameObject bottomBar, quickBar, deadPanel, msgPanel, topBar, topRight, radPanel;
    BarBtn petBtn, profileBtn, invBtn, searchBtn, craftBtn, menuBtn, shopBtn;
    public static RectTransform CraftButton, SearchButton;   // hikoyadagi ko'rsatkich uchun
    Image houseMark;   // qidiruv tugmasi ustidagi belgi: qop, jeton yoki uycha
    DeathSystem deathSys;
    Sprite bagIcon, tokenIcon, houseIcon;
    Text radText, radInfo;
    readonly BarBtn[] quickBtns = new BarBtn[QuickSlots.Max];
    readonly Text[] quickCounts = new Text[QuickSlots.Max];
    float lastRate = -1f;

    void Start()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        circle = MakeCircle();
        frameSp = IconDatabase.Load("Icons/ui_btn_frame");
        frameActiveSp = IconDatabase.Load("Icons/ui_btn_frame_active");
        roundSp = IconDatabase.Load("Icons/ui_round_frame");
        lockSp = IconDatabase.Load("Icons/ui_icon_lock");
        EnsureEventSystem();
        Build();
    }

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ---------- yordamchilar ----------

    static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
    }

    static void PlaceFixed(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        Place(rt, anchor, anchor, pos - size * 0.5f, pos + size * 0.5f);
    }

    RectTransform NewRect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    Image NewImage(string n, Transform parent, Color col, Sprite sp)
    {
        var rt = NewRect(n, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = col;
        img.sprite = sp;
        return img;
    }

    Text NewText(string n, Transform parent, int size, TextAnchor align)
    {
        var rt = NewRect(n, parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = textColor;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        return t;
    }

    void AddShadow(Text t)
    {
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
        sh.effectDistance = new Vector2(2f, -2f);
    }

    void AddButton(Image img, UnityEngine.Events.UnityAction onClick)
    {
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var cb = b.colors;
        cb.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        b.colors = cb;
        b.onClick.AddListener(onClick);
    }

    Text MakeButton(Transform parent, string label, Sprite sp, UnityEngine.Events.UnityAction onClick, int fontSize, out RectTransform rt)
    {
        var img = NewImage(label, parent, buttonColor, sp);
        rt = img.rectTransform;
        AddButton(img, onClick);
        var t = NewText("Label", img.transform, fontSize, TextAnchor.MiddleCenter);
        Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.text = label;
        return t;
    }

    // Ramka + ikonka tugmasi (rasm bo'lmasa, matn)
    BarBtn IconButton(Transform parent, string iconName, string fallback, UnityEngine.Events.UnityAction act,
                      Vector2 anchor, Vector2 pos, float size)
    {
        var img = NewImage(fallback, parent, frameSp != null ? Color.white : buttonColor, frameSp);
        PlaceFixed(img.rectTransform, anchor, pos, new Vector2(size, size));
        AddButton(img, act);
        var bb = new BarBtn { frame = img };
        var ic = IconDatabase.Load("Icons/" + iconName);
        if (ic != null)
        {
            bb.iconSprite = ic;
            bb.icon = NewImage("Icon", img.transform, Color.white, ic);
            bb.icon.raycastTarget = false;
            bb.icon.preserveAspect = true;
            Place(bb.icon.rectTransform, Vector2.zero, Vector2.one, new Vector2(size * 0.22f, size * 0.22f), new Vector2(-size * 0.22f, -size * 0.22f));
        }
        else
        {
            bb.label = NewText("Label", img.transform, 22, TextAnchor.MiddleCenter);
            Place(bb.label.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            bb.label.text = fallback;
        }
        bb.badge = NewText("Badge", img.transform, 52, TextAnchor.MiddleCenter);
        PlaceFixed(bb.badge.rectTransform, Vector2.one, new Vector2(-16f, -16f), new Vector2(56f, 56f));
        bb.badge.horizontalOverflow = HorizontalWrapMode.Overflow;
        bb.badge.verticalOverflow = VerticalWrapMode.Overflow;   // sig'masa ham chizilsin
        bb.badge.fontStyle = FontStyle.Bold;
        bb.badge.color = warnColor;
        bb.badge.text = "!";
        AddShadow(bb.badge);
        bb.badge.gameObject.SetActive(false);
        return bb;
    }

    void SetLook(BarBtn b, bool active, bool locked)
    {
        if (b == null) return;
        if (frameSp != null) b.frame.sprite = active && frameActiveSp != null ? frameActiveSp : frameSp;
        else b.frame.color = active ? UiKit.ActiveColor : buttonColor;
        if (b.icon != null)
        {
            b.icon.sprite = locked && lockSp != null ? lockSp : b.iconSprite;
            b.icon.color = locked ? LockedIcon : active ? ActiveIcon : Color.white;
        }
    }

    // Chetlari yumshoq qora soya
    static Sprite MakeSoft()
    {
        int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Min(x, s - 1 - x) / (s * 0.5f);
                float dy = Mathf.Min(y, s - 1 - y) / (s * 0.5f);
                float a = Mathf.Clamp01(Mathf.Min(dx, dy) * 3f);
                a = a * a * (3f - 2f * a);
                px[y * s + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(24f, 24f, 24f, 24f));
    }

    Text StatAt(Transform parent, Vector2 pos, Color col, string iconName)
    {
        var sp = IconDatabase.Load("Icons/ui_icon_" + iconName);
        var icon = NewImage("Icon_" + iconName, parent, col, sp != null ? sp : circle);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        PlaceFixed(icon.rectTransform, new Vector2(0f, 1f), pos + new Vector2(23f, 0f), new Vector2(46f, 46f));
        var t = NewText("Value_" + iconName, parent, 38, TextAnchor.MiddleLeft);
        PlaceFixed(t.rectTransform, new Vector2(0f, 1f), pos + new Vector2(136f, 0f), new Vector2(160f, 50f));
        AddShadow(t);
        return t;
    }

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // botiq uya: ichida belgi va qiymat
    RectTransform Slot(string n, Sprite slotSp, string icon, Color iconCol, bool iconRight, out Text value)
    {
        var s = NewImage(n, topRt, slotSp != null ? Color.white : new Color(0.08f, 0.06f, 0.05f, 0.9f), slotSp);
        if (slotSp != null && slotSp.border != Vector4.zero) s.type = Image.Type.Sliced;
        s.raycastTarget = false;

        var sp = IconDatabase.Load("Icons/ui_icon_" + icon);
        var ic = NewImage("Icon", s.transform, iconCol, sp != null ? sp : circle);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        var irt = ic.rectTransform;
        float side = iconRight ? 1f : 0f;
        irt.anchorMin = new Vector2(side, 0.14f);
        irt.anchorMax = new Vector2(side, 0.86f);
        irt.pivot = new Vector2(side, 0.5f);
        irt.anchoredPosition = new Vector2(iconRight ? -16f : 16f, 0f);
        irt.sizeDelta = Vector2.zero;
        var arf = ic.gameObject.AddComponent<AspectRatioFitter>();
        arf.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        arf.aspectRatio = 1f;

        value = NewText("Value", s.transform, 44, iconRight ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
        value.fontStyle = FontStyle.Bold;
        value.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(value.rectTransform, Vector2.zero, Vector2.one,
              iconRight ? new Vector2(18f, 0f) : new Vector2(90f, 0f),
              iconRight ? new Vector2(-90f, 0f) : new Vector2(-16f, 0f));
        AddShadow(value);
        return s.rectTransform;
    }

    void BuildTop()
    {
        var barSp = IconDatabase.Load("Icons/ui_topbar");
        var slotSp = IconDatabase.Load("Icons/ui_slot");
        var fillSp = IconDatabase.Load("Icons/ui_bar_fill");

        // butun eni bo'ylab yaxlit tasma
        var bar = NewImage("TopBar", safeRoot, barSp != null ? Color.white : panelColor, barSp);
        if (barSp != null && barSp.border != Vector4.zero) bar.type = Image.Type.Sliced;
        topRt = bar.rectTransform;
        topBar = bar.gameObject;
        topRight = bar.gameObject;

        // sog'liq: yashil to'lib boruvchi chiziq bilan
        hpRt = Slot("Health", slotSp, "health", Color.white, false, out healthText);
        var fillArea = NewRect("FillArea", hpRt);
        Place(fillArea, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f));
        fillArea.SetAsFirstSibling();
        var fill = NewImage("Fill", fillArea, fillSp != null ? Color.white : new Color(0.35f, 0.75f, 0.25f), fillSp);
        if (fillSp != null && fillSp.border != Vector4.zero) fill.type = Image.Type.Sliced;
        fill.raycastTarget = false;
        hpFill = fill.rectTransform;
        Place(hpFill, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        foodRt = Slot("Food", slotSp, "food", new Color(1f, 0.75f, 0.45f), false, out foodText);
        waterRt = Slot("Water", slotSp, "water", new Color(0.55f, 0.75f, 1f), false, out waterText);
        energyRt = Slot("Energy", slotSp, "energy", new Color(1f, 0.85f, 0.4f), false, out energyText);
        clockRt = Slot("Clock", slotSp, "day", Color.white, true, out dayText);
        dayText.fontSize = 36;

        menuBtn = IconButton(topRt, "ui_icon_menu", "Menyu", OnMenu, Vector2.one, Vector2.zero, 80f);
        menuRt = menuBtn.frame.rectTransform;

        regionText = NewText("Region", topRt, 10, TextAnchor.MiddleCenter);
        regionText.gameObject.SetActive(false);

        ApplyTop();
    }

    void ApplyTop()
    {
        if (topRt == null) return;
        Place(topRt, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -topBarHeight), Vector2.zero);
        PlaceArea(hpRt, healthSlot);
        PlaceArea(foodRt, foodSlot);
        PlaceArea(waterRt, waterSlot);
        PlaceArea(energyRt, energySlot);
        PlaceArea(clockRt, clockSlot);
        PlaceArea(menuRt, menuSlot);
    }

    static Sprite MakeCircle()
    {
        int s = 128;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                float a = Mathf.Clamp01((1f - d) * 20f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }
    // ---------- qurish ----------

    void Build()
    {
        var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;

        safeRoot = NewRect("SafeArea", canvasGo.transform);
        Place(safeRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ApplySafeArea();

        BuildTop();
        BuildMessage();
        BuildBottom();
        BuildQuick();
        BuildRadPanel();
        BuildDead();
    }
    void BuildMessage()
    {
        msgPanel = NewImage("Message", safeRoot, new Color(0f, 0f, 0f, 0.55f), null).gameObject;
        msgPanel.GetComponent<Image>().raycastTarget = false;
        Place((RectTransform)msgPanel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
              new Vector2(40f, -300f), new Vector2(-40f, -185f));
        msgText = NewText("Text", msgPanel.transform, 32, TextAnchor.MiddleCenter);
        Place(msgText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-16f, -6f));
    }
    // tugma eniga cho'ziladi; ramka chetlari belgilangan bo'lsa, buzilmaydi
    void Flex(Image img, float weight)
    {
        var le = img.gameObject.AddComponent<LayoutElement>();
        le.flexibleWidth = weight;
        le.preferredWidth = 0f;
        le.minWidth = 0f;
        if (img.sprite != null && img.sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
    }

    void BuildBottom()
    {
        var barSp = IconDatabase.Load("Icons/ui_bar_bottom");
        var bottom = NewImage("BottomBar", safeRoot, barSp != null ? Color.white : panelColor, barSp).rectTransform;
        bottomBar = bottom.gameObject;
        Place(bottom, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 140f));

        // tugmalar qatori: panelning butun eni bo'ylab
        var row = NewRect("Row", bottom);
        Place(row, Vector2.zero, Vector2.one, new Vector2(bottomMargin, 14f), new Vector2(-bottomMargin, -14f));
        var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = bottomGap;
        hl.childControlWidth = true;
        hl.childControlHeight = true;
        hl.childForceExpandWidth = true;
        hl.childForceExpandHeight = true;

        var z = Vector2.zero;
        float bs = 112f;
        shopBtn = IconButton(row, "ui_icon_shop", "Do'kon", OnShop, z, z, bs);
        Flex(shopBtn.frame, 1f);
        petBtn = IconButton(row, "ui_icon_pet", "Hayvon", OnPet, z, z, bs);
        Flex(petBtn.frame, 1f);
        profileBtn = IconButton(row, "ui_icon_profile", "Profil", OnProfile, z, z, bs);
        Flex(profileBtn.frame, 1f);

        // radiatsiya o'lchagichi (kengroq)
        var radSp = IconDatabase.Load("Icons/ui_rad_frame");
        var radFrame = NewImage("Radiation", row, radSp != null ? Color.white : new Color(0.15f, 0.2f, 0.18f, 1f), radSp);
        Flex(radFrame, radWeight);
        AddButton(radFrame, OnRadiation);
        var radIc = IconDatabase.Load("Icons/ui_icon_radiation");
        if (radIc != null)
        {
            var ri = NewImage("Icon", radFrame.transform, new Color(0.85f, 0.95f, 0.7f), radIc);
            ri.raycastTarget = false;
            ri.preserveAspect = true;
            PlaceFixed(ri.rectTransform, new Vector2(0f, 0.5f), new Vector2(66f, 0f), new Vector2(58f, 58f));
        }
        radText = NewText("Dose", radFrame.transform, 46, TextAnchor.MiddleRight);
        Place(radText.rectTransform, Vector2.zero, Vector2.one, new Vector2(100f, 0f), new Vector2(-36f, 0f));
        AddShadow(radText);

        invBtn = IconButton(row, "ui_icon_inventory", "Inventar", OnInventory, z, z, bs);
        Flex(invBtn.frame, 1f);
        searchBtn = IconButton(row, "ui_icon_search", "Qidirish", OnSearch, z, z, bs);
        SearchButton = searchBtn.frame.rectTransform;
        Flex(searchBtn.frame, 1f);
        houseMark = NewImage("House", searchBtn.frame.transform, Color.white, IconDatabase.Load("Icons/ui/ui_icon_house"));
        houseMark.raycastTarget = false;
        houseMark.preserveAspect = true;
        PlaceFixed(houseMark.rectTransform, Vector2.one, new Vector2(-14f, -14f), new Vector2(bs * 0.5f, bs * 0.5f));
        houseMark.gameObject.SetActive(false);
        craftBtn = IconButton(row, "ui_icon_workshop", "Ustaxona", OnCraft, z, z, bs);
        CraftButton = craftBtn.frame.rectTransform;
        Flex(craftBtn.frame, 1f);
    }

    void OnShop()
    {
        CloseAll();
        if (travel != null) travel.SetMessage("Do'kon tez orada ochiladi");
    }

    void BuildQuick()
    {
        quickBar = NewRect("QuickBar", safeRoot).gameObject;
        Place((RectTransform)quickBar.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // dam olish
        var restImg = NewImage("Rest", quickBar.transform, roundSp != null ? Color.white : buttonColor, roundSp != null ? roundSp : circle);
        PlaceFixed(restImg.rectTransform, new Vector2(1f, 0f), new Vector2(-90f, 210f), new Vector2(96f, 96f));
        AddButton(restImg, OnRestBtn);
        var ri = IconDatabase.Load("Icons/ui_icon_rest");
        if (ri != null)
        {
            var ic = NewImage("Icon", restImg.transform, Color.white, ri);
            ic.raycastTarget = false;
            ic.preserveAspect = true;
            Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(13f, 13f), new Vector2(-13f, -13f));
        }
        else
        {
            var t = NewText("Label", restImg.transform, 28, TextAnchor.MiddleCenter);
            Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.text = "Dam\nolish";
        }

        // tanlangan narsalar
        for (int i = 0; i < QuickSlots.Max; i++)
        {
            var f = NewImage("Quick" + i, quickBar.transform, frameSp != null ? Color.white : buttonColor, frameSp);
            PlaceFixed(f.rectTransform, new Vector2(1f, 0f), new Vector2(-90f, 311f + i * 94f), new Vector2(84f, 84f));
            int idx = i;
            AddButton(f, () => UseQuick(idx));
            var ic = NewImage("Icon", f.transform, Color.white, null);
            ic.raycastTarget = false;
            ic.preserveAspect = true;
            Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(13f, 13f), new Vector2(-13f, -13f));
            var nm = NewText("Name", f.transform, 20, TextAnchor.MiddleCenter);
            Place(nm.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            var ct = NewText("Count", f.transform, 22, TextAnchor.LowerRight);
            Place(ct.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-10f, -4f));
            AddShadow(ct);
            quickBtns[i] = new BarBtn { frame = f, icon = ic, label = nm };
            quickCounts[i] = ct;
            f.gameObject.SetActive(false);
        }
    }

    void BuildRadPanel()
    {
        var p = NewImage("RadPanel", safeRoot, panelColor, null);
        PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 560f));
        radPanel = p.gameObject;
        var title = NewText("Title", p.transform, 42, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -80f), new Vector2(-20f, -10f));
        title.text = "Radiatsiya";
        radInfo = NewText("Info", p.transform, 28, TextAnchor.UpperLeft);
        Place(radInfo.rectTransform, Vector2.zero, Vector2.one, new Vector2(40f, 120f), new Vector2(-40f, -95f));
        RectTransform crt;
        MakeButton(p.transform, "Yopish", null, () => radPanel.SetActive(false), 34, out crt);
        Place(crt, new Vector2(0.3f, 0f), new Vector2(0.7f, 0f), new Vector2(0f, 20f), new Vector2(0f, 100f));
        if (petWindow != null) petWindow.Close();
        radPanel.SetActive(false);
    }

    void BuildDead()
    {
        var dead = NewImage("DeadPanel", safeRoot, panelColor, null).rectTransform;
        deadPanel = dead.gameObject;
        PlaceFixed(dead, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 340f));
        var dt = NewText("Text", dead, 48, TextAnchor.MiddleCenter);
        Place(dt.rectTransform, new Vector2(0f, 0.5f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -20f));
        dt.text = "Siz halok bo'ldingiz";
        RectTransform rrt;
        MakeButton(dead, "Qayta boshlash", null, OnRestart, 40, out rrt);
        Place(rrt, new Vector2(0.15f, 0.1f), new Vector2(0.85f, 0.45f), Vector2.zero, Vector2.zero);
        deadPanel.SetActive(false);
    }

    void ApplySafeArea()
    {
        if (safeRoot == null) return;
        Rect sa = Screen.safeArea;
        if (sa == lastSafe) return;
        lastSafe = sa;
        Vector2 min = sa.position;
        Vector2 max = sa.position + sa.size;
        min.x /= Screen.width; min.y /= Screen.height;
        max.x /= Screen.width; max.y /= Screen.height;
        safeRoot.anchorMin = min;
        safeRoot.anchorMax = max;
        safeRoot.offsetMin = Vector2.zero;
        safeRoot.offsetMax = Vector2.zero;
    }
    // ---------- yangilash ----------

    void Update()
    {
        if (safeRoot == null) return;
        ApplySafeArea();

        bool dead = stats != null && stats.IsDead;
        bool inBattle = travel != null && travel.locked && !dead;

        if (stats != null)
        {
            healthText.text = Mathf.CeilToInt(stats.health).ToString();
            foodText.text = Mathf.CeilToInt(stats.food).ToString();
            waterText.text = Mathf.CeilToInt(stats.water).ToString();
            energyText.text = Mathf.CeilToInt(stats.energy).ToString();
            healthText.color = stats.health <= 25f ? warnColor : textColor;
            foodText.color = stats.food <= stats.lowLevel ? warnColor : textColor;
            waterText.color = stats.water <= stats.lowLevel ? warnColor : textColor;
            energyText.color = stats.energy <= 15f ? warnColor : textColor;
            if (hpFill != null)
                hpFill.anchorMax = new Vector2(Mathf.Clamp01(stats.health / Mathf.Max(1f, stats.maxHealth)), 1f);
            hpFill.GetComponent<Image>().color = stats.health <= 25f ? new Color(1f, 0.45f, 0.4f) : Color.white;
        }
        ApplyTop();
        {
        }

        if (travel != null)
        {
            dayText.text = GameClock.Format(travel.Days);
            var reg = travel.CurrentRegion;
            string regName = reg != null ? reg.name : BiomeNames[Mathf.Clamp(travel.CurrentBiome, 0, 4)];
            var place = places != null ? places.CurrentPlace : null;
            regionText.text = place != null ? place.name + "  |  " + regName : regName;
            if (msgPanel.activeSelf) msgPanel.SetActive(false);
        }

        UpdateRadiation();
        UpdateQuick();

        SetLook(shopBtn, false, false);
        SetLook(petBtn, (petWindow != null && petWindow.IsOpen) || (profile != null && profile.IsPetOpen), pet == null || !pet.HasPet);
        SetLook(profileBtn, profile != null && profile.IsProfileOpen, false);
        SetLook(invBtn, inventory != null && inventory.IsOpen, false);
        SetLook(searchBtn, ground != null && ground.IsOpen, false);
        if (houseMark != null)
        {
            if (deathSys == null) deathSys = FindFirstObjectByType<DeathSystem>();
            Sprite badge = null;
            if (deathSys != null && deathSys.BagHere())
                badge = bagIcon != null ? bagIcon : (bagIcon = IconDatabase.Load("Icons/death_bag"));
            else if (deathSys != null && deathSys.TokenHere())
                badge = tokenIcon != null ? tokenIcon : (tokenIcon = IconDatabase.Load("Icons/death_token"));
            else if (FactionMapView.Instance != null && FactionMapView.Instance.FactionHere() != null)
                badge = houseIcon != null ? houseIcon : (houseIcon = IconDatabase.Load("Icons/ui/ui_icon_house"));
            bool on = badge != null;
            if (on && houseMark.sprite != badge) houseMark.sprite = badge;
            if (houseMark.gameObject.activeSelf != on) houseMark.gameObject.SetActive(on);
        }
        SetLook(craftBtn, crafting != null && crafting.IsOpen, false);
        SetLook(menuBtn, saveSystem != null && saveSystem.MenuOpen, false);

        petBtn.badge.gameObject.SetActive(pet != null && pet.HasPet && !pet.CanFight);
        if (profileBtn != null && profileBtn.badge != null)
            profileBtn.badge.gameObject.SetActive(LevelMedalSystem.Instance != null && LevelMedalSystem.Instance.PendingCount > 0 &&
                                      !(profile != null && profile.IsProfileOpen));

        bottomBar.SetActive(!dead && !inBattle);
        topBar.SetActive(!inBattle);
        topRight.SetActive(!inBattle);
        quickBar.SetActive(!dead && !inBattle);
        deadPanel.SetActive(dead);
        if (dead || inBattle || (RadiationSystem.Instance != null && !RadiationSystem.Instance.Active)) radPanel.SetActive(false);
    }

    float CurrentRate(out bool safe)
    {
        safe = false;
        if (travel == null || radiation == null) return 0f;
        int cell = travel.PlayerCell;
        safe = ground != null && ground.IsRadProtected(cell);
        return safe ? 0f : radiation.ZoneRate(cell);
    }

    void UpdateRadiation()
    {
        if (stats == null) return;
        bool safe;
        float rate = CurrentRate(out safe);
        radText.text = Mathf.FloorToInt(stats.radiation).ToString();
        float start = radiation != null ? radiation.startDose : 100f;
        radText.color = stats.radiation >= start ? warnColor
                      : rate > 0f ? new Color(1f, 0.85f, 0.3f)
                      : new Color(0.7f, 0.95f, 0.6f);
        if (rate > 0f && lastRate == 0f && travel != null) travel.SetMessage("Diqqat: radioaktiv hudud! (+" + rate.ToString("0.0") + "/soat)");
        lastRate = rate;

        if (radPanel.activeSelf)
        {
            float f = radiation != null ? radiation.Factor() : 0f;
            string here = safe ? "Uyda himoyadasiz, doza oshmaydi" : rate > 0f ? "Bu yerda: +" + rate.ToString("0.0") + " soatiga" : "Bu yer toza, doza oshmaydi";
            string effect = f <= 0f ? "Hozircha ta'sir yo'q"
                : "Maks. sog'liq -" + Mathf.RoundToInt(radiation.healthPenalty * f) +
                  ", maks. ochko -" + Mathf.RoundToInt(radiation.apPenalty * f) +
                  ", maks. energiya -" + Mathf.RoundToInt(radiation.energyPenalty * f) +
                  ", sog'liq soatiga -" + (radiation.damagePerHour * f).ToString("0.#");
            radInfo.text = "Doza: " + Mathf.FloorToInt(stats.radiation) + "\n" + here +
                           "\n\nHozirgi ta'sir: " + effect +
                           "\n\nDoza " + Mathf.RoundToInt(start) + " dan oshsa, kuch kamayadi, har +50 da ikki baravar." +
                           "\nDozani antiradin va toza suv kamaytiradi. Himoyali uyda doza oshmaydi.";
        }
    }

    void UpdateQuick()
    {
        var ids = quick != null ? quick.Ids : null;
        for (int i = 0; i < QuickSlots.Max; i++)
        {
            var b = quickBtns[i];
            if (b == null || b.frame == null) continue;
            bool has = ids != null && i < ids.Count && ItemDatabase.Get(ids[i]) != null;
            if (b.frame.gameObject.activeSelf != has) b.frame.gameObject.SetActive(has);
            if (!has) continue;
            var d = ItemDatabase.Get(ids[i]);
            var sp = IconDatabase.Item(d.id);
            b.icon.sprite = sp;
            b.icon.enabled = sp != null;
            b.label.text = sp != null ? "" : d.name;
            int n = inventory != null ? inventory.Count(d.id) : 0;
            quickCounts[i].text = n.ToString();
            b.icon.color = n > 0 ? Color.white : LockedIcon;
        }
    }

    // ---------- tugmalar ----------

    void CloseAll()
    {
        if (inventory != null) inventory.Close();
        if (ground != null) ground.Close();
        if (crafting != null) crafting.Close();
        if (profile != null) profile.Close();
        radPanel.SetActive(false);
    }

    void OnPet()
    {
        if (pet == null || !pet.HasPet)
        {
            if (travel != null) travel.SetMessage("Hamroh hali yo'q: barcha ayiq titullarini to'plang");
            return;
        }
        bool was = petWindow != null ? petWindow.IsOpen : (profile != null && profile.IsPetOpen);
        CloseAll();
        if (was) return;
        if (petWindow != null) petWindow.Open();
        else if (profile != null) profile.OpenPet();
    }

    void OnProfile()
    {
        if (profile == null) return;
        bool was = profile.IsProfileOpen;
        CloseAll();
        if (!was) profile.OpenProfile();
    }

    void OnInventory()
    {
        if (inventory == null) return;
        bool was = inventory.IsOpen;
        CloseAll();
        if (!was) inventory.Toggle();
    }

    void OnSearch()
    {
        if (ground == null) { if (stats != null) stats.Search(); return; }
        bool was = ground.IsOpen;
        CloseAll();
        if (!was) ground.Toggle();
    }

    void OnCraft()
    {
        if (crafting == null) return;
        bool was = crafting.IsOpen;
        CloseAll();
        if (!was) crafting.Toggle();
    }

    void OnRadiation()
    {
        bool was = radPanel.activeSelf;
        CloseAll();
        radPanel.SetActive(!was);
    }

    void OnMenu() { CloseAll(); if (saveSystem != null) saveSystem.ToggleMenu(); }

    void OnRestart()
    {
        if (death != null) death.Respawn();
        else if (stats != null) stats.Restart();
    }

    void OnRestBtn() { CloseAll(); if (rest != null) rest.Open(); }

    void UseQuick(int i)
    {
        if (quick == null || inventory == null || travel == null || i >= quick.Ids.Count) return;
        if (travel.locked || travel.IsMoving) return;
        var d = ItemDatabase.Get(quick.Ids[i]);
        if (d == null) return;
        if (inventory.Count(d.id) <= 0) { travel.SetMessage(d.name + " tugagan"); return; }
        int had = inventory.Count(d.id);
        inventory.Use(d);
        travel.SetMessage(inventory.Note);
        if (inventory.Count(d.id) == had) Toast.Show(inventory.Note, 1.5f);   // yeyilmadi: sababi
    }
}