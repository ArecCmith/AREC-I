using UnityEngine;
using UnityEngine.UI;

public class RestSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public EncounterSystem encounters;

    public int maxHours = 12;
    public int autoRestHours = 8;

    // Uylar qo'shilganda ulanadi: shu katakda uy bormi
    public System.Func<int, bool> HouseAt;

    bool open;
    GameObject root;
    Slider slider;
    Text hoursText, previewText;

    public void Open()
    {
        if (travel == null || stats == null || stats.IsDead || travel.locked || travel.IsMoving) return;
        open = true;
    }

    public void Close() { open = false; }

    void Start()
    {
        BuildUi();
        root.SetActive(false);
    }

    bool InHouse()
    {
        return HouseAt != null && travel != null && HouseAt(travel.PlayerCell);
    }

    public void DoRest(int hours, bool forced)
    {
        if (travel == null || stats == null || stats.IsDead || travel.locked || travel.IsMoving) return;
        bool house = InHouse();
        float e0 = stats.energy, h0 = stats.health, f0 = stats.food, w0 = stats.water;

        stats.resting = true;
        stats.restInHouse = house;
        if (encounters != null) encounters.suppressEncounters = true;
        travel.AddDays(hours / 24f);
        if (encounters != null) encounters.suppressEncounters = false;
        stats.resting = false;
        stats.restInHouse = false;

        string m = (forced ? "Charchadingiz. " : "") + hours + " soat dam oldingiz" + (house ? " (uyda)" : "") +
                   ": energiya +" + Mathf.RoundToInt(stats.energy - e0) +
                   ", sog'liq +" + Mathf.RoundToInt(stats.health - h0) +
                   ", ovqat -" + Mathf.RoundToInt(f0 - stats.food) +
                   ", suv -" + Mathf.RoundToInt(w0 - stats.water);
        travel.SetMessage(m);
        open = false;
    }

    void Update()
    {
        if (travel == null || stats == null || root == null) return;

        // energiya tugasa, majburiy dam olish
        if (stats.energy <= 0f && !stats.IsDead && !travel.locked && !travel.IsMoving)
            DoRest(autoRestHours, true);

        if (travel.locked || stats.IsDead) open = false;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        int hours = Mathf.RoundToInt(slider.value);
        hoursText.text = hours + " soat";
        bool house = InHouse();
        float df, dw, de, dh;
        stats.RestPreview(hours / 24f, travel.CurrentBiome, house, out df, out dw, out de, out dh);
        previewText.text = (house ? "Uyda dam olasiz" : "Ochiq joyda dam olasiz") + "\n" +
                           "Tiklanadi: energiya +" + Mathf.RoundToInt(de) + ", sog'liq +" + Mathf.RoundToInt(dh) + "\n" +
                           "Sarflanadi: ovqat -" + Mathf.RoundToInt(df) + ", suv -" + Mathf.RoundToInt(dw);
    }
    // ---------- ko'rinish ----------

    Slider MakeSlider(Transform parent)
    {
        var rt = UiKit.NewRect("Slider", parent);
        var s = rt.gameObject.AddComponent<Slider>();

        var bg = UiKit.NewImage("Bg", rt, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(bg.rectTransform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), Vector2.zero, Vector2.zero);

        var fillArea = UiKit.NewRect("FillArea", rt);
        UiKit.Place(fillArea, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), new Vector2(10f, 0f), new Vector2(-10f, 0f));
        var fill = UiKit.NewImage("Fill", fillArea, new Color(1f, 0.75f, 0.2f), null);
        UiKit.Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var handleArea = UiKit.NewRect("HandleArea", rt);
        UiKit.Place(handleArea, Vector2.zero, Vector2.one, new Vector2(24f, 0f), new Vector2(-24f, 0f));
        var handle = UiKit.NewImage("Handle", handleArea, Color.white, UiKit.Circle);
        handle.rectTransform.sizeDelta = new Vector2(56f, 0f);

        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = 1f;
        s.maxValue = Mathf.Max(1, maxHours);
        s.wholeNumbers = true;
        s.value = Mathf.Min(8, maxHours);
        return s;
    }

    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("RestUI", 21);
        var panel = UiKit.NewImage("RestPanel", canvas.transform, UiKit.PanelColor, null);
        root = panel.gameObject;
        UiKit.PlaceFixed(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 520f));

        var title = UiKit.NewText("Title", panel.transform, 42, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -80f), new Vector2(-20f, -10f));
        title.text = "Dam olish";

        hoursText = UiKit.NewText("Hours", panel.transform, 36, TextAnchor.MiddleCenter);
        UiKit.Place(hoursText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -140f), new Vector2(-20f, -85f));

        slider = MakeSlider(panel.transform);
        UiKit.Place((RectTransform)slider.transform, new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -220f), new Vector2(-60f, -150f));

        previewText = UiKit.NewText("Preview", panel.transform, 28, TextAnchor.UpperCenter);
        UiKit.Place(previewText.rectTransform, new Vector2(0f, 0f), Vector2.one, new Vector2(30f, 130f), new Vector2(-30f, -235f));

        Image ok, cancel;
        UiKit.MakeButton(panel.transform, "Dam olish", () => DoRest(Mathf.RoundToInt(slider.value), false), 34, out ok);
        UiKit.Place(ok.rectTransform, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(30f, 24f), new Vector2(-10f, 110f));
        UiKit.MakeButton(panel.transform, "Bekor qilish", () => open = false, 34, out cancel);
        UiKit.Place(cancel.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(10f, 24f), new Vector2(-30f, 110f));
    }
}