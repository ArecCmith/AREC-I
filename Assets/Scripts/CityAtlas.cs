using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// ===== Shaharlar tizimi: rasmlar ro'yxati =====
// Resources/City/city_meta.bytes: har bir bino, mashina va bezakning rasmi, o'lchami, shakli.
// O'lchovlar metrda: x o'ngga, y ekran bo'yicha yuqoriga, (0,0) = binoning yerdagi markazi.
public class CityShape
{
    public int part;            // 0 = butun bino, 1.. = qism raqami
    public Vector2[] outline;   // bosiladigan va belgilanadigan shakl
    public Vector2[] fill;      // qoraytiriladigan shakl
}

public class CityArt
{
    public string key;
    public string tex, shadowTex;       // Resources/City ichidagi rasm nomi
    public Rect rect, shadowRect;       // rasm ichidagi joyi (piksel, pastdan)
    public Vector2 pivot, shadowPivot;  // yerdagi markaz (piksel, rect pastki chap burchagidan)
    public float ppu;                   // 1 metrda necha piksel
    public float x0, x1, y0, y1, ang;   // yerdagi asosi (metr) va burilishi
    public int mw, mh;                  // band joylar xaritasi: 1 piksel = 1 metr
    public int mpx, mpy;                // xaritadagi markaz (yuqoridan)
    public int[] mask;                  // band kataklar: y * mw + x
    public readonly List<CityShape> shapes = new List<CityShape>();
}

// bino yoki uning qismidan nima topiladi (Data/city_loot.csv)
public class CityLoot
{
    public string title, part;
    public float days = 0.2f;
    public readonly List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>();      // narsa, eng ko'pi (0 = odatdagi)
    public readonly List<KeyValuePair<string, int>> vehicles = new List<KeyValuePair<string, int>>();   // mashina yoki "-", vazni
}

// shaharda qaysi bino nechta bo'ladi (Data/city_mix.csv)
public class CityMix
{
    public string id;
    public bool complex, must;
    public float[] w = new float[4];
}

public static class CityAtlas
{
    const string Magic = "CTY1";
    static Dictionary<string, CityArt> art;
    static Dictionary<string, CityLoot> loot;
    static List<CityMix> mix;

    public static Dictionary<string, CityArt> Art { get { Load(); return art; } }
    public static List<CityMix> Mix { get { Load(); return mix; } }
    public static bool Ready { get { Load(); return art.Count > 0 && mix.Count > 0; } }

    public static CityLoot Loot(string id, int part)
    {
        Load();
        CityLoot l;
        return loot.TryGetValue(id + "#" + part, out l) ? l : null;
    }

    static void Load()
    {
        if (art != null) return;
        art = new Dictionary<string, CityArt>();
        loot = new Dictionary<string, CityLoot>();
        mix = new List<CityMix>();
        var ta = Resources.Load<TextAsset>("City/city_meta");
        if (ta == null) { Debug.LogError("City/city_meta.bytes topilmadi: shahar rasmlari ko'chirilmagan"); return; }
        ReadArt(ta.bytes, art);
        Resources.UnloadAsset(ta);
        ReadLoot(Text("Data/city_loot"));
        ReadMix(Text("Data/city_mix"), mix);
    }

    static string Text(string path)
    {
        var ta = Resources.Load<TextAsset>(path);
        if (ta == null) { Debug.LogError(path + ".csv topilmadi"); return ""; }
        return ta.text;
    }

    public static void ReadArt(byte[] data, Dictionary<string, CityArt> to)
    {
        using (var r = new BinaryReader(new MemoryStream(data)))
        {
            if (new string(r.ReadChars(4)) != Magic) return;
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var a = new CityArt { key = r.ReadString(), tex = r.ReadString(), shadowTex = r.ReadString() };
                a.rect = new Rect(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                a.pivot = new Vector2(r.ReadSingle(), r.ReadSingle());
                a.shadowRect = new Rect(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                a.shadowPivot = new Vector2(r.ReadSingle(), r.ReadSingle());
                a.ppu = r.ReadSingle();
                a.x0 = r.ReadSingle(); a.x1 = r.ReadSingle(); a.y0 = r.ReadSingle(); a.y1 = r.ReadSingle();
                a.ang = r.ReadSingle();
                a.mw = r.ReadUInt16(); a.mh = r.ReadUInt16(); a.mpx = r.ReadInt16(); a.mpy = r.ReadInt16();
                var bits = r.ReadBytes((a.mw * a.mh + 7) / 8);
                var cells = new List<int>();
                for (int k = 0; k < a.mw * a.mh; k++) if ((bits[k >> 3] >> (k & 7) & 1) != 0) cells.Add(k);
                a.mask = cells.ToArray();
                int ns = r.ReadByte();
                for (int k = 0; k < ns; k++)
                {
                    var s = new CityShape { part = r.ReadByte() };
                    s.outline = Pts(r);
                    s.fill = Pts(r);
                    a.shapes.Add(s);
                }
                to[a.key] = a;
            }
        }
    }

    static Vector2[] Pts(BinaryReader r)
    {
        var p = new Vector2[r.ReadUInt16()];
        for (int i = 0; i < p.Length; i++) p[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
        return p;
    }

    static float F(string s, float def)
    {
        float v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    static IEnumerable<string[]> Rows(string text)
    {
        var lines = text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            string l = lines[i].Trim();
            if (l.Length > 0 && l[0] != '#') yield return l.Split(',');
        }
    }

    static void ParseList(string s, List<KeyValuePair<string, int>> to, int def)
    {
        foreach (var part in s.Split(';'))
        {
            var kv = part.Split(':');
            string id = kv[0].Trim();
            if (id.Length == 0) continue;
            if (id != "-" && ItemDatabase.Get(id) == null) { Debug.LogWarning("city_loot.csv: bunday narsa yo'q: " + id); continue; }
            to.Add(new KeyValuePair<string, int>(id, kv.Length > 1 ? (int)F(kv[1].Trim(), def) : def));
        }
    }

    // id,no,title,part,days,loot,vehicle
    static void ReadLoot(string text)
    {
        foreach (var c in Rows(text))
        {
            if (c.Length < 6) continue;
            var l = new CityLoot { title = c[2].Trim(), part = c[3].Trim(), days = F(c[4].Trim(), 0.2f) };
            ParseList(c[5], l.items, 0);
            if (c.Length > 6) ParseList(c[6], l.vehicles, 1);
            loot[c[0].Trim() + "#" + c[1].Trim()] = l;
        }
    }

    // id,kind,must,qishloq,shaharcha,shahar,yirik
    public static void ReadMix(string text, List<CityMix> to)
    {
        foreach (var c in Rows(text))
        {
            if (c.Length < 7) continue;
            var m = new CityMix { id = c[0].Trim(), complex = c[1].Trim() == "yirik", must = c[2].Trim() == "1" };
            for (int i = 0; i < 4; i++) m.w[i] = F(c[3 + i].Trim(), 0f);
            to.Add(m);
        }
    }
}
