using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Boshlang'ich hikoya: bola, Sasha, ov, bolta, kalamushlar va itlar inlari, uy, yonib ketgan Oq zubr.
// Har yangi o'yinda boshlanadi. Hikoya rasmlar (Icons/story_01..18) va qisqa matnlar orqali beriladi.
// Hikoya davomida (uy qurilguncha) o'yinchi erkin sayohat qila olmaydi, Sasha jangda yordam beradi.
public class StorySystem : MonoBehaviour
{
    public static StorySystem Instance { get; private set; }
    [Tooltip("O'chirilsa hikoya boshlanmaydi: o'yinchi erkin, fraksiya yonmaydi, Sasha jangda yo'q")]
    public bool storyEnabled = false;

    public TravelController travel;
    public Inventory inventory;
    public SurvivalStats stats;
    public EncounterSystem encounters;
    public GroundSystem ground;
    public CraftingSystem crafting;

    [Header("Joylar")]
    public Vector2 boyPos = new Vector2(53.55f, 26.75f);      // bola topilgan joy (lat, lon)
    public Vector2 factionPos = new Vector2(53.90f, 27.56f);  // Oq zubr
    public Vector2 huntPos = new Vector2(53.70f, 28.20f);     // ov joyi (o'rmon)
    public Vector2 housePos = new Vector2(53.65f, 27.05f);    // uy quriladigan joy (o'rmon cheti)
    public string factionId = "white_bison";
    public string ratLair = "rat", dogLair = "dog";
    public float waitDays = 3f;          // Sasha ketgandan keyin
    public float arriveKm = 25f;         // fraksiyaga shuncha km yaqinlashganda yonib ketgani ko'rinadi

    // qadamlar
    const int Intro = 0, GivePistol = 1, Hunt = 2, HuntDone = 3, AxeTalk = 4, AxeWait = 5, Gear = 6, Rats = 7,
              RatsDone = 8, Dogs = 9, DogsDone = 10, HouseWait = 11, Farewell = 12, Waiting = 13, GoHome = 14, Done = 15;

    int step = -1;          // -1: hali boshlanmagan
    float departDay;
    bool loaded;
    bool running;

    public static bool TravelLocked { get { return Instance != null && Instance.step >= Intro && Instance.step <= Farewell; } }
    public bool Finished { get { return step == Done; } }

    // ---------- ko'rinish ----------
    GameObject sceneRoot;
    Image sceneImg;
    Text sceneText, sceneBtnText;
    bool clicked;
    GameObject banner;
    Text bannerText;
    RectTransform hand;
    RectTransform handTarget;

    void Awake()
    {
        Instance = this;
        FactionMapView.Burned.Clear();    // statik holat: yangi o'yinda tozalanadi
        GridBattle.AllyActive = false;
    }

    IEnumerator Start()
    {
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
        if (stats == null) stats = FindFirstObjectByType<SurvivalStats>();
        if (encounters == null) encounters = FindFirstObjectByType<EncounterSystem>();
        if (ground == null) ground = FindFirstObjectByType<GroundSystem>();
        if (crafting == null) crafting = FindFirstObjectByType<CraftingSystem>();
        if (!storyEnabled) yield break;        // hikoya vaqtincha o'chirilgan
        BuildUi();
        if (BossLairSystem.Instance != null) BossLairSystem.Instance.BattleEnded += OnLairEnded;

        yield return new WaitForSeconds(1f);   // saqlangan o'yin yuklanishini kutamiz
        if (!loaded) step = Intro;             // yangi o'yin
        ApplyWorld();
        StartCoroutine(Run());
    }

    // ---------- saqlash ----------
    public string SaveString()
    {
        return step + "|" + departDay.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public void LoadSave(string s)
    {
        if (!storyEnabled) return;
        loaded = true;
        if (string.IsNullOrEmpty(s)) { step = Done; ApplyWorld(); return; }   // eski saqlangan o'yin: hikoyasiz
        var p = s.Split('|');
        if (!int.TryParse(p[0], out step)) step = Done;
        if (p.Length > 1) float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out departDay);
        ApplyWorld();
    }

    void ApplyWorld()
    {
        GridBattle.AllyActive = step >= Hunt && step <= HouseWait;
        if (step == Done) FactionMapView.Burned.Add(factionId);
    }

    void Save()
    {
        ApplyWorld();
        var s = FindFirstObjectByType<SaveSystem>();
        if (s != null) s.Save(false);
    }

    // ---------- asosiy oqim ----------
    IEnumerator Run()
    {
        if (running) yield break;
        running = true;
        while (step >= 0 && step != Done)
        {
            while (stats != null && stats.IsDead) yield return null;
            int s = step;
            switch (s)
            {
                case Intro: yield return DoIntro(); break;
                case GivePistol: yield return DoGivePistol(); break;
                case Hunt: yield return DoHunt(); break;
                case HuntDone: yield return DoHuntDone(); break;
                case AxeTalk: yield return DoAxeTalk(); break;
                case AxeWait: yield return DoAxeWait(); break;
                case Gear: yield return DoGear(); break;
                case Rats: yield return DoLair(ratLair, RatsDone); break;
                case RatsDone: yield return DoRatsDone(); break;
                case Dogs: yield return DoLair(dogLair, DogsDone); break;
                case DogsDone: yield return DoDogsDone(); break;
                case HouseWait: yield return DoHouseWait(); break;
                case Farewell: yield return DoFarewell(); break;
                case Waiting: yield return DoWaiting(); break;
                case GoHome: yield return DoGoHome(); break;
            }
            if (step == s) yield return null;   // qadam o'zgarmadi (masalan, jang yutqazildi): qayta urinamiz
        }
        running = false;
        ShowBanner(null);
        ShowHand(null);
    }

    void Next(int s) { step = s; Save(); }

    IEnumerator DoIntro()
    {
        travel.Teleport(boyPos.x, boyPos.y);
        yield return Scene("story_01", "...", "Davom etish");
        yield return Scene("story_02", "Oq zubr patruli vayronalar orasida hushsiz yotgan bolani topib oldi.", "Davom etish");
        yield return Scene("story_03", "Ulardan biri, Sasha, bolani ko'tarib mashinaga olib bordi.", "Davom etish");
        yield return Scene("story_04", "Mashina Oq zubr qal'asiga yo'l oldi.", "Davom etish");
        travel.Teleport(factionPos.x, factionPos.y);
        travel.AddDaysQuiet(1f);
        yield return Scene("story_05", "Sasha: «Ismim Sasha. Bugun ovga ketyapman. Men bilan borasanmi?»", "Birga borish");
        Next(GivePistol);
    }

    IEnumerator DoGivePistol()
    {
        Give("pistol", 1);
        Give("pistol_ammo", 30);
        Give("knife", 1);
        yield return Scene("story_06",
            "Sasha: «Mana senga to'pponcha va pichoq. Ular inventaringda turadi, pastdagi sumka tugmasi. " +
            "Jangda har yurish va har otish ochko sarflaydi, ochko tugasa navbatni tugat.»", "Ovga");
        Next(Hunt);
    }

    IEnumerator DoHunt()
    {
        travel.Teleport(huntPos.x, huntPos.y);
        yield return Scene(null, "Sasha: «To'ng'izlar! Men chap tomondan otaman, sen yaqinlashma, uzoqdan ot.»", "Jangga");
        bool? result = null;
        if (!encounters.StartEncounterById("story_boars", w => result = w)) { yield return new WaitForSeconds(1f); yield break; }
        while (result == null) yield return null;
        if (result == true) Next(HuntDone);
        else yield return Scene(null, "Sasha: «Hechqisi yo'q, qaytadan urinamiz.»", "Davom etish");
    }

    IEnumerator DoHuntDone()
    {
        yield return Scene("story_07", "Sasha: «Yaxshi ov bo'ldi! Jasadlardan go'sht olish uchun ularni qidiruv oynasida maydalaysan.»", "Qaytish");
        travel.Teleport(factionPos.x, factionPos.y);
        Next(AxeTalk);
    }

    IEnumerator DoAxeTalk()
    {
        Give("wood", 2);
        Give("scrap_metal", 3);
        yield return Scene("story_08",
            "Sasha: «O'zingga bolta yasab ol. Ustaxona tugmasini bos, boltani tanla va «Yasash»ni bos. " +
            "Materialni men berdim.»", "Tushunarli");
        Next(AxeWait);
    }

    IEnumerator DoAxeWait()
    {
        bool shown = false;
        while (!inventory.Has("axe"))
        {
            bool craftOpen = crafting != null && crafting.IsOpen;
            ShowHand(craftOpen ? null : HudBuilder.CraftButton);
            ShowBanner("Ustaxonada bolta yasang");
            if (craftOpen && !shown) { crafting.OpenRecipe("r_axe"); shown = true; }
            if (!craftOpen) shown = false;
            yield return null;
        }
        ShowHand(null);
        ShowBanner(null);
        Next(Gear);
    }

    IEnumerator DoGear()
    {
        Give("akm", 1);
        Give("auto_ammo", 120);
        Give("military_armor", 1);
        Give("grenade", 5);
        yield return Scene("story_09",
            "Sasha: «Bizda vazifa bor. Janubda kalamushlar qiroli ini bor, u odamlarga tinchlik bermayapti. " +
            "Zirhni kiy, avtomatni qurol uyasiga qo'y. Granatani ehtiyot qilib ot: portlash o'zingga ham tegadi.»", "Ketdik");
        Next(Rats);
    }

    string lairEndedId;
    bool lairEndedWin;
    void OnLairEnded(string id, bool win) { lairEndedId = id; lairEndedWin = win; }

    IEnumerator DoLair(string lairId, int nextStep)
    {
        var bl = BossLairSystem.Instance;
        var l = bl != null ? bl.Find(lairId) : null;
        if (l == null) { Debug.LogWarning("Hikoya: in topilmadi " + lairId); Next(nextStep); yield break; }
        if (bl.IsCleared(l)) { Next(nextStep); yield break; }
        lairEndedId = null;
        travel.Teleport(l.lat, l.lon);   // in ichiga tushiriladi: jang o'zi boshlanadi
        float t = 0f;
        while (lairEndedId != lairId && t < 5f) { if (!(encounters != null && encounters.InCombat)) t += Time.deltaTime; yield return null; }
        if (lairEndedId == lairId && lairEndedWin) { Next(nextStep); yield break; }
        if (lairEndedId == lairId) yield return Scene(null, "Sasha: «Chekinamiz! Kuch yig'ib, qaytadan hujum qilamiz.»", "Davom etish");
    }

    IEnumerator DoRatsDone()
    {
        yield return Scene("story_10", "Sasha: «Barakalla, bolakay! Sendan haqiqiy jangchi chiqadi. Endi itlar iniga boramiz.»", "Ketdik");
        Next(Dogs);
    }

    IEnumerator DoDogsDone()
    {
        yield return Scene("story_11", "Sasha: «Itlar ham tugadi. Endi bu yerlarda tinchroq bo'ladi.»", "Davom etish");
        travel.Teleport(housePos.x, housePos.y);
        Give("rope", 5);
        yield return Scene("story_12",
            "Sasha: «Menga uy qurishga yordam berasanmi? Qidiruv oynasida daraxt kesib, 100 ta yog'och yig'amiz. " +
            "Keyin ustaxonada uyni quramiz. Arqonni men berdim.»", "Yordam beraman");
        Next(HouseWait);
    }

    IEnumerator DoHouseWait()
    {
        var r = RecipeDatabase.Get("r_wooden_house");
        bool shown = false;
        while (ground == null || !ground.HasHouse(travel.PlayerCell))
        {
            bool enough = crafting != null && r != null && crafting.MaxCraftTimes(r) >= 1;
            bool craftOpen = crafting != null && crafting.IsOpen;
            if (!enough)
            {
                ShowBanner("Qidiruv oynasida daraxt kesing: 100 ta yog'och kerak");
                ShowHand(ground != null && ground.IsOpen ? null : HudBuilder.SearchButton);
            }
            else
            {
                ShowBanner("Ustaxonada yog'och uy quring");
                ShowHand(craftOpen ? null : HudBuilder.CraftButton);
                if (craftOpen && !shown) { crafting.OpenRecipe("r_wooden_house"); shown = true; }
                if (!craftOpen) shown = false;
            }
            yield return null;
        }
        ShowHand(null);
        ShowBanner(null);
        Next(Farewell);
    }

    IEnumerator DoFarewell()
    {
        yield return Scene("story_13", "Uy tayyor. Sasha bolaning yelkasidan quchoqlab, uzoq qarab turdi.", "Davom etish");
        yield return Scene("story_14", "Sasha: «Fraksiyaga borib, ozroq narsa olib kelaman. Uydan uzoqlashma, tez qaytaman.»", "Xayr, Sasha");
        departDay = travel.Days;
        Next(Waiting);
    }

    IEnumerator DoWaiting()
    {
        while (travel.Days < departDay + waitDays) yield return null;
        Toast.Show("Sashadan xabar yo'q. Oq zubr tomonga boring", 6f);
        Next(GoHome);
    }

    IEnumerator DoGoHome()
    {
        ShowBanner("Sashadan xabar yo'q. Oq zubr tomonga boring");
        var fv = FactionMapView.Instance;
        while (fv == null || !fv.Near(factionId, arriveKm))
        {
            fv = FactionMapView.Instance;
            yield return null;
        }
        ShowBanner(null);
        FactionMapView.Burned.Add(factionId);
        yield return Scene("story_15", "Oq zubr qal'asi kulga aylangan edi.", "Davom etish");
        yield return Scene("story_16", "Ko'chalarda otishma izlari. Tirik hech kim qolmagan.", "Davom etish");
        yield return Scene("story_17", "Yerda Sashaning kurtkasi yotardi...", "Davom etish");
        yield return Scene("story_18", "Bola o'rnidan turdi. «Buni qilganlarni topaman. Albatta topaman.»", "Davom etish");
        Next(Done);
    }

    // ---------- yordamchilar ----------
    void Give(string id, int n)
    {
        if (ItemDatabase.Get(id) == null) { Debug.LogWarning("Hikoya: noma'lum item " + id); return; }
        inventory.Add(id, n);
    }

    IEnumerator Scene(string image, string text, string button)
    {
        while (travel != null && travel.locked) yield return null;   // jang tugashini kutamiz
        ShowHand(null);
        var sp = image != null ? IconDatabase.Load("Icons/" + image) : null;
        sceneImg.sprite = sp;
        sceneImg.enabled = sp != null;
        sceneText.text = text;
        sceneBtnText.text = button;
        clicked = false;
        sceneRoot.SetActive(true);
        while (!clicked) yield return null;
        sceneRoot.SetActive(false);
    }

    void ShowBanner(string t)
    {
        bool on = !string.IsNullOrEmpty(t);
        if (banner.activeSelf != on) banner.SetActive(on);
        if (on) bannerText.text = t;
    }

    void ShowHand(RectTransform target)
    {
        handTarget = target;
        bool on = target != null && target.gameObject.activeInHierarchy;
        if (hand.gameObject.activeSelf != on) hand.gameObject.SetActive(on);
    }

    void Update()
    {
        if (!storyEnabled) return;
        if (hand == null || handTarget == null || !hand.gameObject.activeSelf) return;
        // qo'l tugma ustida tebranib turadi
        var corners = new Vector3[4];
        handTarget.GetWorldCorners(corners);
        Vector3 top = (corners[1] + corners[2]) * 0.5f;
        hand.position = top;
        hand.anchoredPosition += new Vector2(0f, 30f + Mathf.Sin(Time.time * 6f) * 12f);
    }

    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("StoryUI", 50);

        // sahna
        var bg = UiKit.NewImage("Scene", canvas.transform, new Color(0f, 0f, 0f, 0.96f), null);
        UiKit.Place(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        sceneRoot = bg.gameObject;
        sceneImg = UiKit.NewImage("Image", bg.transform, Color.white, null);
        sceneImg.preserveAspect = true;
        sceneImg.raycastTarget = false;
        UiKit.Place(sceneImg.rectTransform, new Vector2(0f, 0.2f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -20f));
        sceneText = UiKit.NewText("Text", bg.transform, 32, TextAnchor.MiddleLeft);
        sceneText.color = new Color(0.95f, 0.9f, 0.8f);
        sceneText.horizontalOverflow = HorizontalWrapMode.Wrap;
        sceneText.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.Place(sceneText.rectTransform, Vector2.zero, new Vector2(0.75f, 0.2f), new Vector2(40f, 10f), new Vector2(-20f, -10f));
        Image bb;
        sceneBtnText = UiKit.MakeButton(bg.transform, "Davom etish", () => clicked = true, 34, out bb);
        var gsp = IconDatabase.Load("Icons/ui_btn_green");
        if (gsp != null)
        {
            bb.sprite = gsp;
            bb.color = Color.white;
            if (gsp.border != Vector4.zero) bb.type = Image.Type.Sliced;
            sceneBtnText.color = new Color(0.22f, 0.16f, 0.10f);
        }
        sceneBtnText.fontStyle = FontStyle.Bold;
        UiKit.Place(bb.rectTransform, new Vector2(0.76f, 0.04f), new Vector2(0.98f, 0.16f), Vector2.zero, Vector2.zero);
        sceneRoot.SetActive(false);

        // yuqoridagi eslatma
        var bn = UiKit.NewImage("Banner", canvas.transform, new Color(0f, 0f, 0f, 0.7f), null);
        bn.raycastTarget = false;
        UiKit.Place(bn.rectTransform, new Vector2(0.25f, 1f), new Vector2(0.75f, 1f), new Vector2(0f, -250f), new Vector2(0f, -190f));
        bannerText = UiKit.NewText("T", bn.transform, 28, TextAnchor.MiddleCenter);
        bannerText.color = new Color(1f, 0.85f, 0.45f);
        bannerText.fontStyle = FontStyle.Bold;
        UiKit.Place(bannerText.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
        banner = bn.gameObject;
        banner.SetActive(false);

        // ko'rsatuvchi qo'l (pastga qaragan strelka)
        var arrow = IconDatabase.Load("Icons/ui_hand") ?? IconDatabase.Load("Icons/ui_icon_arrow");
        var h = UiKit.NewImage("Hand", canvas.transform, new Color(1f, 0.85f, 0.3f), arrow != null ? arrow : UiKit.Circle);
        h.raycastTarget = false;
        h.preserveAspect = true;
        hand = h.rectTransform;
        hand.sizeDelta = new Vector2(90f, 90f);
        if (arrow != null && arrow.name.Contains("arrow")) hand.localRotation = Quaternion.Euler(0f, 0f, -90f);
        hand.gameObject.SetActive(false);
    }
}
