using System.Collections.Generic;
using System.Text;

// ===== Shaharlar tizimi: xotira =====
// O'yinchining shaharlardagi o'zgarishlari: binoning ichidagi narsalar (birinchi tanlanganda belgilanadi)
// va qidirilgan binolar/mashinalar. Shaharning o'zi city_world.bytes da, bu yerda faqat o'zgarishlar.
public class CityMemory
{
    class Mem
    {
        public readonly HashSet<int> searched = new HashSet<int>();
        public readonly Dictionary<int, List<KeyValuePair<string, int>>> contents = new Dictionary<int, List<KeyValuePair<string, int>>>();
    }

    readonly Dictionary<string, Mem> data = new Dictionary<string, Mem>();
    static readonly List<int> none = new List<int>();

    Mem Get(string city, bool create)
    {
        if (city == null) return null;
        Mem m;
        if (!data.TryGetValue(city, out m) && create) data[city] = m = new Mem();
        return m;
    }

    public bool IsSearched(string city, int key)
    {
        var m = Get(city, false);
        return m != null && m.searched.Contains(key);
    }

    public void MarkSearched(string city, int key)
    {
        var m = Get(city, true);
        if (m == null) return;
        m.searched.Add(key);
        m.contents.Remove(key);   // bo'shagan binoning ro'yxati endi kerak emas
    }

    public IEnumerable<int> Searched(string city)
    {
        var m = Get(city, false);
        return m != null ? (IEnumerable<int>)m.searched : none;
    }

    public List<KeyValuePair<string, int>> GetContents(string city, int key)
    {
        var m = Get(city, false);
        List<KeyValuePair<string, int>> l;
        return m != null && m.contents.TryGetValue(key, out l) ? l : null;
    }

    public void SetContents(string city, int key, List<KeyValuePair<string, int>> list)
    {
        var m = Get(city, true);
        if (m != null) m.contents[key] = list;
    }

    public void Clear() { data.Clear(); }

    // "S:shahar:kalit,kalit;C:shahar:kalit:narsa,son,narsa,son"
    public string Save()
    {
        var sb = new StringBuilder();
        foreach (var kv in data)
        {
            if (kv.Value.searched.Count > 0)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append("S:").Append(kv.Key).Append(':');
                bool first = true;
                foreach (int k in kv.Value.searched)
                {
                    if (!first) sb.Append(',');
                    sb.Append(k);
                    first = false;
                }
            }
            foreach (var c in kv.Value.contents)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append("C:").Append(kv.Key).Append(':').Append(c.Key).Append(':');
                for (int i = 0; i < c.Value.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(c.Value[i].Key).Append(',').Append(c.Value[i].Value);
                }
            }
        }
        return sb.ToString();
    }

    public void Load(string s)
    {
        data.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var e in s.Split(';'))
        {
            var f = e.Split(':');
            if (f.Length >= 3 && f[0] == "S")
            {
                var m = Get(f[1], true);
                foreach (var k in f[2].Split(','))
                {
                    int v;
                    if (int.TryParse(k, out v)) m.searched.Add(v);
                }
            }
            else if (f.Length >= 4 && f[0] == "C")
            {
                int key;
                if (!int.TryParse(f[2], out key)) continue;
                var list = new List<KeyValuePair<string, int>>();
                var p = f[3].Split(',');
                for (int i = 0; i + 1 < p.Length; i += 2)
                {
                    int n;
                    if (p[i].Length > 0 && int.TryParse(p[i + 1], out n)) list.Add(new KeyValuePair<string, int>(p[i], n));
                }
                Get(f[1], true).contents[key] = list;
            }
        }
    }
}