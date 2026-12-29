using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class Inventory : MonoBehaviour
{
    public SurvivalStats stats;
    public TravelController travel;

    [Header("Boshlang'ich narsalar (id:soni)")]
    public string[] startItems = { "knife:1", "canned_meat:2", "water_bottle:2", "bandage:2" };
#if UNITY_EDITOR
    [Header("Test")]
    public bool debugStartKit = true;   // yangi o'yinda test to'plamini ham beradi
    [TextArea(3, 8)]
    public string debugKit =
        "fishing_rod:1;homemade_fishing_rod:1;bread:10;stale_bread:5;fat:5;rotten_food:5;" +
        "pistol:2;homemade_pistol:2;pistol_ammo:200;homemade_ammo:200;" +
        "akm:1;auto_ammo:300;svd:1;rifle_ammo:60;crossbow:1;arrow:40;grenade:10;axe:1;" +
            "canned_meat:10;water_bottle:10;sausage:5;medkit:5;bandage:10";
    [Header("Test: o'yin davomida berish")]
    public string debugGive = "molotov:5";
    public bool debugGiveNow;   // belgilansa, debugGive dagi narsalar darhol beriladi
#endif
    public string startWeapon = "knife";
    public float fistDamage = 4f;
    public float maxWeight = 30f;

    [Header("Qidirish")]
    [Range(0f, 1f)] public float itemFindChance = 0.6f;
    public int maxItemsPerSearch = 2;

    readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    string weaponId;
    // jihoz uyalari: kostyum, zirh, sumka, niqob, chiroq, transport
    public static readonly string[] EquipSlots = { "suit", "armor", "bag", "mask", "lamp", "vehicle" };
    readonly Dictionary<string, string> equip = new Dictionary<string, string>();
    bool open;
    int tab;
    Vector2 scroll;
    string note = "";

    static readonly string[] TabNames = { "Hammasi", "Ovqat", "Ichimlik", "Dori", "Qurol", "Kiyim", "Boshqa" };
    static readonly string[][] TabTypes =
    {
        null,
        new[] { "food" },
        new[] { "drink" },
        new[] { "med" },
        new[] { "weapon", "ammo" },
        new[] { "armor" },
        new[] { "misc" }
    };

    // kostyum va zirh himoyasi yig'indisi (jangda "Himoya" ga qo'shiladi)
    public float ArmorDefense
    {
        get
        {
            float s = 0f;
            foreach (var kv in equip)
            {
                var d = ItemDatabase.Get(kv.Value);
                if (d != null) s += d.defense;
            }
            return s;
        }
    }

    [HideInInspector] public float bonusCarry;   // qobiliyatlardan
    public float MaxWeight { get { return maxWeight + EquipTagFloat("carry") + bonusCarry + VehicleCarryBonus(); } }

    // "Yuk tashuvchi": transport sig'imi +%
    float VehicleCarryBonus()
    {
        string v;
        if (!equip.TryGetValue("vehicle", out v)) return 0f;
        string s = TagValue(ItemDatabase.Get(v), "carry");
        float c;
        return s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out c)
            ? c * AbilityBonus.Get("vehicle_carry") / 100f : 0f;
    }
    public float RadProtection { get { return EquipTagFloat("radprot"); } }   // soatiga birlik

    float EquipTagFloat(string key)
    {
        float s = 0f;
        foreach (var kv in equip)
        {
            var ed = ItemDatabase.Get(kv.Value);
            string flt = TagValue(ed, "filter");
            if (flt != null && !Has(flt)) continue;
            string v = TagValue(ed, key);
            float f;
            if (v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) s += f;
        }
        return s;
    }

    static string TagValue(ItemDef d, string key)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return null;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith(key + "=")) return s.Substring(key.Length + 1);
        }
        return null;
    }

    // narsa qaysi uyaga kiyiladi (tegi bo'lmagan kiyim: kostyum)
    public static string SlotOf(ItemDef d)
    {
        string v = TagValue(d, "slot");
        if (v != null) return v;
        return d != null && d.type == "armor" ? "suit" : null;
    }

    public string Equipped(string slot)
    {
        string id;
        return equip.TryGetValue(slot, out id) ? id : null;
    }

    public bool IsEquipped(string id)
    {
        foreach (var kv in equip) if (kv.Value == id) return true;
        return false;
    }

    public void ToggleEquip(ItemDef d)
    {
        string s = SlotOf(d);
        if (s == null) return;
        if (Equipped(s) == d.id)
        {
            equip.Remove(s);
            note = d.name + " yechildi";
        }
        else
        {
            equip[s] = d.id;
            note = d.name + " kiyildi";
        }
    }

    public string EquipString()
    {
        var parts = new List<string>();
        foreach (var kv in equip) parts.Add(kv.Key + "=" + kv.Value);
        return string.Join(";", parts);
    }

    public void LoadEquip(string s)
    {
        equip.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            var kv = part.Split('=');
            if (kv.Length >= 2 && Has(kv[1].Trim())) equip[kv[0].Trim()] = kv[1].Trim();
        }
    }

    void Start()
    {
        ItemDatabase.Load();
        foreach (var s in startItems)
        {
            if (string.IsNullOrEmpty(s)) continue;
            string[] p = s.Split(':');
            int n = 1;
            if (p.Length > 1) int.TryParse(p[1], out n);
            Add(p[0].Trim(), n);
        }
#if UNITY_EDITOR
        if (debugStartKit && !string.IsNullOrEmpty(debugKit))
            foreach (var s in debugKit.Split(';'))
            {
                var p = s.Trim().Split(':');
                if (p[0].Length == 0) continue;
                if (ItemDatabase.Get(p[0]) == null) { Debug.LogWarning("Test to'plami: noma'lum item " + p[0]); continue; }
                int n = 1;
                if (p.Length > 1) int.TryParse(p[1], out n);
                Add(p[0], n);
            }
#endif
        if (Has(startWeapon)) weaponId = startWeapon;
        if (weaponId != null) AddToSlots(weaponId);
    }

#if UNITY_EDITOR
    void Update()
    {
        if (!debugGiveNow) return;
        debugGiveNow = false;
        foreach (var s in debugGive.Split(';'))
        {
            var p = s.Trim().Split(':');
            if (p[0].Length == 0) continue;
            if (ItemDatabase.Get(p[0]) == null) { Debug.LogWarning("Test: noma'lum item " + p[0]); continue; }
            int n = 1;
            if (p.Length > 1) int.TryParse(p[1], out n);
            Add(p[0], n);
            Debug.Log("Test: berildi " + p[0] + " x" + n);
        }
    }
#endif

    void OnDestroy()
    {
        if (stats != null) stats.Searched -= OnSearched;
        UiBlocker.Clear("inv_button");
        UiBlocker.Clear("inv_panel");
    }

    public int Count(string id)
    {
        int n;
        return id != null && counts.TryGetValue(id, out n) ? n : 0;
    }

    public bool Has(string id) { return Count(id) > 0; }

    public void Add(string id, int n)
    {
        if (n <= 0) return;
        if (ItemDatabase.Get(id) == null)
        {
            Debug.LogWarning("Noma'lum item: " + id);
            return;
        }
        counts[id] = Count(id) + n;
    }

    public bool Remove(string id, int n)
    {
        int have = Count(id);
        if (have < n) return false;
        if (have == n) counts.Remove(id);
        else counts[id] = have - n;
        for (int i = 0; i < SlotCount; i++) if (slots[i] != null && !Has(slots[i])) slots[i] = null;
        if (!Has(weaponId)) weaponId = FirstSlotWeapon();
        foreach (var s in new List<string>(equip.Keys)) if (!Has(equip[s])) equip.Remove(s);
        return true;
    }

    public float TotalWeight
    {
        get
        {
            float w = 0f;
            foreach (var kv in counts)
            {
                var d = ItemDatabase.Get(kv.Key);
                if (d != null) w += d.weight * kv.Value;
            }
            return w;
        }
    }

    // Oddiy jang uchun: o'rtacha zarar (o'q bo'lsa sarflanadi)
    public void GetAttack(out float dmg, out string weaponName)
    {
        var w = ItemDatabase.Get(weaponId);
        if (w == null)
        {
            dmg = fistDamage;
            weaponName = "Musht";
            return;
        }
        if (!string.IsNullOrEmpty(w.ammo) && !Remove(w.ammo, 1))
        {
            dmg = fistDamage;
            weaponName = "Musht (o'q yo'q)";
            return;
        }
        dmg = (w.dmgMin + w.dmgMax) * 0.5f;
        weaponName = w.name;
    }

    void OnSearched(int biome)
    {
        if (Random.value > itemFindChance) return;
        int n = Random.Range(1, maxItemsPerSearch + 1);
        var found = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var reg = travel != null ? travel.CurrentRegion : null;
            var d = ItemDatabase.RandomForBiome(biome, reg != null ? reg.id : null);
            if (d == null) continue;
            Add(d.id, 1);
            found.Add(d.name);
        }
        if (found.Count > 0 && travel != null)
            travel.SetMessage("Narsa topildi: " + string.Join(", ", found));
    }

    // to'la ko'rsatkichni to'ldirib bo'lmaydi: narsa kamida bittasiga foyda bersa ishlatiladi.
    // Foydasi bo'lmasa sababini qaytaradi, foydasi bo'lsa null
    string WhyFull(ItemDef d)
    {
        if (TagValue(d, "pack") != null) return null;   // quti ochiladi, yeyilmaydi
        var full = new List<string>();
        if (d.food > 0f) { if (stats.MaxFood - stats.food >= 1f) return null; full.Add("ozuqa"); }
        if (d.water > 0f) { if (stats.MaxWater - stats.water >= 1f) return null; full.Add("suv"); }
        if (TagNum(d, "energy") > 0f) { if (stats.maxEnergy - stats.energy >= 1f) return null; full.Add("energiya"); }
        if (d.health > 0f) { if (stats.maxHealth - stats.health >= 1f) return null; full.Add("sog'liq"); }
        if (d.rad < 0f && stats.radiation >= 1f) return null;
        if (full.Count == 0) return d.rad < 0f ? "Radiatsiya yo'q, " + d.name + " kerak emas" : null;
        string s = string.Join(", ", full) + " to'la";
        return char.ToUpper(s[0]) + s.Substring(1);
    }

    public void Use(ItemDef d)
    {
        if (stats == null || stats.IsDead) return;
        if (travel != null && travel.locked)
        {
            note = "Hozir mumkin emas";
            return;
        }

        float xpv = TagNum(d, "xp");
        if (xpv > 0f)
        {
            if (progression == null) progression = GetComponent<ProgressionSystem>();
            if (progression != null) progression.AddXp(xpv);
            Remove(d.id, 1);
            note = d.name + " o'qildi: +" + Mathf.RoundToInt(xpv) + " tajriba";
            return;
        }

        switch (d.type)
        {
            case "food":
            case "drink":
            case "med":
                string pack = TagValue(d, "pack");
                if (pack != null)
                {
                    Remove(d.id, 1);
                    var got = new List<string>();
                    foreach (var p in pack.Split('|'))
                    {
                        var kv = p.Split(':');
                        int n = 1;
                        if (kv.Length > 1) int.TryParse(kv[1], out n);
                        var pd = ItemDatabase.Get(kv[0].Trim());
                        if (pd == null) continue;
                        Add(pd.id, n);
                        got.Add(pd.name + (n > 1 ? " x" + n : ""));
                    }
                    note = d.name + " ochildi: " + string.Join(", ", got);
                    break;
                }
                string why = WhyFull(d);
                if (why != null) { note = why; break; }
                float drinkBonus = d.water > 0f ? AbilityBonus.Get("drink_bonus") : 0f;         // "Chanqoqqa chidamlilik"
                float sausageBonus = d.id == "sausage" ? AbilityBonus.Get("food_sausage") : 0f;  // "Kolbasa ishqibozi"
                stats.Loot(d.food + sausageBonus, d.water + drinkBonus);
                float en = TagNum(d, "energy");
                if (en > 0f) stats.energy = Mathf.Min(stats.maxEnergy, stats.energy + en);
                stats.radiation = Mathf.Max(0f, stats.radiation + d.rad);
                if (d.health < 0f) { stats.lastDamageSource = d.name; stats.Damage(-d.health); }
                else stats.health = Mathf.Min(stats.maxHealth, stats.health + d.health);
                Remove(d.id, 1);
                note = d.name + " ishlatildi";
                if (d.type != "med") TaskSystem.Report("eat");
                break;
            case "weapon":
                note = "Qurollar jang oldidan tanlanadi";
                break;
            case "armor":
                ToggleEquip(d);
                break;
            default:
                note = d.name + ": hozircha ishlatib bo'lmaydi";
                break;
        }
    }

    bool InTab(ItemDef d)
    {
        var types = TabTypes[tab];
        if (types == null) return true;
        foreach (var t in types)
            if (d.type == t) return true;
        return false;
    }

    static string ActionLabel(ItemDef d, bool equipped)
    {
        switch (d.type)
        {
            case "food": return "Yeyish";
            case "drink": return "Ichish";
            case "med": return "Davolash";
            case "weapon":
            case "armor": return equipped ? "Jihozlangan" : "Jihozlash";
            default: return "";
        }
    }

    public string WeaponId { get { return weaponId; } }
    public string ArmorId { get { return Equipped("suit"); } }

    // --- jang uchun qurol uyalari ---
    public const int MaxSlots = 4;          // eng ko'p uyalar soni
    public static int SlotCount = 3;        // hozir ochiq uyalar (qobiliyat bilan 4 ga oshadi)
    readonly string[] slots = new string[MaxSlots];

    public string SlotId(int i) { return i >= 0 && i < SlotCount ? slots[i] : null; }
    public ItemDef SlotItem(int i) { return ItemDatabase.Get(SlotId(i)); }

    public bool InSlots(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        foreach (var s in slots) if (s == id) return true;
        return false;
    }

    public int FirstSlotIndex()
    {
        for (int i = 0; i < SlotCount; i++) if (!string.IsNullOrEmpty(slots[i])) return i;
        return 0;
    }

    bool AddToSlots(string id)
    {
        if (InSlots(id)) return true;
        for (int i = 0; i < SlotCount; i++)
            if (string.IsNullOrEmpty(slots[i])) { slots[i] = id; return true; }
        return false;
    }

    void RemoveFromSlots(string id)
    {
        for (int i = 0; i < SlotCount; i++) if (slots[i] == id) slots[i] = null;
    }
    // jang oldidan tanlash oynasi uchun
    public bool Equip(string id)
    {
        if (!Has(id)) return false;
        bool ok = AddToSlots(id);
        weaponId = FirstSlotWeapon();
        return ok;
    }

    public void Unequip(string id)
    {
        RemoveFromSlots(id);
        weaponId = FirstSlotWeapon();
    }

    string FirstSlotWeapon()
    {
        foreach (var s in slots) if (!string.IsNullOrEmpty(s)) return s;
        return null;
    }

    // ---------- qalqon: kostyum va zirh holati ----------
    readonly Dictionary<string, float> armorLeft = new Dictionary<string, float>();   // zirh: qolgan qalqon
    readonly Dictionary<string, float> suitMax = new Dictionary<string, float>();     // kostyum: eskirgan eng ko'p qalqon
    [Header("Qalqon va ta'mir")]
    public float suitDamagedWear = 0.05f;   // jangda zarar olgan kostyum
    public float suitBrokenWear = 0.10f;    // jangda 0 ga tushgan kostyum
    public float repairCostFactor = 0.4f;   // to'liq ta'mir = retsept materiallarining 40% i

    public static float ShieldOf(ItemDef d)
    {
        float f;
        string v = TagValue(d, "shield");
        return v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : 0f;
    }

    public float ArmorLeft(string id)
    {
        float v;
        return armorLeft.TryGetValue(id, out v) ? v : ShieldOf(ItemDatabase.Get(id));
    }

    public float SuitMax(string id)
    {
        float v;
        return suitMax.TryGetValue(id, out v) ? v : ShieldOf(ItemDatabase.Get(id));
    }

    // jang boshida: zirh va kostyum qalqonlari
    public void BattleShield(out float armor, out float suit)
    {
        string a = Equipped("armor"), s = Equipped("suit");
        armor = a != null ? ArmorLeft(a) : 0f;
        suit = s != null ? SuitMax(s) : 0f;
    }

    // jang oxirida: zirh qolganini saqlaydi yoki buziladi, kostyum eskiradi
    public string ApplyBattleResult(float armorNow, float suitNow, bool suitHit)
    {
        var msgs = new List<string>();
        string a = Equipped("armor");
        if (a != null)
        {
            var d = ItemDatabase.Get(a);
            if (armorNow <= 0.5f) { armorLeft.Remove(a); Remove(a, 1); msgs.Add(d.name + " buzildi"); }
            else armorLeft[a] = armorNow;
        }
        string s = Equipped("suit");
        if (s != null && suitHit)
        {
            var d = ItemDatabase.Get(s);
            float baseS = ShieldOf(d);
            float m = SuitMax(s) - (suitNow <= 0.5f ? suitBrokenWear : suitDamagedWear) * baseS;
            if (m <= 0.5f) { suitMax.Remove(s); Remove(s, 1); msgs.Add(d.name + " yaroqsiz bo'ldi"); }
            else suitMax[s] = m;
        }
        return string.Join(", ", msgs);
    }

    static bool ItemHasTag(ItemDef d, string tag)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return false;
        foreach (var t in d.tags.Split(';')) if (t.Trim() == tag) return true;
        return false;
    }

    int HaveIng(Ingredient ing)
    {
        if (!ing.isTag) return Count(ing.key);
        int s = 0;
        foreach (var kv in counts) if (ItemHasTag(ItemDatabase.Get(kv.Key), ing.key)) s += kv.Value;
        return s;
    }

    void TakeIng(Ingredient ing, int n)
    {
        if (!ing.isTag) { Remove(ing.key, Mathf.Min(n, Count(ing.key))); return; }
        foreach (var k in new List<string>(counts.Keys))
        {
            if (n <= 0) break;
            if (!ItemHasTag(ItemDatabase.Get(k), ing.key)) continue;
            int t = Mathf.Min(n, Count(k));
            Remove(k, t);
            n -= t;
        }
    }

    static string IngName(Ingredient ing)
    {
        if (ing.isTag) return ing.key == "wood" ? "Yog'och" : ing.key == "metal" ? "Temir" : ing.key;
        var d = ItemDatabase.Get(ing.key);
        return d != null ? d.name : ing.key;
    }

    // ---------- qadash: "Hammasini tashlash"da shu miqdor qoladi ----------
    readonly Dictionary<string, int> pins = new Dictionary<string, int>();

    public int Pinned(string id) { int n; return id != null && pins.TryGetValue(id, out n) ? n : -1; }
    public void SetPin(string id, int keep) { if (keep < 0) pins.Remove(id); else pins[id] = keep; }

    public string PinsString()
    {
        var parts = new List<string>();
        foreach (var kv in pins) parts.Add(kv.Key + ":" + kv.Value);
        return string.Join(";", parts);
    }

    public void LoadPins(string s)
    {
        pins.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            var kv = part.Split(':');
            int n;
            if (kv.Length >= 2 && int.TryParse(kv[1], out n)) pins[kv[0].Trim()] = n;
        }
    }

    // ta'mir uchun kerakli materiallar: (kalit, (bor, kerak)); kalit "@teg" bo'lishi mumkin
    public List<KeyValuePair<string, Vector2Int>> RepairNeeds(ItemDef d)
    {
        var l = new List<KeyValuePair<string, Vector2Int>>();
        if (d == null || WearFraction(d) <= 0.001f) return l;
        if (IsVehicleRepair(d))
        {
            foreach (var kv in RepairCost(d)) l.Add(new KeyValuePair<string, Vector2Int>(kv.Key, new Vector2Int(HaveKey(kv.Key), kv.Value)));
            return l;
        }
        var r = RepairRecipe(d);
        if (r == null) return l;
        float miss = Mathf.Min(WearFraction(d), repairStep);
        foreach (var ing in r.ingredients)
        {
            int need = Mathf.Max(1, Mathf.CeilToInt(ing.amount * repairCostFactor * miss));
            l.Add(new KeyValuePair<string, Vector2Int>((ing.isTag ? "@" : "") + ing.key, new Vector2Int(HaveIng(ing), need)));
        }
        return l;
    }

    // ---------- transport ta'miri: repair= tegi bo'yicha, har safar +50% ----------
    [Header("Transport ta'miri")]
    public float vehicleRepair = 0.25f;
    public float repairStep = 0.25f;   // kostyum bir bosishda shuncha tiklanadi

    // tugmada ko'rsatiladigan foiz
    public int RepairPercent(ItemDef d)
    {
        return Mathf.RoundToInt((IsVehicleRepair(d) ? vehicleRepair : repairStep) * 100f);
    }

    // ta'mir retsepti: yasash retseptidan; bo'lmasa kostyumning "repair=" tegidan
    static RecipeDef RepairRecipe(ItemDef d)
    {
        var r = RecipeDatabase.ForResult(d.id);
        if (r != null) return r;
        var cost = RepairCost(d);
        if (cost.Count == 0) return null;
        r = new RecipeDef { id = "repair_" + d.id, result = d.id };
        foreach (var kv in cost)
        {
            bool tag = kv.Key.StartsWith("@");
            r.ingredients.Add(new Ingredient { key = tag ? kv.Key.Substring(1) : kv.Key, isTag = tag, amount = kv.Value });
        }
        return r;
    }

    static bool IsVehicleRepair(ItemDef d) { return d != null && MaxDur(d) > 0 && TagValue(d, "repair") != null; }

    // "bike_parts:2|@adhesive:1|oil:50" -> (kalit, teg mi, soni)
    static List<KeyValuePair<string, int>> RepairCost(ItemDef d)
    {
        var l = new List<KeyValuePair<string, int>>();
        string v = TagValue(d, "repair");
        if (v == null) return l;
        foreach (var p in v.Split('|'))
        {
            var kv = p.Split(':');
            int n;
            if (kv.Length >= 2 && int.TryParse(kv[1], out n)) l.Add(new KeyValuePair<string, int>(kv[0].Trim(), n));
        }
        return l;
    }

    int HaveKey(string k)
    {
        if (!k.StartsWith("@")) return Count(k);
        string tag = k.Substring(1);
        int s = 0;
        foreach (var kv in counts) if (ItemHasTag(ItemDatabase.Get(kv.Key), tag)) s += kv.Value;
        return s;
    }

    void TakeKey(string k, int n)
    {
        if (!k.StartsWith("@")) { Remove(k, Mathf.Min(n, Count(k))); return; }
        string tag = k.Substring(1);
        var keys = new List<string>(counts.Keys);
        keys.Sort((a, b) => (b == "glue").CompareTo(a == "glue"));   // avval yelim
        foreach (var key in keys)
        {
            if (n <= 0) break;
            if (!ItemHasTag(ItemDatabase.Get(key), tag)) continue;
            int t = Mathf.Min(n, Count(key));
            Remove(key, t);
            n -= t;
        }
    }

    static string KeyName(string k)
    {
        if (k == "@adhesive") return "Kley yoki izolenta";
        var d = ItemDatabase.Get(k.TrimStart('@'));
        return d != null ? d.name : k;
    }

    string VehicleRepairPreview(ItemDef d)
    {
        if (WearFraction(d) <= 0.001f) return "ta'mir kerak emas";
        var parts = new List<string>();
        foreach (var kv in RepairCost(d)) parts.Add(KeyName(kv.Key) + " " + HaveKey(kv.Key) + "/" + kv.Value);
        return string.Join(", ", parts) + " (+" + Mathf.RoundToInt(vehicleRepair * 100f) + "%)";
    }

    string VehicleRepair(ItemDef d)
    {
        if (WearFraction(d) <= 0.001f) return d.name + " butun";
        foreach (var kv in RepairCost(d)) if (HaveKey(kv.Key) < kv.Value) return "Ta'mir uchun material yetarli emas";
        foreach (var kv in RepairCost(d)) TakeKey(kv.Key, kv.Value);
        int max = MaxDur(d);
        var l = DurList(d.id);
        if (l != null && l.Count > 0)
        {
            l[0] = Mathf.Min(max, l[0] + Mathf.RoundToInt(max * vehicleRepair));
            l.Sort();
        }
        return d.name + " ta'mirlandi: " + CurrentDur(d.id) + " / " + max;
    }

    public bool CanRepair(ItemDef d)
    {
        return d != null && ((SlotOf(d) == "suit" && ShieldOf(d) > 0f) || IsVehicleRepair(d));
    }

    public float WearFraction(ItemDef d)
    {
        if (IsVehicleRepair(d))
        {
            int max = MaxDur(d), cur = CurrentDur(d.id);
            return max > 0 && cur >= 0 ? Mathf.Clamp01(1f - cur / (float)max) : 0f;
        }
        float b = ShieldOf(d);
        return b > 0f ? Mathf.Clamp01(1f - SuitMax(d.id) / b) : 0f;
    }

    public string RepairPreview(ItemDef d)
    {
        if (IsVehicleRepair(d)) return VehicleRepairPreview(d);
        var r = RepairRecipe(d);
        if (r == null) return "ta'mir retsepti hali yo'q";
        float miss = WearFraction(d);
        if (miss <= 0.001f) return "ta'mir kerak emas";
        miss = Mathf.Min(miss, repairStep);
        var parts = new List<string>();
        foreach (var ing in r.ingredients)
        {
            int need = Mathf.Max(1, Mathf.CeilToInt(ing.amount * repairCostFactor * miss));
            parts.Add(IngName(ing) + " " + HaveIng(ing) + "/" + need);
        }
        return string.Join(", ", parts);
    }

    public string Repair(ItemDef d)
    {
        if (IsVehicleRepair(d)) return VehicleRepair(d);
        var r = RepairRecipe(d);
        if (r == null) return "Bu kostyum uchun ta'mir retsepti hali yo'q";
        float baseS = ShieldOf(d);
        float miss = WearFraction(d);
        if (miss <= 0.001f) return d.name + " butun";
        miss = Mathf.Min(miss, repairStep);   // bir bosishda 25%
        // material yetganicha tiklanadi
        float frac = miss;
        foreach (var ing in r.ingredients)
        {
            float need = ing.amount * repairCostFactor * miss;
            if (need > 0f) frac = Mathf.Min(frac, miss * HaveIng(ing) / need);
        }
        if (frac <= 0.001f) return "Ta'mir uchun material yetarli emas";
        foreach (var ing in r.ingredients) TakeIng(ing, Mathf.CeilToInt(ing.amount * repairCostFactor * frac));
        suitMax[d.id] = Mathf.Min(baseS, SuitMax(d.id) + frac * baseS);
        return d.name + " ta'mirlandi: " + Mathf.RoundToInt(SuitMax(d.id)) + " / " + Mathf.RoundToInt(baseS);
    }

    // ---------- fraksiya ustaxonasi: to'liq ta'mir ----------
    // 0..1: buyum qanchalik eskirgan (kostyum, zirh yoki chidamlilik)
    public float FactionWear(string id)
    {
        var d = ItemDatabase.Get(id);
        if (d == null || !Has(id)) return 0f;
        float w = 0f, b = ShieldOf(d);
        if (b > 0f)
        {
            string slot = SlotOf(d);
            if (slot == "suit") w = Mathf.Max(w, 1f - SuitMax(id) / b);
            else if (slot == "armor") w = Mathf.Max(w, 1f - ArmorLeft(id) / b);
        }
        int max = MaxDur(d);
        if (max > 0)
        {
            var l = DurList(id);
            if (l != null && l.Count > 0) w = Mathf.Max(w, 1f - l[0] / (float)max);
        }
        return Mathf.Clamp01(w);
    }

    public List<string> WornItems()
    {
        var res = new List<string>();
        foreach (var id in new List<string>(counts.Keys))
            if (FactionWear(id) > 0.001f) res.Add(id);
        return res;
    }

    public void FactionRepair(string id)
    {
        var d = ItemDatabase.Get(id);
        if (d == null) return;
        suitMax.Remove(id);
        armorLeft.Remove(id);
        int max = MaxDur(d);
        var l = max > 0 ? DurList(id) : null;
        if (l != null && l.Count > 0) { l[0] = max; l.Sort(); }
    }

    // ---------- chiroq va filtr ----------
    readonly Dictionary<string, int> lampCharges = new Dictionary<string, int>();
    [Header("Chiroq va filtr")]
    public float filterHours = 24f;   // bitta filtr radiatsiyada necha soatga yetadi
    float filterUsed;

    public static bool HasFlag(ItemDef d, string tag) { return ItemHasTag(d, tag); }
    public static float Num(ItemDef d, string key) { return TagNum(d, key); }
    public static string Str(ItemDef d, string key) { return TagValue(d, key); }
    ProgressionSystem progression;
    static float TagNum(ItemDef d, string key)
    {
        float f;
        string v = TagValue(d, key);
        return v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : 0f;
    }

    public int LampCharges(string id)
    {
        int v;
        return lampCharges.TryGetValue(id, out v) ? v : Mathf.RoundToInt(TagNum(ItemDatabase.Get(id), "charges"));
    }

    // chiroq bormi va zaryadi (yoki almashtirish uchun batareyka) bormi
    public bool LampReady
    {
        get
        {
            string l = Equipped("lamp");
            if (l == null) return false;
            if (LampCharges(l) > 0) return true;
            string b = TagValue(ItemDatabase.Get(l), "battery");
            return b != null && Has(b);
        }
    }

    // bitta binoni qidirishga bir zaryad; tugasa, batareyka o'zi almashtiriladi
    public string UseLampCharge()
    {
        string l = Equipped("lamp");
        if (l == null) return null;
        var d = ItemDatabase.Get(l);
        int c = LampCharges(l);
        string msg = "";
        if (c <= 0)
        {
            string b = TagValue(d, "battery");
            if (b == null || !Has(b)) return null;
            Remove(b, 1);
            c = Mathf.RoundToInt(TagNum(d, "charges"));
            msg = "Batareyka almashtirildi. ";
        }
        lampCharges[l] = c - 1;
        if (c - 1 <= 0 && TagValue(d, "battery") == null)   // batareyasiz chiroq (mash'al) yonib tugaydi
        {
            lampCharges.Remove(l);
            Remove(l, 1);
            return msg + d.name + " yonib tugadi";
        }
        return msg + d.name + ": " + (c - 1) + " zaryad qoldi";
    }

    // radioaktiv hududdagi vaqt protivogaz filtrini sarflaydi
    public void ConsumeFilter(float hours)
    {
        string m = Equipped("mask");
        if (m == null) return;
        string f = TagValue(ItemDatabase.Get(m), "filter");
        if (f == null || !Has(f)) return;
        filterUsed += hours;
        while (filterUsed >= filterHours && Has(f))
        {
            filterUsed -= filterHours;
            Remove(f, 1);
        }
    }

    // ---------- chidamlilik: har bir nusxaning qolgan ishlatishlari, eng eskisi birinchi ----------
    readonly Dictionary<string, List<int>> durs = new Dictionary<string, List<int>>();

    public static int MaxDur(ItemDef d) { return Mathf.RoundToInt(TagNum(d, "dur")); }

    List<int> DurList(string id)
    {
        int max = MaxDur(ItemDatabase.Get(id));
        if (max <= 0) return null;
        List<int> l;
        if (!durs.TryGetValue(id, out l)) durs[id] = l = new List<int>();
        int n = Count(id);
        while (l.Count < n) l.Add(max);
        l.Sort();
        while (l.Count > n) l.RemoveAt(0);   // yo'qotilganlar: eng eskisi ketadi
        return l;
    }

    public int CurrentDur(string id)
    {
        var l = DurList(id);
        return l != null && l.Count > 0 ? l[0] : -1;
    }

    // bir marta ishlatish: eng eskirgan nusxa eskiradi, 0 ga yetsa sinadi
    public string UseDurability(string id, int amount = 1)
    {
        var l = DurList(id);
        if (l == null || l.Count == 0) return null;
        if (l[0] <= 0) return null;                  // allaqachon buzilgan
        l[0] = Mathf.Max(0, l[0] - amount);
        if (l[0] > 0) return null;
        var d = ItemDatabase.Get(id);
        return (d != null ? d.name : id) + " buzildi: kuchi 50% ga tushdi";   // qurol qoladi, ta'mirlanmaydi
    }
    public string WearString()
    {
        var parts = new List<string>();
        foreach (var kv in armorLeft) parts.Add("a:" + kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
        foreach (var kv in suitMax) parts.Add("s:" + kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
        foreach (var kv in lampCharges) parts.Add("l:" + kv.Key + "=" + kv.Value);
        parts.Add("f:filter=" + filterUsed.ToString(CultureInfo.InvariantCulture));
        foreach (var k in new List<string>(durs.Keys))
        {
            var l = DurList(k);
            if (l != null && l.Count > 0) parts.Add("u:" + k + "=" + string.Join("|", l));
        }
        return string.Join(";", parts);
    }

    public void LoadWear(string s)
    {
        armorLeft.Clear();
        durs.Clear();
        suitMax.Clear();
        lampCharges.Clear();
        filterUsed = 0f;
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            if (part.StartsWith("u:"))
            {
                int e = part.IndexOf('=');
                if (e > 2)
                {
                    var l = new List<int>();
                    foreach (var dv in part.Substring(e + 1).Split('|')) { int x; if (int.TryParse(dv, out x)) l.Add(x); }
                    durs[part.Substring(2, e - 2)] = l;
                }
                continue;
            }
            int eq = part.IndexOf('=');
            float v;
            if (part.Length < 3 || eq < 3 || !float.TryParse(part.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
            string id = part.Substring(2, eq - 2);
            if (part.StartsWith("a:")) armorLeft[id] = v;
            else if (part.StartsWith("s:")) suitMax[id] = v;
            else if (part.StartsWith("l:")) lampCharges[id] = Mathf.RoundToInt(v);
            else if (part.StartsWith("f:")) filterUsed = v;
        }
    }
    public string SlotsString() { return string.Join(",", slots); }

    public void LoadSlots(string data)
    {
        for (int i = 0; i < SlotCount; i++) slots[i] = null;
        if (!string.IsNullOrEmpty(data))
        {
            string[] p = data.Split(',');
            for (int i = 0; i < SlotCount && i < p.Length; i++)
            {
                string id = p[i].Trim();
                if (id.Length > 0 && Has(id)) slots[i] = id;
            }
        }
        if (FirstSlotWeapon() == null && !string.IsNullOrEmpty(weaponId)) slots[0] = weaponId;
        weaponId = FirstSlotWeapon();
    }

    public void GetSlotWeapon(int i, out string name, out float dmgMin, out float dmgMax,
                              out int range, out int apCost, out string ammoId)
    {
        var w = SlotItem(i);
        if (w == null)
        {
            name = "Musht";
            dmgMin = fistDamage * 0.75f;
            dmgMax = fistDamage * 1.25f;
            range = 1;
            apCost = 2;
            ammoId = null;
            return;
        }
        name = w.name;
        dmgMin = w.dmgMin;
        dmgMax = w.dmgMax;
        range = Mathf.Max(1, w.range);
        apCost = Mathf.Max(1, w.ap);
        ammoId = string.IsNullOrEmpty(w.ammo) ? null : w.ammo;
    }
    
    // Shu uyadagi qurol zirhni teshadimi (o'qi bo'lsa)
    public bool SlotAntiArmor(int i)
    {
        var w = SlotItem(i);
        if (w == null || !w.antiArmor) return false;
        return string.IsNullOrEmpty(w.ammo) || Count(w.ammo) > 0;
    }
    // --- saqlash va yuklash ---
    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in counts) parts.Add(kv.Key + ":" + kv.Value);
        return string.Join(";", parts);
    }

    public void LoadFromSave(string items, string weapon, string armor)
    {
        counts.Clear();
        if (!string.IsNullOrEmpty(items))
        {
            foreach (var part in items.Split(';'))
            {
                string[] kv = part.Split(':');
                if (kv.Length < 2) continue;
                int n;
                if (int.TryParse(kv[1], out n)) Add(kv[0].Trim(), n);
            }
        }
        weaponId = Has(weapon) ? weapon : null;
        equip.Clear();
        var ad = ItemDatabase.Get(armor);
        if (ad != null && Has(armor))
        {
            string s = SlotOf(ad);
            if (s != null) equip[s] = armor;
        }
    }

    // Katakli jang uchun jihozlangan qurol ma'lumoti
    public void GetGridWeapon(out string name, out float dmgMin, out float dmgMax,
                              out int range, out int apCost, out string ammoId)
    {
        var w = ItemDatabase.Get(weaponId);
        if (w == null)
        {
            name = "Musht";
            dmgMin = fistDamage * 0.75f;
            dmgMax = fistDamage * 1.25f;
            range = 1;
            apCost = 2;
            ammoId = null;
            return;
        }
        name = w.name;
        dmgMin = w.dmgMin;
        dmgMax = w.dmgMax;
        range = Mathf.Max(1, w.range);
        apCost = Mathf.Max(1, w.ap);
        ammoId = string.IsNullOrEmpty(w.ammo) ? null : w.ammo;
    }
    public void Toggle() { open = !open; }
    public void Close() { open = false; }
    public bool IsOpen { get { return open; } }
    public string Note { get { return note; } }
    public void SetNote(string n) { note = n; }

    public int CountType(string type)
    {
        int n = 0;
        foreach (var kv in counts)
        {
            var d = ItemDatabase.Get(kv.Key);
            if (d != null && d.type == type) n += kv.Value;
        }
        return n;
    }

    // Tezkor tugma uchun: eng to'yimli ovqat yoki ichimlikni ishlatish
    public string UseBest(string type)
    {
        ItemDef best = null;
        float bestVal = -1f;
        foreach (var d in ItemDatabase.All)
        {
            if (d.type != type || !Has(d.id)) continue;
            float v = type == "drink" ? d.water : d.food;
            if (v > bestVal) { bestVal = v; best = d; }
        }
        if (best == null) return type == "drink" ? "Ichimlik yo'q" : "Ovqat yo'q";
        Use(best);
        return note;
    }
    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) { UiBlocker.Clear("inv_panel"); return; }
        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 18 };
        var small = new GUIStyle(GUI.skin.button) { fontSize = 14 };
        var label = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };

        if (UiBlocker.LegacyGui)
        {
            Rect openBtn = new Rect(190, 360, 140, 50);
            if (GUI.Button(openBtn, open ? "Yopish" : "Inventar", btn)) open = !open;
            UiBlocker.Set("inv_button", openBtn, scale);
        }

        if (!open)
        {
            UiBlocker.Clear("inv_panel");
            return;
        }

        float sw = Screen.width / scale;
        float sh = Screen.height / scale;
        Rect panel = new Rect(10, 10, Mathf.Min(420f, sw - 20f), Mathf.Min(560f, sh * 0.6f));
        UiBlocker.Set("inv_panel", panel, scale);
        GUI.Box(panel, "");

        GUILayout.BeginArea(new Rect(panel.x + 8, panel.y + 8, panel.width - 16, panel.height - 16));
        var wDef = ItemDatabase.Get(weaponId);
        var aDef = ItemDatabase.Get(ArmorId);
        GUILayout.Label(string.Format("Og'irlik: {0:0.0} / {1:0} kg", TotalWeight, maxWeight), label);
        GUILayout.Label("Qurol: " + (wDef != null ? wDef.name : "yo'q") +
                        "   Kiyim: " + (aDef != null ? aDef.name : "yo'q"), label);

        tab = GUILayout.SelectionGrid(tab, TabNames, 4, small);

        scroll = GUILayout.BeginScrollView(scroll);
        bool any = false;
        foreach (var d in ItemDatabase.All)
        {
            int n = Count(d.id);
            if (n <= 0 || !InTab(d)) continue;
            any = true;
            GUILayout.BeginHorizontal();
            GUILayout.Label(d.name + "  x" + n, label);
            bool equipped = d.id == weaponId || d.id == ArmorId;
            string act = ActionLabel(d, equipped);
            if (act.Length > 0)
            {
                GUI.enabled = !equipped;
                if (GUILayout.Button(act, small, GUILayout.Width(120), GUILayout.Height(36))) Use(d);
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
        }
        if (!any) GUILayout.Label("Bu bo'limda narsa yo'q", label);
        GUILayout.EndScrollView();

        if (note.Length > 0) GUILayout.Label(note, label);
        GUILayout.EndArea();
    }
}
