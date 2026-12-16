using System.Collections.Generic;

// Ochilgan qobiliyatlar ta'sirlarining yig'indisi (ProfilePanel to'ldiradi, boshqa tizimlar o'qiydi).
// Foizli ta'sirlar (zarar, tezlik, go'sht...) bir-birining ustiga ko'paytirilib qo'shiladi:
// +10% va +30% = 1.1 * 1.3 = +43%. Qolganlari (kg, energiya, ochko, katak) oddiy qo'shiladi.
public static class AbilityBonus
{
    static readonly Dictionary<string, float> sums = new Dictionary<string, float>();

    public static bool IsPercent(string e)
    {
        return e.StartsWith("dmg_") || e.StartsWith("ammo_mul_") ||
               e == "travel_speed" || e == "vehicle_speed" || e == "meat_bonus" ||
               e == "woodcut" || e == "search_loot" || e == "vehicle_carry" || e == "fish";
    }

    public static void Clear() { sums.Clear(); }

    public static void Add(string effect, float v)
    {
        float o;
        sums.TryGetValue(effect, out o);
        sums[effect] = IsPercent(effect) ? ((1f + o / 100f) * (1f + v / 100f) - 1f) * 100f : o + v;
    }

    public static float Get(string effect)
    {
        float v;
        return sums.TryGetValue(effect, out v) ? v : 0f;
    }
}
