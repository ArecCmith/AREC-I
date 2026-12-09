using System.Collections.Generic;
using System.IO;
using UnityEngine;

// ===== Shaharlar tizimi: ma'lumot qismi =====
// city_world.bytes ni o'qiydi (uni muharrirda CityBaker bir marta yasaydi).
// Hech narsa chizmaydi va boshqa tizimlarga bog'liq emas.

public class CityInfo
{
    public int index;
    public string id, name, country;
    public float lat, lon;      // suvdan surilgandan keyingi markaz
    public int size;            // 0 qishloq, 1 shaharcha, 2 shahar, 3 yirik shahar
    public bool curated;        // places.csv dagi shahar
    public float radiusKm;
    public int cell;            // 1x1 darajali katak (TravelController bilan bir xil)
    public int offset;          // rejaning fayldagi joyi
}

public class CityRoad
{
    public Vector2 a, b;        // shahar markaziga nisbatan, radius = 1
    public bool main;           // keng asosiy ko'cha
}

public class CityPlot
{
    public int key;             // shahar ichidagi raqami (xotira uchun)
    public Vector2 pos;         // markazi (radius = 1)
    public Vector2 half;        // yarim eni va bo'yi
    public float angle;         // gradus
    public int cls;             // 0 mayda, 1 o'rta, 2 yirik (majmua)
    public string type;         // "b:house" (bino) yoki "c:military" (majmua)
}

public class CityCar
{
    public int key;
    public Vector2 pos;
    public float angle;
    public string model;        // item id: car_sedan ...
}

public class CityLayout
{
    public readonly List<CityRoad> roads = new List<CityRoad>();
    public readonly List<CityPlot> plots = new List<CityPlot>();
    public readonly List<CityCar> cars = new List<CityCar>();
}

public static class CityData
{
    public const string Magic = "CWB2";
    public const string ResPath = "Data/city_world";
    public const float Q = 30000f;          // koordinatalarni short ga siqish
    public const float MainRoadW = 0.05f;   // asosiy ko'cha eni (radiusga nisbatan)
    public const float StreetW = 0.03f;     // oddiy ko'cha eni
    public const float MainRoadKm = 0.60f;  // katta ko'cha eni, km (hamma shaharda bir xil)
    public const float StreetKm = 0.42f;    // shoxcha ko'cha eni, km
    public const float CarKm = 1.1f;       // mashina uzunligi, km
    public const int CarKeyBase = 100000;

    static List<CityInfo> all;
    static readonly Dictionary<string, CityInfo> byId = new Dictionary<string, CityInfo>();
    static readonly Dictionary<int, List<CityInfo>> byCell = new Dictionary<int, List<CityInfo>>();
    static readonly List<CityInfo> empty = new List<CityInfo>();
    static string[] table;
    static byte[] data;
    static int layoutBase;

    public static bool Ready { get { Load(); return all.Count > 0; } }
    public static IReadOnlyList<CityInfo> All { get { Load(); return all; } }

    public static CityInfo Get(string id)
    {
        Load();
        CityInfo c;
        return id != null && byId.TryGetValue(id, out c) ? c : null;
    }

    public static List<CityInfo> InCell(int cell)
    {
        Load();
        List<CityInfo> l;
        return byCell.TryGetValue(cell, out l) ? l : empty;
    }

    public static void Reload()
    {
        all = null;
        byId.Clear();
        byCell.Clear();
        data = null;
        table = null;
        Load();
    }

    public static void Load()
    {
        if (all != null) return;
        all = new List<CityInfo>();
        var ta = Resources.Load<TextAsset>(ResPath);
        if (ta == null)
        {
            Debug.LogWarning("city_world.bytes topilmadi: Tools → Shaharlar → Sepish oynasi → Hammasini sepish");
            return;
        }
        data = ta.bytes;
        Resources.UnloadAsset(ta);   // xotirada faqat bitta nusxa qolsin
        using (var r = new BinaryReader(new MemoryStream(data)))
        {
            if (new string(r.ReadChars(4)) != Magic)
            {
                Debug.LogError("city_world.bytes eski yoki buzilgan: shaharlarni qayta sepish kerak");
                data = null;
                return;
            }
            int tc = r.ReadInt32();
            table = new string[tc];
            for (int i = 0; i < tc; i++) table[i] = r.ReadString();

            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var c = new CityInfo { index = i };
                c.id = r.ReadString();
                c.name = r.ReadString();
                c.country = r.ReadString();
                c.lat = r.ReadSingle();
                c.lon = r.ReadSingle();
                c.size = r.ReadByte();
                c.curated = r.ReadByte() != 0;
                c.radiusKm = r.ReadSingle();
                c.offset = r.ReadInt32();
                int cx = Mathf.Clamp(Mathf.FloorToInt(c.lon + 180f), 0, 359);
                int cy = Mathf.Clamp(Mathf.FloorToInt(c.lat + 90f), 0, 179);
                c.cell = cy * 360 + cx;
                all.Add(c);
                byId[c.id] = c;
                List<CityInfo> l;
                if (!byCell.TryGetValue(c.cell, out l)) byCell[c.cell] = l = new List<CityInfo>();
                l.Add(c);
            }
            layoutBase = (int)r.BaseStream.Position;
        }
        Debug.Log("Shaharlar ma'lumoti yuklandi: " + all.Count);
    }

    static Vector2 V(BinaryReader r)
    {
        float x = r.ReadInt16() / Q;
        float y = r.ReadInt16() / Q;
        return new Vector2(x, y);
    }

    static string T(int i) { return table != null && i >= 0 && i < table.Length ? table[i] : ""; }

    // bitta shaharning rejasi: yo'llar, uchastkalar, mashinalar
    public static CityLayout ReadLayout(CityInfo c)
    {
        Load();
        if (c == null || data == null) return null;
        var L = new CityLayout();
        using (var r = new BinaryReader(new MemoryStream(data)))
        {
            r.BaseStream.Position = layoutBase + c.offset;
            float angle = r.ReadByte() * 360f / 256f;   // butun shahar burchagi

            int nr = r.ReadUInt16();
            for (int i = 0; i < nr; i++)
            {
                var rd = new CityRoad();
                rd.a = V(r);
                rd.b = V(r);
                rd.main = r.ReadByte() != 0;
                L.roads.Add(rd);
            }

            int np = r.ReadUInt16();
            for (int i = 0; i < np; i++)
            {
                var p = new CityPlot { key = i, angle = angle };
                p.pos = V(r);
                float hx = r.ReadByte() * 0.5f / 255f;
                float hy = r.ReadByte() * 0.5f / 255f;
                p.half = new Vector2(hx, hy);
                p.cls = r.ReadByte();
                p.type = T(r.ReadByte());
                L.plots.Add(p);
            }

            int nc = r.ReadUInt16();
            for (int i = 0; i < nc; i++)
            {
                var car = new CityCar { key = CarKeyBase + i };
                car.pos = V(r);
                car.angle = r.ReadByte() * 360f / 256f;
                car.model = T(r.ReadByte());
                L.cars.Add(car);
            }
        }
        return L;
    }
}