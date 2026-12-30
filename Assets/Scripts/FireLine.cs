using System;
using System.Collections.Generic;

// O'q yo'li: daraxt, tosh va shu kabilar o'qni to'xtatib qo'ymaydi, faqat tegish ehtimolini kamaytiradi.
// Hamma jang turlari (yakka, kuch sinashish, guruh) shu hisobdan foydalanadi. Unity ga bog'liq emas.
public static class FireLine
{
    public const double MinPass = 0.1;      // to'siq qancha ko'p bo'lmasin, kamida shuncha imkon qoladi

    // ikki katak orasidagi kataklar, otuvchidan nishonga qarab (chetdagi ikkitasi kirmaydi).
    // A dan B ga va B dan A ga yo'l bir xil: ikkala tomonning imkoni teng
    public static List<int> Between(int a, int b, int W)
    {
        var l = new List<int>();
        int from = Math.Min(a, b), to = Math.Max(a, b);
        int x = from % W, y = from / W, x1 = to % W, y1 = to / W;
        int dx = Math.Abs(x1 - x), dy = Math.Abs(y1 - y), sx = x < x1 ? 1 : -1, sy = y < y1 ? 1 : -1, err = dx - dy;
        while (x != x1 || y != y1)
        {
            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }
            if (x != x1 || y != y1) l.Add(y * W + x);
        }
        if (from != a) l.Reverse();
        return l;
    }

    // yo'ldagi to'siqlar (cover: katak -> o'qni necha foiz ushlab qoladi, 0 bo'lsa bo'sh)
    public static List<int> Covers(int a, int b, int W, int[] cover)
    {
        var l = Between(a, b, W);
        l.RemoveAll(c => cover[c] <= 0);
        return l;
    }

    // o'qning hamma to'siqdan o'tib ketish ehtimoli, 0..1
    public static double Pass(int a, int b, int W, int[] cover)
    {
        double p = 1.0;
        foreach (int c in Between(a, b, W)) p *= 1.0 - Math.Min(100, Math.Max(0, cover[c])) / 100.0;
        return Math.Max(MinPass, p);
    }

    // o'q qaysi to'siqqa tegdi: katak, o'tib ketgan bo'lsa -1. rnd: 0..1
    public static int Stop(int a, int b, int W, int[] cover, Func<double> rnd)
    {
        var l = Covers(a, b, W, cover);
        if (l.Count == 0 || rnd() < Pass(a, b, W, cover)) return -1;
        double sum = 0.0, left = 1.0;
        var part = new double[l.Count];
        for (int i = 0; i < l.Count; i++) { part[i] = left * cover[l[i]] / 100.0; left -= part[i]; sum += part[i]; }
        double r = rnd() * sum;
        for (int i = 0; i < l.Count; i++) { r -= part[i]; if (r <= 0.0) return l[i]; }
        return l[l.Count - 1];
    }
}
