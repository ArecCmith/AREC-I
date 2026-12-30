using System;
using System.Collections.Generic;
using System.Globalization;

// Tabiatdagi joylar qidirilaversa bo'shab qoladi. Faqat qidiruv va ov oynasi foydalanadi, boshqa tizimlarga ta'sir qilmaydi.
// Joy: birinchi qidirilgan nuqta atrofidagi 10x10 km kvadrat. 5 xil kunda qidirilsa, narsalari tugaydi;
// 5 xil kunda ov qilinib raqib o'ldirilsa, hayvonlari tugaydi. O'tkazib yuborilgan kunlar hisobga kirmaydi.
public class WildMemory
{
    public const float SideKm = 10f;
    public const int DaysToEmpty = 5;
    public const int RestoreDays = 30;      // oxirgi qidiruvdan shuncha kun o'tsa, joy yana to'ladi
    public const char Items = 's', Animals = 'h';

    class Spot { public char kind; public float x, y; public int count, last; }     // markazi km da, kunlar soni va oxirgi kun

    readonly List<Spot> spots = new List<Spot>();
    public int rareDay = -1;                // kutilmagan topilma oxirgi marta qaysi kuni topildi

    static bool Inside(Spot s, float x, float y) { return Math.Abs(s.x - x) <= SideKm * 0.5f && Math.Abs(s.y - y) <= SideKm * 0.5f; }

    // beshinchi kun oxirigacha qidirsa bo'ladi, ertasidan bo'sh
    static bool Done(Spot s, int day) { return s.count >= DaysToEmpty && day > s.last && day - s.last <= RestoreDays; }

    public bool Empty(char kind, float x, float y, int day)
    {
        foreach (var s in spots) if (s.kind == kind && Inside(s, x, y) && Done(s, day)) return true;
        return false;
    }

    // shu kuni qidirildi yoki raqib o'ldirildi (bir kunda bir marta sanaladi)
    public void Add(char kind, float x, float y, int day)
    {
        spots.RemoveAll(s => day - s.last > RestoreDays);
        Spot best = null;
        float bd = float.MaxValue;
        foreach (var s in spots)
        {
            if (s.kind != kind || !Inside(s, x, y) || Done(s, day)) continue;
            float d = Math.Max(Math.Abs(s.x - x), Math.Abs(s.y - y));
            if (d < bd) { bd = d; best = s; }
        }
        if (best == null) { spots.Add(new Spot { kind = kind, x = x, y = y, count = 1, last = day }); return; }
        if (best.last == day) return;
        best.count++;
        best.last = day;
    }

    public string Save()
    {
        var ci = CultureInfo.InvariantCulture;
        var l = new List<string>();
        if (rareDay >= 0) l.Add("r|" + rareDay);
        foreach (var s in spots) l.Add(s.kind + "|" + s.x.ToString("0.##", ci) + "|" + s.y.ToString("0.##", ci) + "|" + s.count + "|" + s.last);
        return string.Join(";", l.ToArray());
    }

    public void Load(string text)
    {
        spots.Clear();
        rareDay = -1;
        var ci = CultureInfo.InvariantCulture;
        foreach (var p in (text ?? "").Split(';'))
        {
            var f = p.Split('|');
            var s = new Spot();
            int rd;
            if (f.Length == 2 && f[0] == "r" && int.TryParse(f[1], out rd)) { rareDay = rd; continue; }
            if (f.Length < 5 || f[0].Length != 1 || (f[0][0] != Items && f[0][0] != Animals) ||
                !float.TryParse(f[1], NumberStyles.Float, ci, out s.x) || !float.TryParse(f[2], NumberStyles.Float, ci, out s.y) ||
                !int.TryParse(f[3], out s.count) || !int.TryParse(f[4], out s.last)) continue;
            s.kind = f[0][0];
            spots.Add(s);
        }
    }
}
