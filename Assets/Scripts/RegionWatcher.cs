using UnityEngine;

public class RegionWatcher : MonoBehaviour
{
    public TravelController travel;
    RegionDef last;
    bool first = true;

    void Update()
    {
        if (travel == null) return;
        var r = travel.CurrentRegion;
        if (first || r != last)
        {
            if (r != null && !first) travel.SetMessage("Siz " + r.name + " hududiga kirdingiz");
            last = r;
            first = false;
        }
    }
}