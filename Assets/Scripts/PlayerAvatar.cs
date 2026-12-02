using UnityEngine;

// O'yinchi qiyofasi: xaritada odam (kiyimiga qarab), dunyo xaritasida esa qizil nuqta
public class PlayerAvatar : MonoBehaviour
{
    public TravelController travel;
    public Inventory inventory;
    public WorldMapSystem worldMap;
    public Camera cam;

    [Range(0.03f, 0.3f)] public float screenHeight = 0.11f;   // ekran balandligining qancha qismi
    public float bobSpeed = 9f;      // yurganda tebranish tezligi
    public float bobAmount = 0.06f;  // tebranish balandligi

    // kiyilgan kiyimga mos rasm: player_<kiyim>.png, bo'lmasa player_base.png
    public static Sprite SpriteFor(Inventory inv)
    {
        string armor = inv != null ? inv.ArmorId : null;
        Sprite s = null;
        if (!string.IsNullOrEmpty(armor)) s = IconDatabase.Load("Icons/player_" + armor);
        return s != null ? s : IconDatabase.Load("Icons/player_base");
    }

    Transform marker;
    SpriteRenderer dot, body;
    float lastX, walkT;
    bool faceLeft;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        var go = new GameObject("PlayerAvatar");
        body = go.AddComponent<SpriteRenderer>();
        body.sortingOrder = 12;
    }

    void LateUpdate()
    {
        if (travel == null || body == null || cam == null) return;
        if (marker == null)
        {
            var m = GameObject.Find("PlayerMarker");
            if (m == null) return;
            marker = m.transform;
            dot = m.GetComponent<SpriteRenderer>();
            lastX = marker.position.x;
        }

        var sp = SpriteFor(inventory);
        bool world = worldMap != null && worldMap.IsOpen;
        bool show = sp != null && !world;
        if (dot != null) dot.enabled = !show;
        body.enabled = show;
        if (!show) return;

        body.sprite = sp;
        float h = cam.orthographicSize * 2f * screenHeight;
        body.transform.localScale = Vector3.one * (h / Mathf.Max(sp.bounds.size.y, 1e-4f));

        // yo'nalish: rasmlar o'ngga qaragan, chapga yursa ko'zgudek aylanadi
        float dx = marker.position.x - lastX;
        lastX = marker.position.x;
        if (Mathf.Abs(dx) > h * 0.0005f) faceLeft = dx < 0f;
        body.flipX = faceLeft;

        // yurganda tebranish
        float bob = 0f, tilt = 0f;
        if (travel.IsMoving)
        {
            walkT += Time.deltaTime * bobSpeed;
            bob = Mathf.Abs(Mathf.Sin(walkT)) * h * bobAmount;
            tilt = Mathf.Sin(walkT) * 3f;
        }
        else walkT = 0f;

        // oyog'i belgi turgan nuqtada
        body.transform.position = new Vector3(marker.position.x, marker.position.y + h * 0.45f + bob, -1.05f);
        body.transform.rotation = Quaternion.Euler(0f, 0f, faceLeft ? -tilt : tilt);
    }
}