using System.Collections.Generic;
using UnityEngine;

// Nishonga olingan raqib ustidagi foiz va yo'lda turgan to'siqlarning qizarishi.
public class AimMark
{
    static readonly Color Red = new Color(1f, 0.42f, 0.36f, 1f);
    readonly List<TextMesh> meshes = new List<TextMesh>();
    readonly List<KeyValuePair<SpriteRenderer, Color>> tinted = new List<KeyValuePair<SpriteRenderer, Color>>();
    GameObject go;

    public void Show(Transform root, Vector3 at, float cell, int percent, IEnumerable<SpriteRenderer> covers)
    {
        Hide();
        if (root == null) return;
        foreach (var s in covers)
        {
            if (s == null) continue;
            tinted.Add(new KeyValuePair<SpriteRenderer, Color>(s, s.color));
            s.color = Red;
        }
        if (percent < 0) return;
        if (go == null) Build(root, cell);
        go.transform.position = new Vector3(at.x, at.y + 0.72f * cell, 0f);
        var col = percent >= 70 ? new Color(0.6f, 1f, 0.45f) : percent >= 40 ? new Color(1f, 0.88f, 0.3f) : new Color(1f, 0.45f, 0.35f);
        for (int i = 0; i < meshes.Count; i++)
        {
            meshes[i].text = percent + "%";
            meshes[i].color = i < 4 ? new Color(0f, 0f, 0f, 0.9f) : col;
        }
        go.SetActive(true);
    }

    public void Hide()
    {
        foreach (var t in tinted) if (t.Key != null) t.Key.color = t.Value;
        tinted.Clear();
        if (go != null) go.SetActive(false);
    }

    void Build(Transform root, float cell)
    {
        meshes.Clear();
        go = new GameObject("aimPercent");
        go.transform.SetParent(root, false);
        Vector2[] offs = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1), Vector2.zero };
        for (int i = 0; i < offs.Length; i++)
        {
            var child = new GameObject(i < 4 ? "shadow" : "text");
            child.transform.SetParent(go.transform, false);
            child.transform.localPosition = (Vector3)(offs[i] * cell * 0.022f);
            var tm = child.AddComponent<TextMesh>();
            tm.font = UiKit.Font;
            tm.fontSize = 64;
            tm.characterSize = cell * 0.065f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            var mr = child.GetComponent<MeshRenderer>();
            mr.sharedMaterial = UiKit.Font.material;
            mr.sortingOrder = i < 4 ? 58 : 59;
            meshes.Add(tm);
        }
    }

    // "yana bosing" degan eslatma har jangda emas, faqat dastlabki bir necha marta chiqadi
    static int hints;
    public static bool Hint { get { return hints++ < 4; } }
}
