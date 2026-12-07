using System.Collections.Generic;

// ===== Davlat raqamlari albomi (shaharlardan alohida) =====
public class PlateAlbum
{
    readonly HashSet<string> plates = new HashSet<string>();
    public float healthPerPlate = 2f;

    public static string PlateId(string country) { return "plate_" + country; }
    public bool Has(string id) { return plates.Contains(id); }
    public int Count { get { return plates.Count; } }

    public string Put(string itemId, Inventory inventory, ProgressionSystem prog)
    {
        var d = ItemDatabase.Get(itemId);
        if (d == null || inventory == null || !inventory.Has(itemId)) return "";
        if (plates.Contains(itemId)) return "Bu davlat raqami albomda bor. Ortiqchasini maydalab temir olishingiz mumkin";
        inventory.Remove(itemId, 1);
        plates.Add(itemId);
        Apply(prog);
        return d.name + " albomga qo'yildi! Maksimal sog'liq +" + healthPerPlate;
    }

    public void Apply(ProgressionSystem prog)
    {
        if (prog != null) prog.bonusHealthPlates = healthPerPlate * plates.Count;
    }

    public static List<string> Countries()
    {
        var res = new List<string>();
        foreach (var p in PlaceDatabase.All)
            if (!string.IsNullOrEmpty(p.country) && !res.Contains(p.country)) res.Add(p.country);
        return res;
    }

    public string Save() { return string.Join(",", plates); }

    public void Load(string s, ProgressionSystem prog)
    {
        plates.Clear();
        if (!string.IsNullOrEmpty(s))
            foreach (var id in s.Split(','))
                if (id.Length > 0) plates.Add(id);
        Apply(prog);
    }
}