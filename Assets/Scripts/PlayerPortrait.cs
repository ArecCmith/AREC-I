using UnityEngine;

// Oynalar uchun qahramon rasmi: ekranga qarab turgan (player_front_<kostyum>)
public static class PlayerPortrait
{
    public static Sprite For(Inventory inv)
    {
        string id = inv != null ? inv.ArmorId : null;
        Sprite s = null;
        if (!string.IsNullOrEmpty(id)) s = IconDatabase.Load("Icons/player_front_" + id);
        if (s == null && string.IsNullOrEmpty(id)) s = IconDatabase.Load("Icons/player_front_base");
        return s != null ? s : PlayerAvatar.SpriteFor(inv);   // old rasmi bo'lmasa: xaritadagi rasm
    }
}