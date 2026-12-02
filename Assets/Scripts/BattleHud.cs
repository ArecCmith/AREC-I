using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BattleHud : MonoBehaviour
{
    public GridBattle battle;
    public Inventory inventory;
    public SurvivalStats stats;
    public EncounterSystem encounters;

    static readonly Color HpColor = new Color(0.35f, 0.8f, 0.35f);
    static readonly Color DefColor = new Color(0.3f, 0.6f, 0.95f);
    static readonly Color ApOn = new Color(1f, 0.75f, 0.2f);
    static readonly Color ApOff = new Color(0.3f, 0.27f, 0.22f);
    static readonly Color EnemyHp = new Color(0.9f, 0.25f, 0.2f);
    static readonly Color BossColor = new Color(0.32f, 0.18f, 0.38f);

    class SlotUi { public Image bg; public Text name, dmg, info; }
    class EnemyUi { public Image bg; public RectTransform fill; public Text hp; }

    GameObject root;
    Text hpText, defText, titleText, msgText;
    readonly List<Image> apDots = new List<Image>();
    readonly SlotUi[] slotUis = new SlotUi[Inventory.SlotCount];
    RectTransform enemyContent;
    readonly List<EnemyUi> enemyUis = new List<EnemyUi>();
    Button endTurnBtn;
    int builtEnemyCount = -1;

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

    Text StatLine(Transform parent, Color col, float top)
    {
        var icon = UiKit.NewImage("Icon", parent, col, UiKit.Circle);
        icon.raycastTarget = false;
        UiKit.PlaceFixed(icon.rectTransform, new Vector2(0f, 1f), new Vector2(42f, top - 26f), new Vector2(40f, 40f));
        var t = UiKit.NewText("Value", parent, 38, TextAnchor.MiddleLeft);
        UiKit.Place(t.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(80f, top - 52f), new Vector2(-12f, top));
        return t;
    }

    void Build()
    {
        var canvas = UiKit.MakeCanvas("BattleUI", 18);
        var rootRt = UiKit.NewRect("BattleHUD", canvas.transform);
        root = rootRt.gameObject;
        UiKit.Place(rootRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        float side = battle.sideFrac;

        // ===== chap panel: siz =====
        var left = UiKit.NewImage("Left", rootRt, UiKit.PanelColor, null);
        UiKit.Place(left.rectTransform, Vector2.zero, new Vector2(side, 1f), Vector2.zero, Vector2.zero);

        var card = UiKit.NewImage("Player", left.transform, UiKit.CardColor, null);
        UiKit.Place(card.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -240f), new Vector2(-12f, -12f));
        var who = UiKit.NewText("Who", card.transform, 32, TextAnchor.MiddleLeft);
        UiKit.Place(who.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -56f), new Vector2(-20f, -6f));
        who.text = "Siz";
        hpText = StatLine(card.transform, HpColor, -60f);
        defText = StatLine(card.transform, DefColor, -115f);

        int maxAp = Mathf.Max(1, battle.playerAP);
        var apRow = UiKit.NewRect("AP", card.transform);
        UiKit.Place(apRow, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 14f), new Vector2(-16f, 64f));
        for (int i = 0; i < maxAp; i++)
        {
            var dot = UiKit.NewImage("ap" + i, apRow, ApOn, UiKit.Circle);
            dot.preserveAspect = true;
            dot.raycastTarget = false;
            UiKit.Place(dot.rectTransform, new Vector2((float)i / maxAp, 0f), new Vector2((float)(i + 1) / maxAp, 1f),
                        new Vector2(3f, 0f), new Vector2(-3f, 0f));
            apDots.Add(dot);
        }

        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            float top = -252f - i * 170f;
            var bg = UiKit.NewImage("Slot" + i, left.transform, UiKit.CardColor, null);
            UiKit.Place(bg.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, top - 158f), new Vector2(-12f, top));
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            int idx = i;
            b.onClick.AddListener(() => battle.SelectedSlot = idx);

            var ui = new SlotUi { bg = bg };
            ui.name = UiKit.NewText("Name", bg.transform, 30, TextAnchor.MiddleLeft);
            UiKit.Place(ui.name.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(18f, -56f), new Vector2(-12f, -6f));
            ui.dmg = UiKit.NewText("Dmg", bg.transform, 26, TextAnchor.MiddleLeft);
            UiKit.Place(ui.dmg.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(18f, -28f), new Vector2(-12f, 22f));
            ui.info = UiKit.NewText("Info", bg.transform, 24, TextAnchor.MiddleLeft);
            UiKit.Place(ui.info.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(18f, 8f), new Vector2(-12f, 52f));
            slotUis[i] = ui;
        }
        // ===== o'ng panel: dushmanlar =====
        var right = UiKit.NewImage("Right", rootRt, UiKit.PanelColor, null);
        UiKit.Place(right.rectTransform, new Vector2(1f - side, 0f), Vector2.one, Vector2.zero, Vector2.zero);

        titleText = UiKit.NewText("Title", right.transform, 30, TextAnchor.MiddleCenter);
        UiKit.Place(titleText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -70f), new Vector2(-12f, -8f));

        var scrollBg = UiKit.NewImage("Scroll", right.transform, new Color(0f, 0f, 0f, 0.2f), null);
        UiKit.Place(scrollBg.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 250f), new Vector2(-12f, -78f));
        var sr = scrollBg.gameObject.AddComponent<ScrollRect>();
        var vp = UiKit.NewRect("Viewport", scrollBg.transform);
        UiKit.Place(vp, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        vp.gameObject.AddComponent<RectMask2D>();

        enemyContent = UiKit.NewRect("Content", vp);
        enemyContent.anchorMin = new Vector2(0f, 1f);
        enemyContent.anchorMax = new Vector2(1f, 1f);
        enemyContent.pivot = new Vector2(0.5f, 1f);
        enemyContent.offsetMin = Vector2.zero;
        enemyContent.offsetMax = Vector2.zero;
        var vl = enemyContent.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f;
        vl.padding = new RectOffset(8, 8, 8, 8);
        vl.childControlHeight = true;
        vl.childControlWidth = true;
        vl.childForceExpandHeight = false;
        vl.childForceExpandWidth = true;
        var fit = enemyContent.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        sr.viewport = vp;
        sr.content = enemyContent;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        msgText = UiKit.NewText("Message", right.transform, 24, TextAnchor.MiddleCenter);
        UiKit.Place(msgText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 136f), new Vector2(-16f, 244f));

        Image eb;
        UiKit.MakeButton(right.transform, "Navbatni tugatish", () => battle.EndTurn(), 36, out eb);
        UiKit.Place(eb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 16f), new Vector2(-16f, 126f));
        endTurnBtn = eb.GetComponent<Button>();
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

            var bg = UiKit.NewImage("Enemy" + i, enemyContent, boss ? BossColor : UiKit.CardColor, null);
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 132f;
            var ui = new EnemyUi { bg = bg };

            var name = UiKit.NewText("Name", bg.transform, 28, TextAnchor.MiddleLeft);
            UiKit.Place(name.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(14f, -44f), new Vector2(-12f, -6f));
            name.text = def.name + (boss ? "  (BOSS)" : "");

            var barBg = UiKit.NewImage("Bar", bg.transform, new Color(0f, 0f, 0f, 0.6f), null);
            barBg.raycastTarget = false;
            UiKit.Place(barBg.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(14f, -74f), new Vector2(-130f, -52f));
            var fill = UiKit.NewImage("Fill", barBg.transform, EnemyHp, null);
            fill.raycastTarget = false;
            UiKit.Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            ui.fill = fill.rectTransform;

            ui.hp = UiKit.NewText("Hp", bg.transform, 24, TextAnchor.MiddleRight);
            UiKit.Place(ui.hp.rectTransform, Vector2.one, Vector2.one, new Vector2(-124f, -78f), new Vector2(-12f, -48f));

            var info = UiKit.NewText("Info", bg.transform, 22, TextAnchor.MiddleLeft);
            UiKit.Place(info.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(14f, 6f), new Vector2(-12f, 54f));
            string w = string.IsNullOrEmpty(def.weapon) ? "Hujum" : def.weapon;
            string traits = (def.armored ? "  |  ZIRHLI" : "") + (def.flying ? "  |  UCHADI" : "");
            info.text = string.Format("{0}: {1}  |  masofa {2}  |  himoya {3}{4}",
                w, Mathf.RoundToInt(def.attack), Mathf.Max(1, def.range), Mathf.RoundToInt(def.defense), traits);

            enemyUis.Add(ui);
        }
        builtEnemyCount = battle.EnemyCount;
    }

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
        if (builtEnemyCount != battle.EnemyCount) RebuildEnemies();

        // siz
        if (stats != null) hpText.text = Mathf.CeilToInt(stats.health) + " / " + Mathf.RoundToInt(stats.maxHealth); 
        float def = encounters != null ? encounters.PlayerDefense : 0f;
        defText.text = "Himoya " + Mathf.RoundToInt(def);
        for (int i = 0; i < apDots.Count; i++) apDots[i].color = i < battle.AP ? ApOn : ApOff;

        // qurollar
        for (int i = 0; i < slotUis.Length; i++)
        {
            var ui = slotUis[i];
            if (ui == null || ui.name == null) continue;
            string n, ammo;
            float mn, mx;
            int rng, cost;
            if (inventory != null) inventory.GetSlotWeapon(i, out n, out mn, out mx, out rng, out cost, out ammo);
            else { n = "Musht"; mn = 3f; mx = 5f; rng = 1; cost = 2; ammo = null; }

            int ammoCount = (ammo != null && inventory != null) ? inventory.Count(ammo) : -1;
            ui.name.text = (i + 1) + ". " + n;
            ui.dmg.text = ammoCount == 0 ? "O'q yo'q: musht bilan" : string.Format("Zarar {0:0}-{1:0}", mn, mx);
            var si = inventory != null ? inventory.SlotItem(i) : null;
            string anti = si != null && si.antiArmor ? "  |  zirhteshar" : "";
            ui.info.text = "Masofa " + rng + "  |  " + cost + " ochko" + (ammoCount >= 0 ? "  |  o'q " + ammoCount : "") + anti;
            ui.bg.color = i == battle.SelectedSlot ? UiKit.ActiveColor : UiKit.CardColor;
        }

        // dushmanlar
        for (int i = 0; i < enemyUis.Count; i++)
        {
            EnemyDef d;
            float hp;
            bool boss;
            battle.GetEnemy(i, out d, out hp, out boss);
            var ui = enemyUis[i];
            float f = d.hp > 0f ? Mathf.Clamp01(hp / d.hp) : 0f;
            ui.fill.anchorMax = new Vector2(f, 1f);
            ui.hp.text = hp > 0f ? Mathf.CeilToInt(hp) + "/" + Mathf.RoundToInt(d.hp) : "o'ldi";
            var c = ui.bg.color;
            c.a = hp > 0f ? 1f : 0.35f;
            ui.bg.color = c;
        }

        var e = battle.Encounter;
        titleText.text = e != null ? e.name + (e.boss ? "  (BOSS)" : "") : "";
        msgText.text = battle.Message;
        endTurnBtn.interactable = battle.PlayerTurn && !battle.Busy;
    }
}