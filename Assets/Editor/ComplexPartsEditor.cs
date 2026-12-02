using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools → Complex Parts Editor
// Majmua rasmida har bir qism atrofiga nuqtalar bilan shakl chiziladi va complex_parts.csv ga yoziladi
// Chap tugma: nuqta qo'shish. O'ng tugma: oxirgi nuqtani o'chirish. Birinchi nuqtani bosish: shaklni yopish.
public class ComplexPartsEditor : EditorWindow
{
    const string CsvPath = "Assets/Resources/Data/complex_parts.csv";

    readonly List<string[]> rows = new List<string[]>();
    readonly Dictionary<string, int> col = new Dictionary<string, int>();
    readonly List<Vector2> editing = new List<Vector2>();   // chizilayotgan shakl (0..1, y yuqoridan)
    string header;
    string[] complexIds = new string[0];
    int complexIndex;
    int selectedRow = -1;
    Texture2D tex;
    Rect imgRect;
    bool dirty;
    Vector2 scroll;

    [MenuItem("Tools/Complex Parts Editor")]
    static void Open() { GetWindow<ComplexPartsEditor>("Majmua qismlari"); }

    void OnEnable() { Load(); }

    void Load()
    {
        rows.Clear();
        col.Clear();
        editing.Clear();
        if (!File.Exists(CsvPath)) { complexIds = new string[0]; return; }
        var lines = File.ReadAllLines(CsvPath);
        header = lines[0].TrimStart('\uFEFF').Trim();
        var h = header.Split(',');
        for (int i = 0; i < h.Length; i++) col[h[i].Trim()] = i;
        if (!col.ContainsKey("poly")) { Debug.LogError("complex_parts.csv da 'poly' ustuni yo'q"); complexIds = new string[0]; return; }
        var ids = new List<string>();
        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].TrimEnd('\r');
            if (line.Trim().Length == 0) continue;
            var c = line.Split(',');
            if (c.Length < h.Length)
            {
                var pad = new string[h.Length];
                for (int k = 0; k < h.Length; k++) pad[k] = k < c.Length ? c[k] : "";
                c = pad;
            }
            rows.Add(c);
            string cid = c[col["complex"]].Trim();
            if (!ids.Contains(cid)) ids.Add(cid);
        }
        complexIds = ids.ToArray();
        complexIndex = Mathf.Clamp(complexIndex, 0, Mathf.Max(0, complexIds.Length - 1));
        LoadTex();
        dirty = false;
    }

    void LoadTex()
    {
        selectedRow = -1;
        editing.Clear();
        tex = complexIds.Length > 0
            ? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Icons/cmp_" + complexIds[complexIndex] + ".png")
            : null;
    }

    void Save()
    {
        var sb = new StringBuilder(header + "\n");
        foreach (var r in rows) sb.Append(string.Join(",", r)).Append('\n');
        File.WriteAllText(CsvPath, sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(CsvPath);
        dirty = false;
        ShowNotification(new GUIContent("Saqlandi"));
    }

    static List<Vector2> ParsePoly(string s)
    {
        var res = new List<Vector2>();
        if (string.IsNullOrEmpty(s)) return res;
        foreach (var p in s.Split(';'))
        {
            var xy = p.Split(':');
            float x, y;
            if (xy.Length == 2 &&
                float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
                float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                res.Add(new Vector2(x, y));
        }
        return res;
    }

    static string PolyString(List<Vector2> pts)
    {
        var parts = new List<string>();
        foreach (var p in pts)
            parts.Add(p.x.ToString("0.####", CultureInfo.InvariantCulture) + ":" + p.y.ToString("0.####", CultureInfo.InvariantCulture));
        return string.Join(";", parts);
    }

    Vector2 ToScreen(Vector2 n) { return new Vector2(imgRect.x + n.x * imgRect.width, imgRect.y + n.y * imgRect.height); }
    Vector2 ToNorm(Vector2 s) { return new Vector2(Mathf.Clamp01((s.x - imgRect.x) / imgRect.width), Mathf.Clamp01((s.y - imgRect.y) / imgRect.height)); }

    void DrawPoly(List<Vector2> pts, Color c, bool closed)
    {
        if (pts.Count == 0) return;
        Handles.color = c;
        var sp = new Vector3[closed ? pts.Count + 1 : pts.Count];
        for (int i = 0; i < pts.Count; i++) sp[i] = ToScreen(pts[i]);
        if (closed) sp[pts.Count] = sp[0];
        Handles.DrawAAPolyLine(3f, sp);
        foreach (var p in pts)
        {
            var s = ToScreen(p);
            EditorGUI.DrawRect(new Rect(s.x - 3f, s.y - 3f, 6f, 6f), c);
        }
    }

    void ClosePoly()
    {
        if (selectedRow < 0 || editing.Count < 3) return;
        rows[selectedRow][col["poly"]] = PolyString(editing);
        editing.Clear();
        dirty = true;
    }

    void OnGUI()
    {
        if (complexIds.Length == 0)
        {
            EditorGUILayout.HelpBox("complex_parts.csv topilmadi yoki 'poly' ustuni yo'q: " + CsvPath, MessageType.Warning);
            if (GUILayout.Button("Qayta yuklash")) Load();
            return;
        }

        EditorGUILayout.BeginHorizontal();

        // chap panel
        EditorGUILayout.BeginVertical(GUILayout.Width(280));
        int ni = EditorGUILayout.Popup("Majmua", complexIndex, complexIds);
        if (ni != complexIndex) { complexIndex = ni; LoadTex(); }
        if (tex == null)
            EditorGUILayout.HelpBox("Rasm topilmadi: Assets/Resources/Icons/cmp_" + complexIds[complexIndex] + ".png", MessageType.Warning);
        EditorGUILayout.LabelField(
            "1) Ro'yxatdan qismni tanlang.\n" +
            "2) Rasmda bino burchaklarini birma-bir bosing (chap tugma).\n" +
            "   O'ng tugma: oxirgi nuqtani o'chirish.\n" +
            "3) Birinchi nuqtani bosing yoki «Shaklni yopish».\n" +
            "4) Hammasi tayyor bo'lgach, «Saqlash».", EditorStyles.wordWrappedLabel);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        string cur = complexIds[complexIndex];
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i][col["complex"]].Trim() != cur) continue;
            bool has = ParsePoly(rows[i][col["poly"]]).Count >= 3;
            string label = (i == selectedRow ? "▶ " : "   ") + rows[i][col["name"]] + (has ? "   ✓" : "   (belgilanmagan)");
            var st = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft };
            if (GUILayout.Button(label, st)) { selectedRow = i; editing.Clear(); }
        }
        EditorGUILayout.EndScrollView();

        GUILayout.Space(8);
        GUI.enabled = editing.Count >= 3;
        if (GUILayout.Button("Shaklni yopish", GUILayout.Height(26))) ClosePoly();
        GUI.enabled = selectedRow >= 0;
        if (GUILayout.Button("Tanlangan qismni tozalash"))
        {
            rows[selectedRow][col["poly"]] = "";
            editing.Clear();
            dirty = true;
        }
        GUI.enabled = true;
        GUI.backgroundColor = dirty ? new Color(1f, 0.8f, 0.4f) : Color.white;
        if (GUILayout.Button(dirty ? "Saqlash (o'zgarishlar bor)" : "Saqlash", GUILayout.Height(34))) Save();
        GUI.backgroundColor = Color.white;
        if (GUILayout.Button("Fayldan qayta yuklash")) Load();
        EditorGUILayout.EndVertical();

        // rasm
        Rect area = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        EditorGUILayout.EndHorizontal();
        if (tex == null) return;

        float s = Mathf.Min(area.width / tex.width, area.height / tex.height);
        imgRect = new Rect(area.x, area.y, tex.width * s, tex.height * s);
        EditorGUI.DrawRect(imgRect, new Color(0.18f, 0.18f, 0.18f));
        GUI.DrawTexture(imgRect, tex, ScaleMode.StretchToFill, true);

        // tayyor shakllar
        var lbl = new GUIStyle(EditorStyles.boldLabel);
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i][col["complex"]].Trim() != cur) continue;
            var pts = ParsePoly(rows[i][col["poly"]]);
            if (pts.Count < 3) continue;
            Color c = i == selectedRow ? Color.yellow : new Color(0.5f, 1f, 0.4f);
            DrawPoly(pts, c, true);
            Vector2 center = Vector2.zero;
            foreach (var p in pts) center += p;
            center /= pts.Count;
            var cs = ToScreen(center);
            lbl.normal.textColor = c;
            GUI.Label(new Rect(cs.x - 60f, cs.y - 9f, 160f, 18f), rows[i][col["name"]], lbl);
        }

        // chizilayotgan shakl
        DrawPoly(editing, Color.cyan, false);

        Event e = Event.current;
        if (selectedRow >= 0 && e.type == EventType.MouseDown && imgRect.Contains(e.mousePosition))
        {
            if (e.button == 0)
            {
                // birinchi nuqtaga yaqin bosilsa: shaklni yopish
                if (editing.Count >= 3 && (ToScreen(editing[0]) - e.mousePosition).magnitude < 10f) ClosePoly();
                else editing.Add(ToNorm(e.mousePosition));
                e.Use();
                Repaint();
            }
            else if (e.button == 1 && editing.Count > 0)
            {
                editing.RemoveAt(editing.Count - 1);
                e.Use();
                Repaint();
            }
        }
    }
}