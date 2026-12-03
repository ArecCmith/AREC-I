using System.Collections.Generic;

// Ochilgan qobiliyatlar ta'sirlarining yig'indisi (ProfilePanel to'ldiradi, boshqa tizimlar o'qiydi)
public static class AbilityBonus
{
    static readonly Dictionary<string, float> sums = new Dictionary<string, float>();

    public static void Clear() { sums.Clear(); }

    public static void Add(string effect, float v)
    {
        float o;
        sums.TryGetValue(effect, out o);
        sums[effect] = o + v;
    }

    public static float Get(string effect)
    {
        float v;
        return sums.TryGetValue(effect, out v) ? v : 0f;
    }
}