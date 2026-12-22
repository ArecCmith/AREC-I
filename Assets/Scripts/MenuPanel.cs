using UnityEngine;
using UnityEngine.UI;

// O'yin ichidagi menyu: bosh menyudagi tik oyna uslubida (Resources/Menu/menu_panel, 496x842)
public class MenuPanel : MonoBehaviour
{
    public SaveSystem saveSystem;

    GameObject root;
    Text noteText;

    void Start()
    {
        if (saveSystem == null)
        {
            Debug.LogError("MenuPanel: Save System ulanmagan");
            enabled = false;
            return;
        }

        var canvas = UiKit.MakeCanvas("MenuUI", 21);
        PlateUi.Scale(canvas);
        var back = UiKit.NewImage("Backdrop", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        root = back.gameObject;

        var sp = PlateUi.Picture("menu_panel");
        var panel = UiKit.NewImage("MenuPanel", back.transform, sp != null ? Color.white : UiKit.PanelColor, sp);
        UiKit.PlaceFixed(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(612f, 1040f));

        var title = UiKit.NewText("Title", panel.transform, 54, TextAnchor.MiddleCenter);
        PlateUi.Area(title.rectTransform, 90, 72, 316, 57, 496, 842);
        title.text = "Menyu";
        title.color = PlateUi.Ink;
        title.fontStyle = FontStyle.Bold;

        string[] labels = { "Davom etish", "Saqlash", "Sozlamalar", "Bosh menyu" };
        UnityEngine.Events.UnityAction[] actions =
        {
            () => saveSystem.ToggleMenu(),
            () => saveSystem.Save(true),
            () => SettingsWindow.Open(null),
            () => saveSystem.GoToMenu()
        };
        for (int i = 0; i < labels.Length; i++)
        {
            var b = PlateUi.Button(panel.transform, labels[i], actions[i], 44);
            PlateUi.Area(b.rectTransform, 80, 176 + i * 122, 336, 102, 496, 842);
        }

        noteText = UiKit.NewText("Note", panel.transform, 32, TextAnchor.MiddleCenter);
        PlateUi.Area(noteText.rectTransform, 85, 672, 326, 80, 496, 842);
        noteText.color = PlateUi.Accent;

        root.SetActive(false);
    }

    void Update()
    {
        if (root == null) return;
        bool open = saveSystem.MenuOpen;
        if (root.activeSelf != open) root.SetActive(open);
        if (open) noteText.text = saveSystem.Note;
    }
}
