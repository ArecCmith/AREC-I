using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class SaveData
{
    public int version = 1;
    public int playerCell;
    public float days;
    public float km;
    public float health;
    public float food;
    public float water;
    public float energy = 100f;
    public float radiation;
    public string ground = "";
    public string fires = "";
    public string corpses = "";
    public string plantings = "";
    public string spoil = "";
    public string lairs = "";
    public string cities = "";
    public string pet = "";
    public string quick = "";
    public string waypoint = "";
    public bool dead;
    public string items = "";
    public string pins = "";
    public string weapon = "";
    public string armor = "";
    public string savedAt = "";
    public string places = "";
    public string slots = "";
    public int bagCell = -1;
    public string bagItems = "";
    public float bagDay;
    public string tokens = "";
    public bool deathDone;
    public int level = 1;
    public float xp;
    public string recipes = "";
    public string trophies = "";
    public string equip = "";
    public string wear = "";
    public string milbase = "";
    public string banditbase = "";
    public string bossLairs = "";
    public string story = "";
    public string levelMedals = "";
    public string tasks = "";
    public string convoy = "";
    public string marks = "";
    public string wild = "";
}

public class SaveSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public PlaceLayer placeLayer;
    public DeathSystem death;
    public ProgressionSystem progression;
    public CraftingSystem crafting;
    public GroundSystem groundSystem;
    public SpoilageSystem spoilage;
    
    public CitySystem citySystem;
    public PetSystem petSystem;
    public QuickSlots quickSlots;
    public WorldMapSystem worldMap;
    public ProfilePanel profile;
    public float autosaveSeconds = 20f;

    public const int CurrentVersion = 1;

    bool loaded;
    float timer;
    bool menuOpen;
    bool confirmNew;
    string note = "";

    string SavePath { get { return Path.Combine(Application.persistentDataPath, "save.json"); } }

    // topshiriqlar shu obyektda o'zi paydo bo'ladi
    void Awake()
    {
        if (GetComponent<TaskSystem>() == null) gameObject.AddComponent<TaskSystem>();
        if (GetComponent<ConvoySystem>() == null) gameObject.AddComponent<ConvoySystem>();
        if (GetComponent<MapMarks>() == null) gameObject.AddComponent<MapMarks>();
    }

    IEnumerator Start()
    {
        yield return null; // boshqa skriptlar o'z Start'ini tugatsin
        Load();
        loaded = true;
    }

    void Update()
    {
        if (!loaded) return;
        timer += Time.unscaledDeltaTime;
        if (timer >= autosaveSeconds)
        {
            timer = 0f;
            Save(false);
        }
    }

    void OnApplicationPause(bool paused)
    {
        if (paused && loaded) { Save(false); CloudSave.Flush(); }
    }

    void OnApplicationQuit()
    {
        if (loaded) Save(false);
    }

    bool CanSave()
    {
        if (travel == null || stats == null || inventory == null) return false;
        if (travel.locked && !stats.IsDead) return false; // jang paytida saqlanmaydi
        return true;
    }

    public void Save(bool manual)
    {
        if (!CanSave())
        {
            if (manual) note = "Hozir saqlab bo'lmaydi (jang paytida)";
            return;
        }

        var d = new SaveData { version = CurrentVersion };
        travel.GetSaveData(out d.playerCell, out d.days, out d.km);
        d.health = stats.health;
        d.food = stats.food;
        d.water = stats.water;
        d.energy = stats.energy;
        d.radiation = stats.radiation;
        d.dead = stats.IsDead;
        d.items = inventory.SaveString();
        d.weapon = inventory.WeaponId ?? "";
        d.armor = inventory.ArmorId ?? "";
        d.places = placeLayer != null ? placeLayer.SaveString() : "";
        d.slots = inventory.SlotsString();
        d.equip = inventory.EquipString();
        d.wear = inventory.WearString();
        d.pins = inventory.PinsString();
        if (death != null) death.GetSave(out d.bagCell, out d.bagItems, out d.bagDay, out d.tokens, out d.deathDone);
        if (progression != null) { d.level = progression.Level; d.xp = progression.Xp; }
        if (crafting != null) d.recipes = crafting.SaveString();
        var mbEast = MilitaryBaseSystem.Find("east");
        if (mbEast != null) d.milbase = mbEast.SaveString();
        var mbBandit = MilitaryBaseSystem.Find("bandit_factory");
        if (mbBandit != null) d.banditbase = mbBandit.SaveString();
        if (BossLairSystem.Instance != null) d.bossLairs = BossLairSystem.Instance.SaveString();
        if (StorySystem.Instance != null) d.story = StorySystem.Instance.SaveString();
        if (groundSystem != null) d.ground = groundSystem.SaveString();
        if (groundSystem != null) d.fires = groundSystem.FireString();
        if (groundSystem != null) d.corpses = groundSystem.CorpseString();
        if (groundSystem != null) d.plantings = groundSystem.PlantString();
        if (groundSystem != null) d.wild = groundSystem.Wild.Save();
        if (spoilage != null) d.spoil = spoilage.SaveString();
        
        if (citySystem != null) d.cities = citySystem.SaveString();
        if (petSystem != null) d.pet = petSystem.SaveString();
        if (quickSlots != null) d.quick = quickSlots.SaveString();
        if (worldMap != null) d.waypoint = worldMap.SaveString();
        if (profile != null) d.trophies = profile.SaveString();
        if (LevelMedalSystem.Instance != null) d.levelMedals = LevelMedalSystem.Instance.SaveString();
        if (TaskSystem.Instance != null) d.tasks = TaskSystem.Instance.SaveString();
        if (ConvoySystem.Instance != null) d.convoy = ConvoySystem.Instance.SaveString();
        if (MapMarks.Instance != null) d.marks = MapMarks.Instance.SaveString();
        d.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

        try
        {
            string tmp = SavePath + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(d, true));
            File.Copy(tmp, SavePath, true);
            File.Delete(tmp);
            CloudSave.LocalSaved();
            if (manual) { note = "Saqlandi: " + d.savedAt; CloudSave.Flush(); }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Saqlashda xato: " + e.Message);
            if (manual) note = "Saqlashda xato";
        }
    }

    // eski saqlashdagi bolg'alar boltaga aylanadi (flint_hammer -> flint_axe, hammer -> axe, r_hammer -> r_axe)
    static string NewNames(string json)
    {
        return System.Text.RegularExpressions.Regex.Replace(json, @"\b(r_)?(flint_|steel_)?hammer\b", "$1$2axe");
    }

    void Load()
    {
        if (travel == null || stats == null || inventory == null)
        {
            Debug.LogError("SaveSystem: Travel, Stats yoki Inventory ulanmagan");
            return;
        }
        if (!File.Exists(SavePath))
        {
            Debug.Log("Saqlangan o'yin yo'q, yangi o'yin boshlandi");
            return;
        }

        SaveData d = null;
        try
        {
            d = JsonUtility.FromJson<SaveData>(NewNames(File.ReadAllText(SavePath)));
        }
        catch (Exception e)
        {
            Debug.LogWarning("Saqlash faylini o'qib bo'lmadi: " + e.Message);
        }
        if (d == null) return;

        if (d.version > CurrentVersion)
        {
            Debug.LogWarning("Saqlash fayli yangiroq versiyadan, yuklanmadi");
            return;
        }
        // Kelajakda: eski versiyalarni yangisiga o'tkazish shu yerda bo'ladi

        travel.LoadSaveData(d.playerCell, d.days, d.km);
        if (progression != null) progression.LoadSave(d.level, d.xp);
        stats.LoadState(d.health, d.food, d.water, d.dead);
        stats.energy = Mathf.Clamp(d.energy, 0f, stats.maxEnergy);
        stats.radiation = Mathf.Max(0f, d.radiation);
        inventory.LoadFromSave(d.items, d.weapon, d.armor);
        inventory.LoadSlots(d.slots);
        if (!string.IsNullOrEmpty(d.equip)) inventory.LoadEquip(d.equip);
        inventory.LoadWear(d.wear);
        inventory.LoadPins(d.pins);
        if (death != null) death.LoadSave(d.bagCell, d.bagItems, d.bagDay, d.tokens, d.deathDone);
        if (crafting != null) crafting.LoadSave(d.recipes);
        var lbEast = MilitaryBaseSystem.Find("east");
        if (lbEast != null) lbEast.LoadSave(d.milbase);
        var lbBandit = MilitaryBaseSystem.Find("bandit_factory");
        if (lbBandit != null) lbBandit.LoadSave(d.banditbase);
        if (BossLairSystem.Instance != null) BossLairSystem.Instance.LoadSave(d.bossLairs);
        if (StorySystem.Instance != null) StorySystem.Instance.LoadSave(d.story);
        if (groundSystem != null) groundSystem.LoadSave(d.ground);
        if (groundSystem != null) groundSystem.LoadFire(d.fires);
        if (groundSystem != null) groundSystem.LoadCorpses(d.corpses);
        if (groundSystem != null) groundSystem.LoadPlantings(d.plantings);
        if (groundSystem != null) groundSystem.Wild.Load(d.wild);
        if (spoilage != null) spoilage.LoadSave(d.spoil);
        
        if (citySystem != null) citySystem.LoadSave(d.cities);
        if (petSystem != null) petSystem.LoadSave(d.pet);
        if (quickSlots != null) quickSlots.LoadSave(d.quick);
        if (worldMap != null) worldMap.LoadSave(d.waypoint);
        if (profile != null) profile.LoadSave(d.trophies);
        if (LevelMedalSystem.Instance != null) LevelMedalSystem.Instance.LoadSave(d.levelMedals);
        if (placeLayer != null) placeLayer.LoadFromSave(d.places);
        if (TaskSystem.Instance != null) TaskSystem.Instance.LoadSave(d.tasks);
        if (ConvoySystem.Instance != null) ConvoySystem.Instance.LoadSave(d.convoy);
        if (MapMarks.Instance != null) MapMarks.Instance.LoadSave(d.marks);
        Debug.Log("O'yin yuklandi (" + d.savedAt + ")");
    }
    // bulutdan yangi fayl yozildi: hozirgi o'yin uni bosib ketmasin, sahna qaytadan ochilsin
    public static void Reload()
    {
        var s = FindFirstObjectByType<SaveSystem>();
        if (s != null) s.loaded = false;
        UiBlocker.Clear("save_button");
        UiBlocker.Clear("save_panel");
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void NewGame()
    {
        CloudSave.NoteDeleted();
        try
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Saqlash faylini o'chirib bo'lmadi: " + e.Message);
        }
        loaded = false; // eski holat qayta saqlanib qolmasligi uchun
        UiBlocker.Clear("save_button");
        UiBlocker.Clear("save_panel");
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void OnDestroy() 
    {
        UiBlocker.Clear("save_button");
        UiBlocker.Clear("save_panel");
    }
    // o'yinni saqlab, bosh menyuga chiqadi
    public void GoToMenu()
    {
        if (!CanSave())
        {
            note = "Jang paytida chiqib bo'lmaydi";
            return;
        }
        Save(false);
        CloudSave.Flush();
        loaded = false;
        UiBlocker.Clear("save_button");
        UiBlocker.Clear("save_panel");
        SceneManager.LoadScene("MainMenu");
    }

    public void ToggleMenu()
    {
        menuOpen = !menuOpen;
        confirmNew = false;
        note = "";
    }
    public bool MenuOpen { get { return menuOpen; } }
    public string Note { get { return note; } }
    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) { UiBlocker.Clear("save_panel"); return; }
        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 16 };
        var label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
        float sw = Screen.width / scale;

        if (UiBlocker.LegacyGui)
        {
            Rect menuBtn = new Rect(sw - 110, 10, 100, 44);
            if (GUI.Button(menuBtn, menuOpen ? "Yopish" : "Menyu", btn)) ToggleMenu();
            UiBlocker.Set("save_button", menuBtn, scale);
        }

        if (!menuOpen)
        {
            UiBlocker.Clear("save_panel");
            return;
        }

        Rect panel = new Rect(sw - 240, 60, 230, 190);
        GUI.Box(panel, "");
        UiBlocker.Set("save_panel", panel, scale);

        GUILayout.BeginArea(new Rect(panel.x + 8, panel.y + 8, panel.width - 16, panel.height - 16));
        if (!confirmNew)
        {
            if (GUILayout.Button("Saqlash", btn, GUILayout.Height(44))) Save(true);
            if (GUILayout.Button("Yangi o'yin", btn, GUILayout.Height(44))) confirmNew = true;
        }
        else
        {
            GUILayout.Label("Barcha yutuqlar o'chadi. Yangidan boshlaysizmi?", label);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ha", btn, GUILayout.Height(44))) NewGame();
            if (GUILayout.Button("Yo'q", btn, GUILayout.Height(44))) confirmNew = false;
            GUILayout.EndHorizontal();
        }
        if (note.Length > 0) GUILayout.Label(note, label);
        GUILayout.EndArea();
    }
}
