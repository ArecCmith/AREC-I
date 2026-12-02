using UnityEngine;
using UnityEngine.UI;

public class PlacePanel : MonoBehaviour
{
    public PlaceLayer placeLayer;
    public TravelController travel;
    public SurvivalStats stats;

    GameObject enterBtn, root, searchBtn, exploreBtn;
    Text title, info, status, result, exploreText, searchText;
    bool open;

    void Start()
    {
        if (placeLayer == null || travel == null)
        {
            Debug.LogError("PlacePanel: Place Layer yoki Travel ulanmagan");
            enabled = false;
            return;
        }

        var canvas = UiKit.MakeCanvas("PlaceUI", 15);

        Image eb;
        UiKit.MakeButton(canvas.transform, "Kirish", () => { open = true; result.text = ""; }, 30, out eb);
        eb.sprite = UiKit.Circle;
        UiKit.PlaceFixed(eb.rectTransform, Vector2.zero, new Vector2(110f, 420f), new Vector2(140f, 140f));
        enterBtn = eb.gameObject;

        var panel = UiKit.NewImage("PlacePanel", canvas.transform, UiKit.PanelColor, null);
        root = panel.gameObject;
        UiKit.PlaceFixed(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 720f));

        title = UiKit.NewText("Title", panel.transform, 46, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -90f), new Vector2(-20f, -10f));
        info = UiKit.NewText("Info", panel.transform, 28, TextAnchor.UpperCenter);
        UiKit.Place(info.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -215f), new Vector2(-30f, -95f));
        status = UiKit.NewText("Status", panel.transform, 30, TextAnchor.MiddleCenter);
        UiKit.Place(status.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -275f), new Vector2(-30f, -220f));

        Image sb, xb, lb;
        searchText = UiKit.MakeButton(panel.transform, "", OnSearch, 34, out sb);
        UiKit.Place(sb.rectTransform, new Vector2(0.08f, 0f), new Vector2(0.92f, 0f), new Vector2(0f, 330f), new Vector2(0f, 420f));
        searchBtn = sb.gameObject;
        exploreText = UiKit.MakeButton(panel.transform, "", OnExplore, 34, out xb);
        UiKit.Place(xb.rectTransform, new Vector2(0.08f, 0f), new Vector2(0.92f, 0f), new Vector2(0f, 225f), new Vector2(0f, 315f));
        exploreBtn = xb.gameObject;
        UiKit.MakeButton(panel.transform, "Chiqish", () => open = false, 34, out lb);
        UiKit.Place(lb.rectTransform, new Vector2(0.08f, 0f), new Vector2(0.92f, 0f), new Vector2(0f, 120f), new Vector2(0f, 210f));

        result = UiKit.NewText("Result", panel.transform, 28, TextAnchor.MiddleCenter);
        UiKit.Place(result.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(30f, 15f), new Vector2(-30f, 110f));

        root.SetActive(false);
    }

    void Update()
    {
        if (root == null) return;
        var p = placeLayer.CurrentPlace;
        bool dead = stats != null && stats.IsDead;
        bool busy = travel.locked || travel.IsMoving || dead;
        if (p == null || busy) open = false;

        bool showEnter = p != null && p.type != "city" && !busy && !open;
        if (enterBtn.activeSelf != showEnter) enterBtn.SetActive(showEnter);
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        bool isBase = p.type == "base";
        bool isPrison = p.type == "prison";
        bool cleared = placeLayer.IsCleared(p);
        bool hasGuard = p.type != "city" && !string.IsNullOrEmpty(p.guard);

        title.text = p.name;
        if (isBase)
        {
            var f = FactionDatabase.Get(p.faction);
            info.text = f != null ? "Fraksiya: " + f.name + "\n" + f.description : "Fraksiya bazasi";
        }
        else
        {
            string typeName = isPrison ? "Qamoqxona"
                            : p.type == "landmark" ? "Shahar, diqqatga sazovor joy bor" : "Shahar";
            info.text = typeName + (string.IsNullOrEmpty(p.landmark) ? "" : "\n" + p.landmark.Replace(";", ", "));
        }

        string st = "";
        if (!isBase && !isPrison)
            st = "Qidirish imkoniyati: " + placeLayer.SearchesLeft(p) + "/" + placeLayer.MaxSearches(p);
        if (hasGuard)
        {
            string g = cleared ? (isBase ? "Holati: egallangan" : "Holati: tozalangan") : "Holati: qo'riqlanmoqda";
            st += (st.Length > 0 ? "     " : "") + g;
        }
        if (isBase && cleared)
        {
            float wait = placeLayer.SupplyReadyIn(p);
            st += "     " + (wait <= 0f ? "Ombor tayyor" : "Ombor: " + wait.ToString("0.0") + " kundan keyin");
        }
        status.text = st;

        bool showSearch = (!isBase && !isPrison) || (isBase && cleared);
        searchBtn.SetActive(showSearch);
        searchText.text = isBase ? "Ombordan olish" : "Qidirish (" + placeLayer.citySearchDays + " kun)";

        exploreBtn.SetActive(hasGuard && !cleared);
        exploreText.text = isPrison ? "Qamoqxonaga hujum qilish"
                         : isBase ? "Bazaga hujum qilish"
                         : "Diqqatga sazovor joyni o'rganish";
    }

    void OnSearch()
    {
        var p = placeLayer.CurrentPlace;
        result.text = p != null && p.type == "base" ? placeLayer.CollectSupply() : placeLayer.SearchPlace();
    }

    void OnExplore() { result.text = placeLayer.Explore(); }
}