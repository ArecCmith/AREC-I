using UnityEngine;
using UnityEngine.UI;

public class MenuPanel : MonoBehaviour
{
    public SaveSystem saveSystem;

    GameObject root, mainGroup, confirmGroup;
    Text noteText;
    bool confirming;

    void Start()
    {
        if (saveSystem == null)
        {
            Debug.LogError("MenuPanel: Save System ulanmagan");
            enabled = false;
            return;
        }

        var canvas = UiKit.MakeCanvas("MenuUI", 21);
        var back = UiKit.NewImage("Backdrop", canvas.transform, new Color(0f, 0f, 0f, 0.5f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        root = back.gameObject;

        var panel = UiKit.NewImage("MenuPanel", back.transform, UiKit.PanelColor, null);
        UiKit.PlaceFixed(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 660f));

        var title = UiKit.NewText("Title", panel.transform, 48, TextAnchor.MiddleCenter);
        UiKit.Place(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -100f), Vector2.zero);
        title.text = "Menyu";

        // asosiy tugmalar
        mainGroup = UiKit.NewRect("Main", panel.transform).gameObject;
        UiKit.Place((RectTransform)mainGroup.transform, Vector2.zero, Vector2.one, new Vector2(60f, 110f), new Vector2(-60f, -110f));
        string[] labels = { "Saqlash", "Yangi o'yin", "Bosh menyuga chiqish", "Yopish" };
        UnityEngine.Events.UnityAction[] actions =
        {
            () => saveSystem.Save(true),
            () => confirming = true,
            () => saveSystem.GoToMenu(),
            () => saveSystem.ToggleMenu()
        };
        for (int i = 0; i < 4; i++)
        {
            Image bg;
            UiKit.MakeButton(mainGroup.transform, labels[i], actions[i], 40, out bg);
            float top = 1f - i / 4f;
            UiKit.Place(bg.rectTransform, new Vector2(0f, top - 1f / 4f), new Vector2(1f, top),
                        new Vector2(0f, 12f), new Vector2(0f, -12f));
        }

        // tasdiqlash
        confirmGroup = UiKit.NewRect("Confirm", panel.transform).gameObject;
        UiKit.Place((RectTransform)confirmGroup.transform, Vector2.zero, Vector2.one, new Vector2(60f, 110f), new Vector2(-60f, -110f));
        var q = UiKit.NewText("Question", confirmGroup.transform, 36, TextAnchor.MiddleCenter);
        UiKit.Place(q.rectTransform, new Vector2(0f, 0.5f), Vector2.one, Vector2.zero, Vector2.zero);
        q.text = "Barcha yutuqlar o'chadi.\nYangidan boshlaysizmi?";
        Image yesBg, noBg;
        UiKit.MakeButton(confirmGroup.transform, "Ha", () => saveSystem.NewGame(), 40, out yesBg);
        UiKit.Place(yesBg.rectTransform, Vector2.zero, new Vector2(0.48f, 0.45f), Vector2.zero, Vector2.zero);
        UiKit.MakeButton(confirmGroup.transform, "Yo'q", () => confirming = false, 40, out noBg);
        UiKit.Place(noBg.rectTransform, new Vector2(0.52f, 0f), new Vector2(1f, 0.45f), Vector2.zero, Vector2.zero);

        noteText = UiKit.NewText("Note", panel.transform, 30, TextAnchor.MiddleCenter);
        UiKit.Place(noteText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(20f, 20f), new Vector2(-20f, 100f));

        root.SetActive(false);
    }

    void Update()
    {
        if (root == null) return;
        bool open = saveSystem.MenuOpen;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open)
        {
            confirming = false;
            return;
        }
        mainGroup.SetActive(!confirming);
        confirmGroup.SetActive(confirming);
        noteText.text = saveSystem.Note;
    }
}