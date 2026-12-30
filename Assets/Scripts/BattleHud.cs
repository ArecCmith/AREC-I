using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Jang ekrani: chapda o'yinchi va qurollar, o'ngda raqiblar, o'rtada jang maydoni
public class BattleHud : MonoBehaviour
{
    public GridBattle battle;
    public Inventory inventory;
    public SurvivalStats stats;
    public EncounterSystem encounters;

    [Header("Ko'rinish")]
    public string playerName = "Omon qoluvchi";
    public float cardBorderScale = 2f;    // kartochka chetlari qalinligi (katta qiymat: ingichkaroq)
    public float unitCardHeight = 190f;   // o'yinchi va raqib kartochkasining balandligi
    public float columnPad = 14f;
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);   // ustunlar qog'ozi rangi
    public Vector4 unitBorder = new Vector4(0.016f, 0.085f, 0.016f, 0.16f);   // kartochka chetlari: chap, past, o'ng, tepa (o'lchamiga nisbatan)

    static readonly Color Cream = new Color(0.92f, 0.88f, 0.78f, 1f);
    static readonly Color HpColor = new Color(0.55f, 0.9f, 0.35f);
    static readonly Color DefColor = new Color(0.45f, 0.65f, 1f);
    static readonly Color ApOn = new Color(0.95f, 0.65f, 0.1f);
    static readonly Color ApOff = new Color(0.45f, 0.38f, 0.3f, 0.5f);

    class SlotUi
    {
        public Image bg, icon, strip;
        public Text name, dmg, ammo;
        public LayoutElement le;
        public RectTransform costRow;
        public int costShown = -1;
    }
    class EnemyUi { public Image bg; public CanvasGroup group; public Text hp, def; }

    GameObject root;
    RectTransform weaponContent, enemyContent;
    Text pHp, pDef;
    Image pPortrait;
    readonly List<Image> apDots = new List<Image>();
    RectTransform apRow;
    readonly List<SlotUi> slotUis = new List<SlotUi>();
    readonly List<EnemyUi> enemyUis = new List<EnemyUi>();
    Button endTurnBtn;
    int builtEnemyCount = -1, builtSlotCount = -1;
    Sprite unitSp, weaponSp, btnGreenSp, bgSp;

    void Start()
    {
        if (battle == null)
        {
            Debug.LogError("BattleHud: Battle ulanmagan");
            enabled = false;
            return;
        }
        Build();
        root.SetActive(false);
    }

    // ---------- yordamchilar ----------
    // qirqilgan rasmga chetlarni (Border) nisbat bo'yicha beradi
    static Sprite WithBorder(Sprite s, Vector4 f)
    {
        if (s == null) return null;
        var r = s.rect;
        var b = new Vector4(f.x * r.width, f.y * r.height, f.z * r.width, f.w * r.height);
        return Sprite.Create(s.texture, r, new Vector2(0.5f, 0.5f), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, b);
    }

    static void Rel(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        UiKit.Place(rt, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
    }

    Text CreamText(string n, Transform parent, int size, TextAnchor a, bool bold = true)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = Cream;
        if (bold) t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;   // tasmaga to'liq sig'masa ham yashirilmaydi
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    // chap chetdagi kvadrat (balandlik bo'yicha)
    Image SideSquare(Transform parent, Sprite sp, Color col)
    {
        var img = UiKit.NewImage("Square", parent, col, sp);
        img.preserveAspect = true;
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var f = img.gameObject.AddComponent<AspectRatioFitter>();
        f.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        f.aspectRatio = 1f;
        return img;
    }

    // belgi + qiymat qatori
    Text StatRow(Transform parent, float x0, float y0, float x1, float y1, string icon, Color col, int size)
    {
        var row = UiKit.NewRect("Row", parent);
        Rel(row, x0, y0, x1, y1);
        var sp = IconDatabase.Load("Icons/" + icon);
        var ic = SideSquare(row, sp != null ? sp : UiKit.Circle, col);
        ic.rectTransform.offsetMin = new Vector2(0f, 4f);
        ic.rectTransform.offsetMax = new Vector2(0f, -4f);
        var t = CreamText("Value", row, size, TextAnchor.MiddleLeft);
        t.color = col;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(48f, 0f), Vector2.zero);
        return t;
    }

    // o'yinchi va raqib kartochkasi: tepada nom tasmasi, ostida tana
    Image UnitCard(Transform parent, string title, out RectTransform body)
    {
        var bg = UiKit.NewImage("Card", parent, unitSp != null ? Color.white : new Color(0.15f, 0.15f, 0.12f, 0.95f), unitSp);
        float side = 10f, bottom = 10f, top = 40f;
        if (unitSp != null && unitSp.border != Vector4.zero)
        {
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = cardBorderScale;
            float k = 100f / unitSp.pixelsPerUnit / cardBorderScale;
            var b = unitSp.border;   // x chap, y past, z o'ng, w tepa
            side = b.x * k;
            bottom = b.y * k;
            top = b.w * k;
        }
        var nm = CreamText("Name", bg.transform, 26, TextAnchor.MiddleLeft);
        UiKit.Place(nm.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(side + 12f, -top), new Vector2(-side - 12f, -4f));
        nm.text = title;
        body = UiKit.NewRect("Body", bg.transform);
        UiKit.Place(body, Vector2.zero, Vector2.one, new Vector2(side + 10f, bottom + 8f), new Vector2(-side - 10f, -top - 6f));
        return bg;
    }

    // siljitiladigan ro'yxat
    public RectTransform ScrollList(Transform parent, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        var box = UiKit.NewRect("Scroll", parent);
        UiKit.Place(box, aMin, aMax, offMin, offMax);
        var sr = box.gameObject.AddComponent<ScrollRect>();
        var vp = UiKit.NewImage("Viewport", box, new Color(0f, 0f, 0f, 0.001f), null);
        UiKit.Place(vp.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        vp.gameObject.AddComponent<RectMask2D>();
        var content = UiKit.NewRect("Content", vp.transform);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f;
        vl.childControlHeight = true;
        vl.childControlWidth = true;
        vl.childForceExpandHeight = false;
        vl.childForceExpandWidth = true;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = vp.rectTransform;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Elastic;
        sr.scrollSensitivity = 30f;
        return content;
    }

    // ---------- qurish ----------

    void Build()
    {
        unitSp = WithBorder(IconDatabase.Load("Icons/ui_card_unit"), unitBorder);
        weaponSp = IconDatabase.Load("Icons/ui_card_weapon");
        btnGreenSp = Resources.Load<Sprite>("Icons/ui_btn_green") ?? IconDatabase.Load("Icons/ui_btn_green");
        bgSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");

        var canvas = UiKit.MakeCanvas("BattleUI", 18);
        var rootRt = UiKit.NewRect("BattleHUD", canvas.transform);
        root = rootRt.gameObject;
        UiKit.Place(rootRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        float side = battle.sideFrac;
        float pad = columnPad;

        // ustunlar foni
        var left = UiKit.NewImage("Left", rootRt, bgSp != null ? paperTint : UiKit.PanelColor, bgSp);
        if (bgSp != null && bgSp.border != Vector4.zero) left.type = Image.Type.Sliced;
        UiKit.Place(left.rectTransform, Vector2.zero, new Vector2(side, 1f), Vector2.zero, Vector2.zero);
        var right = UiKit.NewImage("Right", rootRt, bgSp != null ? paperTint : UiKit.PanelColor, bgSp);
        if (bgSp != null && bgSp.border != Vector4.zero) right.type = Image.Type.Sliced;
        UiKit.Place(right.rectTransform, new Vector2(1f - side, 0f), Vector2.one, Vector2.zero, Vector2.zero);

        // chap tepa: o'yinchi kartochkasi
        RectTransform body;
        var pc = UnitCard(left.transform, GameSettings.PlayerName, out body);
        UiKit.Place(pc.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(pad, -pad - unitCardHeight), new Vector2(-pad, -pad));
        var ring = SideSquare(body, UiKit.Circle, new Color(0.1f, 0.1f, 0.08f, 1f));
        pPortrait = UiKit.NewImage("Portrait", ring.transform, Color.white, null);
        pPortrait.preserveAspect = true;
        pPortrait.raycastTarget = false;
        Rel(pPortrait.rectTransform, 0.08f, 0.04f, 0.92f, 0.96f);
        pHp = StatRow(body, 0.36f, 0.64f, 1f, 1f, "ui_icon_health", HpColor, 32);
        pDef = StatRow(body, 0.36f, 0.34f, 1f, 0.64f, "ui_icon_shield", DefColor, 32);
        apRow = UiKit.NewRect("AP", body);
        Rel(apRow, 0.36f, 0.02f, 1f, 0.3f);

        // chap past: qurollar
        weaponContent = ScrollList(left.transform, Vector2.zero, Vector2.one,
                                   new Vector2(pad, pad), new Vector2(-pad, -pad * 2f - unitCardHeight));

        // o'ng: raqiblar va navbatni tugatish
        enemyContent = ScrollList(right.transform, Vector2.zero, Vector2.one,
                                  new Vector2(pad, pad + 112f), new Vector2(-pad, -pad));
        Image eb;
        var et = UiKit.MakeButton(right.transform, "Navbatni tugatish", () => battle.EndTurn(), 34, out eb);
        if (btnGreenSp != null)
        {
            eb.sprite = btnGreenSp;
            eb.color = Color.white;
            if (btnGreenSp.border != Vector4.zero) eb.type = Image.Type.Sliced;
            et.color = new Color(0.22f, 0.16f, 0.10f, 1f);
        }
        et.fontStyle = FontStyle.Bold;
        UiKit.Place(eb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(pad, pad), new Vector2(-pad, pad + 100f));
        endTurnBtn = eb.GetComponent<Button>();
        var cb = endTurnBtn.colors;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        endTurnBtn.colors = cb;
    }
    // ---------- ro'yxatlar ----------

    void RebuildAp()
    {
        for (int i = apRow.childCount - 1; i >= 0; i--) Destroy(apRow.GetChild(i).gameObject);
        apDots.Clear();
        int maxAp = Mathf.Max(1, battle.MaxAP);
        for (int i = 0; i < maxAp; i++)
        {
            var dot = UiKit.NewImage("ap" + i, apRow, ApOn, UiKit.Circle);
            dot.preserveAspect = true;
            dot.raycastTarget = false;
            Rel(dot.rectTransform, (float)i / maxAp, 0f, (float)(i + 1) / maxAp, 1f);
            apDots.Add(dot);
        }
    }

    void RebuildSlots()
    {
        for (int i = weaponContent.childCount - 1; i >= 0; i--) Destroy(weaponContent.GetChild(i).gameObject);
        slotUis.Clear();
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var bg = UiKit.NewImage("Weapon" + i, weaponContent, weaponSp != null ? Color.white : new Color(0.15f, 0.15f, 0.12f, 0.95f), weaponSp);
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            int idx = i;
            b.onClick.AddListener(() => battle.SelectedSlot = idx);

            var ui = new SlotUi { bg = bg, le = bg.gameObject.AddComponent<LayoutElement>() };
            // tanlangan qurol: chap chetda yashil chiziq
            ui.strip = UiKit.NewImage("Strip", bg.transform, new Color(0.45f, 0.95f, 0.3f), null);
            ui.strip.raycastTarget = false;
            Rel(ui.strip.rectTransform, 0.012f, 0.12f, 0.024f, 0.78f);
            // qurol rasmi kvadrat uyada
            ui.icon = UiKit.NewImage("Icon", bg.transform, Color.white, null);
            ui.icon.preserveAspect = true;
            ui.icon.raycastTarget = false;
            Rel(ui.icon.rectTransform, 0.05f, 0.13f, 0.262f, 0.76f);
            ui.name = CreamText("Name", bg.transform, 22, TextAnchor.MiddleLeft);
            Rel(ui.name.rectTransform, 0.05f, 0.845f, 0.95f, 0.975f);
            ui.costRow = UiKit.NewRect("Cost", bg.transform);
            Rel(ui.costRow, 0.31f, 0.58f, 0.97f, 0.78f);
            ui.dmg = CreamText("Dmg", bg.transform, 24, TextAnchor.MiddleLeft);
            Rel(ui.dmg.rectTransform, 0.31f, 0.34f, 0.97f, 0.56f);
            ui.ammo = CreamText("Ammo", bg.transform, 22, TextAnchor.MiddleLeft);
            Rel(ui.ammo.rectTransform, 0.31f, 0.11f, 0.97f, 0.32f);
            slotUis.Add(ui);
        }
        builtSlotCount = Inventory.SlotCount;
    }

    void SetCost(SlotUi ui, int cost)
    {
        if (ui.costShown == cost) return;
        ui.costShown = cost;
        for (int i = ui.costRow.childCount - 1; i >= 0; i--) Destroy(ui.costRow.GetChild(i).gameObject);
        for (int i = 0; i < cost; i++)
        {
            var d = UiKit.NewImage("c" + i, ui.costRow, ApOn, UiKit.Circle);
            d.raycastTarget = false;
            d.preserveAspect = true;
            var rt = d.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            var f = d.gameObject.AddComponent<AspectRatioFitter>();
            f.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            f.aspectRatio = 1f;
            rt.anchoredPosition = new Vector2(i * 34f, 0f);
        }
    }

    void RebuildEnemies()
    {
        for (int i = enemyContent.childCount - 1; i >= 0; i--) Destroy(enemyContent.GetChild(i).gameObject);
        enemyUis.Clear();

        for (int i = 0; i < battle.EnemyCount; i++)
        {
            EnemyDef def;
            float hp;
            bool boss;
            battle.GetEnemy(i, out def, out hp, out boss);

            var ui = new EnemyUi();
            ui.bg = FoeCard(enemyContent, def, boss, out ui.hp, out ui.def);
            ui.group = ui.bg.gameObject.AddComponent<CanvasGroup>();
            ui.def.text = Mathf.CeilToInt(battle.EnemyShell(i)).ToString();
            enemyUis.Add(ui);
        }
        builtEnemyCount = battle.EnemyCount;
    }

    // raqib kartochkasi: sog'lig'i, zirhi, zarari (guruh jangi ham shuni ishlatadi)
    public Image FoeCard(Transform parent, EnemyDef def, bool boss, out Text hp, out Text shell)
    {
        RectTransform body;
        var bg = UnitCard(parent, def.name + (boss ? "  (BOSS)" : ""), out body);
        if (boss) bg.color = new Color(0.85f, 0.75f, 1f);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = unitCardHeight;
        string key = string.IsNullOrEmpty(def.icon) ? def.id : def.icon;
        SideSquare(body, IconDatabase.Load("Icons/enemy_" + key), Color.white);
        hp = StatRow(body, 0.36f, 0.66f, 1f, 1f, "ui_icon_health", HpColor, 28);
        shell = StatRow(body, 0.36f, 0.34f, 1f, 0.66f, "ui_icon_shield", DefColor, 28);
        var dmg = StatRow(body, 0.36f, 0.02f, 1f, 0.34f, "ui_icon_swords", Cream, 24);
        string traits = (def.armored ? "  zirhli" : "") + (def.flying ? "  uchadi" : "");
        string dmgTxt = def.dmgMax > 0f ? Mathf.RoundToInt(def.dmgMin) + "-" + Mathf.RoundToInt(def.dmgMax)
                                        : Mathf.RoundToInt(def.attack).ToString();
        dmg.text = dmgTxt + "   masofa " + Mathf.Max(1, def.range) + traits;
        return bg;
    }

    // ---------- yangilash ----------

    void Update()
    {
        if (root == null) return;
        bool active = battle.Active;
        if (root.activeSelf != active) root.SetActive(active);
        if (!active)
        {
            builtEnemyCount = -1;
            return;
        }
        if (inventory != null && inventory.IsOpen) inventory.Close();
        if (apDots.Count != battle.MaxAP) RebuildAp();
        if (builtSlotCount != Inventory.SlotCount) RebuildSlots();
        if (builtEnemyCount != battle.EnemyCount) RebuildEnemies();

        // o'yinchi
        if (pPortrait.sprite == null)
        {
            pPortrait.sprite = PlayerPortrait.For(inventory);
            pPortrait.enabled = pPortrait.sprite != null;
        }
        if (stats != null) pHp.text = Mathf.CeilToInt(stats.health).ToString();
        pDef.text = Mathf.CeilToInt(battle.Shield).ToString();
        for (int i = 0; i < apDots.Count; i++) apDots[i].color = i < battle.AP ? ApOn : ApOff;

        // qurollar: kartochka o'z nisbatini saqlaydi
        float aspect = weaponSp != null ? weaponSp.rect.width / Mathf.Max(1f, weaponSp.rect.height) : 3f;
        float w = weaponContent.rect.width;
        for (int i = 0; i < slotUis.Count; i++)
        {
            var ui = slotUis[i];
            if (w > 10f) ui.le.preferredHeight = w / aspect;
            string n, ammo;
            float mn, mx;
            int rng, cost;
            if (inventory != null) inventory.GetSlotWeapon(i, out n, out mn, out mx, out rng, out cost, out ammo);
            else { n = "Musht"; mn = 3f; mx = 5f; rng = 1; cost = 2; ammo = null; }

            int ammoCount = (ammo != null && inventory != null) ? inventory.Count(ammo) : -1;
            var si = inventory != null ? inventory.SlotItem(i) : null;
            var sp = si != null ? IconDatabase.Item(si.id) : null;
            ui.icon.sprite = sp;
            ui.icon.enabled = sp != null;
            ui.name.text = n + (si != null && si.antiArmor ? "  (zirhteshar)" : "");
            ui.dmg.text = ammoCount == 0 ? "O'q yo'q: musht bilan" : string.Format("{0:0}-{1:0}   masofa {2}", mn, mx, rng);
            ui.ammo.text = ammoCount >= 0 ? "O'q: " + ammoCount : "";
            SetCost(ui, cost);
            bool sel = i == battle.SelectedSlot;
            ui.strip.enabled = sel;
            ui.bg.color = sel ? new Color(1f, 0.95f, 0.8f) : (weaponSp != null ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.15f, 0.15f, 0.12f, 0.95f));
        }

        // raqiblar
        for (int i = 0; i < enemyUis.Count; i++)
        {
            EnemyDef d;
            float hp;
            bool boss;
            battle.GetEnemy(i, out d, out hp, out boss);
            var ui = enemyUis[i];
            ui.hp.text = hp > 0f ? Mathf.CeilToInt(hp).ToString() : "o'ldi";
            ui.def.text = Mathf.CeilToInt(battle.EnemyShell(i)).ToString();
            ui.group.alpha = hp > 0f ? 1f : 0.35f;
        }

        endTurnBtn.interactable = battle.PlayerTurn && !battle.Busy;
    }
}