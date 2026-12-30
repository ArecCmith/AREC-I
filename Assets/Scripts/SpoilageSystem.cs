using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class SpoilageSystem : MonoBehaviour
{
    public TravelController travel;
    public Inventory inventory;
    public GroundSystem ground;

    public float houseSlowdown = 5f;
    public string rottenItem = "rotten_food";

    readonly Dictionary<string, float> invLeft = new Dictionary<string, float>();     // id -> qolgan kun
    readonly Dictionary<string, float> groundLeft = new Dictionary<string, float>();  // "katak:id" -> qolgan kun
    Dictionary<string, int> invSnap = new Dictionary<string, int>();
    Dictionary<string, int> groundSnap = new Dictionary<string, int>();
    float timer;

    public static float LifeOf(ItemDef d)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return -1f;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            float v;
            if (s.StartsWith("spoil=") &&
                float.TryParse(s.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        }
        return -1f;
    }

    static bool IsCorpse(ItemDef d) { return d != null && d.tags != null && d.tags.Contains("corpse"); }
    static string Key(int cell, string id) { return cell + ":" + id; }
    static int CellOf(string key) { int c; int.TryParse(key.Substring(0, key.IndexOf(':')), out c); return c; }
    static string IdOf(string key) { return key.Substring(key.IndexOf(':') + 1); }

    void Start()
    {
        if (travel != null) travel.TimePassed += OnTimePassed;
    }

    void OnDestroy()
    {
        if (travel != null) travel.TimePassed -= OnTimePassed;
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer < 0.3f) return;
        timer = 0f;
        Sync();
    }

    public float InventoryLeft(string id)
    {
        float v;
        return invLeft.TryGetValue(id, out v) ? v : -1f;
    }

    public float GroundLeft(int cell, string id)
    {
        float v;
        return groundLeft.TryGetValue(Key(cell, id), out v) ? v : -1f;
    }

    Dictionary<string, int> InvCounts()
    {
        var d = new Dictionary<string, int>();
        if (inventory == null) return d;
        foreach (var part in inventory.SaveString().Split(';'))
        {
            string[] kv = part.Split(':');
            int n;
            if (kv.Length >= 2 && int.TryParse(kv[1], out n)) d[kv[0]] = n;
        }
        return d;
    }

    Dictionary<string, int> GroundCounts()
    {
        var d = new Dictionary<string, int>();
        if (ground == null) return d;
        foreach (var cell in ground.AllGround)
            foreach (var it in cell.Value)
                d[Key(cell.Key, it.Key)] = it.Value;
        return d;
    }

    static void Merge(Dictionary<string, float> dict, string key, int oldCount, int addCount, float addLeft)
    {
        float cur;
        if (oldCount <= 0 || !dict.TryGetValue(key, out cur)) { dict[key] = addLeft; return; }
        dict[key] = (cur * oldCount + addLeft * addCount) / (oldCount + addCount);
    }

    // Inventar va yerdagi o'zgarishlarni kuzatadi
    void Sync()
    {
        if (travel == null) return;
        var inow = InvCounts();
        var gnow = GroundCounts();
        int pc = ground != null ? ground.Here : travel.PlayerCell;      // shaharda: o'yinchi turgan bino

        // ko'chirilgan narsalar qolgan muddatini saqlab qoladi
        var fromInv = new Dictionary<string, float>();
        var fromGround = new Dictionary<string, float>();
        foreach (var kv in invSnap)
        {
            int n;
            inow.TryGetValue(kv.Key, out n);
            float l;
            if (n < kv.Value && invLeft.TryGetValue(kv.Key, out l)) fromInv[kv.Key] = l;
        }
        foreach (var kv in groundSnap)
        {
            int n;
            gnow.TryGetValue(kv.Key, out n);
            float l;
            if (n < kv.Value && CellOf(kv.Key) == pc && groundLeft.TryGetValue(kv.Key, out l)) fromGround[IdOf(kv.Key)] = l;
        }

        foreach (var kv in inow)
        {
            float life = LifeOf(ItemDatabase.Get(kv.Key));
            if (life <= 0f) continue;
            int old;
            invSnap.TryGetValue(kv.Key, out old);
            if (kv.Value <= old) continue;
            float add;
            if (!fromGround.TryGetValue(kv.Key, out add)) add = life;
            Merge(invLeft, kv.Key, old, kv.Value - old, add);
        }
        foreach (var key in new List<string>(invLeft.Keys)) if (!inow.ContainsKey(key)) invLeft.Remove(key);

        foreach (var kv in gnow)
        {
            string id = IdOf(kv.Key);
            var d = ItemDatabase.Get(id);
            float life = LifeOf(d);
            if (life <= 0f || IsCorpse(d)) continue;
            int old;
            groundSnap.TryGetValue(kv.Key, out old);
            if (kv.Value <= old) continue;
            float add;
            if (!(CellOf(kv.Key) == pc && fromInv.TryGetValue(id, out add))) add = life;
            Merge(groundLeft, kv.Key, old, kv.Value - old, add);
        }
        foreach (var key in new List<string>(groundLeft.Keys)) if (!gnow.ContainsKey(key)) groundLeft.Remove(key);

        invSnap = inow;
        groundSnap = gnow;
    }

    void OnTimePassed(float days, int biome)
    {
        Sync();
        int pc = travel.PlayerCell;
        var rotted = new List<string>();

        float invFactor = ground != null && ground.HasHouse(pc) ? 1f / houseSlowdown : 1f;
        foreach (var id in new List<string>(invLeft.Keys))
        {
            invLeft[id] -= days * invFactor;
            if (invLeft[id] > 0f) continue;
            int n = inventory.Count(id);
            invLeft.Remove(id);
            if (n <= 0) continue;
            inventory.Remove(id, n);
            inventory.Add(rottenItem, n);
            var d = ItemDatabase.Get(id);
            rotted.Add(d != null ? d.name : id);
        }

        foreach (var key in new List<string>(groundLeft.Keys))
        {
            int cell = CellOf(key);
            float f = ground.HasHouse(cell) ? 1f / houseSlowdown : 1f;
            float st = ground.StorageAt(cell);
            if (st > 1f) f /= st;   // podval
            groundLeft[key] -= days * f;
            if (groundLeft[key] > 0f) continue;
            groundLeft.Remove(key);
            ground.ReplaceOnGround(cell, IdOf(key), rottenItem);
        }

        invSnap = InvCounts();
        groundSnap = GroundCounts();
        if (rotted.Count > 0) travel.SetMessage(travel.Message + "\nAynidi: " + string.Join(", ", rotted));
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in invLeft) parts.Add("i|" + kv.Key + "|" + kv.Value.ToString(CultureInfo.InvariantCulture));
        foreach (var kv in groundLeft) parts.Add("g|" + kv.Key + "|" + kv.Value.ToString(CultureInfo.InvariantCulture));
        return string.Join("~", parts);
    }

    public void LoadSave(string s)
    {
        invLeft.Clear();
        groundLeft.Clear();
        if (!string.IsNullOrEmpty(s))
        {
            foreach (var e in s.Split('~'))
            {
                string[] f = e.Split('|');
                float v;
                if (f.Length < 3 || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (f[0] == "i") invLeft[f[1]] = v;
                else if (f[0] == "g") groundLeft[f[1]] = v;
            }
        }
        invSnap = InvCounts();
        groundSnap = GroundCounts();
        // saqlashda muddati yozilmagan tez buziladigan narsalar to'liq muddat bilan boshlaydi
        foreach (var kv in invSnap)
        {
            float life = LifeOf(ItemDatabase.Get(kv.Key));
            if (life > 0f && !invLeft.ContainsKey(kv.Key)) invLeft[kv.Key] = life;
        }
        foreach (var kv in groundSnap)
        {
            var d = ItemDatabase.Get(IdOf(kv.Key));
            float life = LifeOf(d);
            if (life > 0f && !IsCorpse(d) && !groundLeft.ContainsKey(kv.Key)) groundLeft[kv.Key] = life;
        }
    }
}