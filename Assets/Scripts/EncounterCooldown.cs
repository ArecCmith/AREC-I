using UnityEngine;

// Tasodifiy to'qnashuvlar orasida kamida N kun bo'lishini ta'minlaydi
public class EncounterCooldown : MonoBehaviour
{
    public TravelController travel;
    public EncounterSystem encounters;
    public GridBattle battle;

    public float minDaysBetween = 3f;

    float lastBattleDay = -999f;
    bool wasActive;

    void Update()
    {
        if (travel == null || encounters == null) return;

        bool active = battle != null && battle.Active;
        if (active && !wasActive) lastBattleDay = travel.Days;   // jang boshlandi
        wasActive = active;

        encounters.suppressEncounters = travel.Days - lastBattleDay < minDaysBetween;
    }
}