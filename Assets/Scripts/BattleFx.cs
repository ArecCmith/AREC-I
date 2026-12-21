using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Jang effektlari: o'q, otilganda olov chaqnashi, qon sachrashi, uchqun,
// granata uchishi, raketa izi va 3x3 katakli portlash.
// Hamma rasmlar kodda yasaladi, qo'shimcha fayl kerak emas.
// GridBattle jang boshida Setup() ni chaqiradi; effektlar jang ildiziga ulanadi
// va jang yopilganda o'zi bilan birga o'chadi.
public class BattleFx : MonoBehaviour
{
    public enum HitKind { Blood, Green, Dark, Spark }

    static BattleFx inst;
    static Sprite dot, soft, tracer, flash, shard;
    static Transform parent;
    static Camera cam;
    static float cell = 1f;
    static bool shaking;
    const int Order = 60;

    static BattleFx I
    {
        get
        {
            if (inst == null)
            {
                var go = new GameObject("BattleFx");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<BattleFx>();
            }
            if (dot == null) MakeSprites();
            return inst;
        }
    }

    public static void Setup(Transform root, Camera camera, float cellSize)
    {
        parent = root;
        cam = camera;
        cell = cellSize > 0f ? cellSize : 1f;
        shaking = false;
        I.enabled = true;
    }

    // ---------- kim urilganda nima sachraydi ----------

    static readonly string[] Bugs = { "ant_", "termite", "bee", "yellowjacket", "hornet", "widow", "tarantula", "spider", "scorpion" };

    public static HitKind KindOf(EnemyDef d)
    {
        if (d == null) return HitKind.Blood;
        string id = d.id ?? "";
        if (d.vehicle || d.tankArmor || id.Contains("technical") || id.Contains("btr") || id.Contains("tank")) return HitKind.Spark;
        if (d.ghost) return HitKind.Dark;
        foreach (var b in Bugs) if (id.Contains(b)) return HitKind.Green;
        return HitKind.Blood;
    }

    // ---------- o'q ----------

    // otuvchidan nishonga uchadigan o'q; rocket = true bo'lsa raketa (sekinroq, tutun izi bilan)
    public static IEnumerator Shot(Vector3 from, Vector3 to, bool rocket)
    {
        I.enabled = true;
        Vector3 dir = to - from;
        dir.z = 0f;
        float dist = dir.magnitude;
        if (dist < 0.001f) yield break;
        dir /= dist;
        float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        Vector3 muzzle = from + dir * cell * 0.38f;
        MuzzleFlash(muzzle, ang, rocket ? 1.4f : 1f);

        var b = Spawn(tracer, muzzle, cell * (rocket ? 0.75f : 0.55f),
                      rocket ? new Color(1f, 0.62f, 0.25f) : new Color(1f, 0.93f, 0.55f), Order + 2);
        b.transform.rotation = Quaternion.Euler(0f, 0f, ang);

        Vector3 end = to - dir * cell * 0.15f;
        float len = (end - muzzle).magnitude;
        float dur = Mathf.Max(0.06f, len / (cell * (rocket ? 13f : 30f)));
        float t = 0f, puff = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            if (b == null) yield break;
            b.transform.position = Vector3.Lerp(muzzle, end, Mathf.Clamp01(t / dur));
            if (rocket)
            {
                puff += Time.deltaTime;
                if (puff > 0.02f)
                {
                    puff = 0f;
                    Puff(b.transform.position - dir * cell * 0.35f, cell * 0.22f, new Color(0.65f, 0.65f, 0.65f, 0.55f), 0.55f, 1.8f, Vector3.up * cell * 0.3f);
                }
            }
            yield return null;
        }
        if (b != null) Destroy(b.gameObject);
    }

    static void MuzzleFlash(Vector3 pos, float ang, float size)
    {
        var f = Spawn(flash, pos, cell * 0.55f * size, Color.white, Order + 4);
        f.transform.rotation = Quaternion.Euler(0f, 0f, ang);
        I.StartCoroutine(Particle(f, Vector3.zero, 0f, 0.09f, 1.2f, 0f));
        Puff(pos, cell * 0.35f * size, new Color(1f, 0.85f, 0.4f, 0.8f), 0.1f, 1.5f, Vector3.zero);
        Puff(pos, cell * 0.2f * size, new Color(0.7f, 0.7f, 0.7f, 0.4f), 0.4f, 2f, Vector3.up * cell * 0.25f);
    }

    // ---------- tegish ----------

    // dir — o'q uchgan yo'nalish (sachrash shu tomonga ketadi)
    public static void Impact(Vector3 pos, Vector3 from, HitKind kind)
    {
        I.enabled = true;
        Vector3 dir = pos - from;
        dir.z = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.right;
        pos.z = 0f;

        if (kind == HitKind.Spark)
        {
            Puff(pos, cell * 0.4f, new Color(1f, 0.95f, 0.7f, 0.9f), 0.12f, 1.4f, Vector3.zero);
            for (int i = 0; i < 10; i++)
            {
                Vector3 v = (Quaternion.Euler(0f, 0f, Random.Range(-70f, 70f)) * -dir) * Random.Range(2f, 5f) * cell;
                var s = Spawn(shard, pos, cell * Random.Range(0.03f, 0.06f), new Color(1f, Random.Range(0.75f, 0.95f), 0.4f), Order + 3);
                I.StartCoroutine(Particle(s, v, cell * 8f, Random.Range(0.2f, 0.35f), 0.8f, 0f));
            }
            return;
        }

        Color c = kind == HitKind.Green ? new Color(0.55f, 0.75f, 0.15f)
                : kind == HitKind.Dark ? new Color(0.22f, 0.08f, 0.1f)
                : new Color(0.7f, 0.03f, 0.03f);
        Puff(pos, cell * 0.45f, new Color(c.r, c.g, c.b, 0.55f), 0.25f, 1.6f, dir * cell * 0.4f);
        int n = Random.Range(10, 15);
        for (int i = 0; i < n; i++)
        {
            Vector3 v = (Quaternion.Euler(0f, 0f, Random.Range(-55f, 55f)) * dir) * Random.Range(1.2f, 3.8f) * cell
                        + Vector3.up * Random.Range(0.5f, 1.8f) * cell;
            var d = Spawn(dot, pos + (Vector3)(Random.insideUnitCircle * cell * 0.1f), cell * Random.Range(0.04f, 0.1f), c, Order + 3);
            I.StartCoroutine(Particle(d, v, cell * 9f, Random.Range(0.4f, 0.7f), 0.7f, 0f));
        }
    }

    // ---------- granata ----------

    // granata yoyday uchib nishonga tushadi; icon — granata rasmi (bo'lmasa oddiy dumaloq)
    public static IEnumerator Throw(Vector3 from, Vector3 to, Sprite icon)
    {
        I.enabled = true;
        from.z = 0f;
        to.z = 0f;
        float cells = Vector3.Distance(from, to) / cell;
        float dur = Mathf.Clamp(0.3f + cells * 0.07f, 0.35f, 0.8f);
        float h = cell * (0.8f + cells * 0.25f);

        SpriteRenderer g;
        if (icon != null)
        {
            g = Spawn(icon, from, 1f, Color.white, Order + 3);
            float sz = Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
            SetWorldScale(g.transform, sz > 0f ? cell * 0.45f / sz : cell * 0.45f);
        }
        else g = Spawn(dot, from, cell * 0.2f, new Color(0.28f, 0.32f, 0.2f), Order + 3);
        var sh = Spawn(soft, from, cell * 0.3f, new Color(0f, 0f, 0f, 0.35f), Order + 1);

        float t = 0f;
        float spin = from.x <= to.x ? -540f : 540f;
        while (t < dur)
        {
            t += Time.deltaTime;
            if (g == null || sh == null) yield break;
            float k = Mathf.Clamp01(t / dur);
            Vector3 p = Vector3.Lerp(from, to, k);
            float arc = 4f * k * (1f - k);
            g.transform.position = p + Vector3.up * h * arc;
            g.transform.Rotate(0f, 0f, spin * Time.deltaTime);
            sh.transform.position = p;
            SetWorldScale(sh.transform, cell * 0.3f * (1f - 0.45f * arc));
            yield return null;
        }
        if (g != null) Destroy(g.gameObject);
        if (sh != null) Destroy(sh.gameObject);
    }

    // ---------- portlash ----------

    // center — granata tushgan katak; cells — portlash tegadigan kataklar (o'zi + atrofidagi 8 tasi)
    // fire = true: Molotov — portlash emas, olov
    public static void Explode(Vector3 center, List<Vector3> cells, bool fire)
    {
        I.enabled = true;
        center.z = 0f;
        if (!fire)
        {
            Puff(center, cell * 2.8f, new Color(1f, 0.95f, 0.75f, 0.9f), 0.18f, 1.3f, Vector3.zero);
            for (int i = 0; i < 16; i++)
            {
                Vector3 v = (Vector3)Random.insideUnitCircle.normalized * Random.Range(2.5f, 6f) * cell + Vector3.up * cell * 2f;
                var s = Spawn(shard, center, cell * Random.Range(0.05f, 0.11f), new Color(0.25f, 0.2f, 0.15f), Order + 4);
                I.StartCoroutine(Particle(s, v, cell * 10f, Random.Range(0.45f, 0.75f), 1f, Random.Range(-720f, 720f)));
            }
            Shake(0.3f, cell * 0.12f);
        }
        if (cells == null) cells = new List<Vector3> { center };
        foreach (var c0 in cells)
        {
            Vector3 c = c0;
            c.z = 0f;
            float delay = Vector3.Distance(c, center) / cell * 0.05f;
            I.StartCoroutine(Delayed(delay, () => Blast(c, fire)));
        }
    }

    static void Blast(Vector3 c, bool fire)
    {
        if (fire)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = c + (Vector3)(Random.insideUnitCircle * cell * 0.3f);
                Color col = Color.Lerp(new Color(1f, 0.35f, 0.05f, 0.85f), new Color(1f, 0.8f, 0.2f, 0.85f), Random.value);
                Puff(p, cell * Random.Range(0.35f, 0.6f), col, Random.Range(0.5f, 0.8f), 1.4f, Vector3.up * cell * 0.8f);
            }
            Puff(c, cell * 0.6f, new Color(0.25f, 0.25f, 0.25f, 0.5f), 1f, 2f, Vector3.up * cell * 0.6f);
            return;
        }
        Puff(c, cell * 1.0f, new Color(1f, 0.55f, 0.1f, 0.9f), 0.35f, 1.6f, Vector3.zero);
        Puff(c, cell * 0.6f, new Color(1f, 0.9f, 0.5f, 0.95f), 0.2f, 1.5f, Vector3.zero);
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = c + (Vector3)(Random.insideUnitCircle * cell * 0.25f);
            Puff(p, cell * Random.Range(0.45f, 0.7f), new Color(0.3f, 0.28f, 0.26f, 0.6f), Random.Range(0.8f, 1.2f), 2.2f, Vector3.up * cell * Random.Range(0.3f, 0.7f));
        }
    }

    // ---------- yordamchilar ----------

    static void Puff(Vector3 pos, float size, Color col, float life, float grow, Vector3 vel)
    {
        var s = Spawn(soft, pos, size, col, Order + 2);
        I.StartCoroutine(Particle(s, vel, 0f, life, grow, 0f));
    }

    static IEnumerator Particle(SpriteRenderer sr, Vector3 vel, float gravity, float life, float grow, float spin)
    {
        if (sr == null) yield break;
        Color c0 = sr.color;
        Vector3 s0 = sr.transform.localScale;
        float t = 0f;
        while (t < life)
        {
            if (sr == null) yield break;
            float dt = Time.deltaTime;
            t += dt;
            float k = Mathf.Clamp01(t / life);
            vel.y -= gravity * dt;
            sr.transform.position += vel * dt;
            if (spin != 0f) sr.transform.Rotate(0f, 0f, spin * dt);
            sr.transform.localScale = s0 * Mathf.Lerp(1f, grow, k);
            var c = c0;
            c.a = c0.a * (1f - k * k);
            sr.color = c;
            yield return null;
        }
        if (sr != null) Destroy(sr.gameObject);
    }

    static IEnumerator Delayed(float d, System.Action a)
    {
        if (d > 0f) yield return new WaitForSeconds(d);
        a();
    }

    static void Shake(float dur, float amp)
    {
        if (cam == null || shaking) return;
        I.StartCoroutine(ShakeRun(dur, amp));
    }

    static IEnumerator ShakeRun(float dur, float amp)
    {
        shaking = true;
        var tr = cam.transform;
        Vector3 basePos = tr.position;
        float t = 0f;
        while (t < dur && tr != null)
        {
            t += Time.deltaTime;
            float a = amp * (1f - t / dur);
            tr.position = basePos + (Vector3)(Random.insideUnitCircle * a);
            yield return null;
        }
        if (tr != null) tr.position = basePos;
        shaking = false;
    }

    static SpriteRenderer Spawn(Sprite sp, Vector3 pos, float size, Color col, int order)
    {
        var go = new GameObject("fx");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        SetWorldScale(go.transform, size);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        return sr;
    }

    static void SetWorldScale(Transform t, float s)
    {
        float ps = t.parent != null ? t.parent.lossyScale.x : 1f;
        if (Mathf.Abs(ps) < 0.0001f) ps = 1f;
        t.localScale = Vector3.one * (s / ps);
    }

    // ---------- kodda yasalgan rasmlar (har biri 1 birlik kenglikda) ----------

    static void MakeSprites()
    {
        // qattiq dumaloq tomchi
        dot = Build(32, 32, new Vector2(0.5f, 0.5f), (u, v) =>
        {
            float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 8f));
        });
        // yumshoq dumaloq (tutun, olov, yorug'lik)
        soft = Build(64, 64, new Vector2(0.5f, 0.5f), (u, v) =>
        {
            float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
            float a = Mathf.Clamp01(1f - d);
            return new Color(1f, 1f, 1f, a * a);
        });
        // o'q izi: boshi yorqin, dumi so'nadi (boshi o'ng chetda)
        tracer = Build(64, 8, new Vector2(1f, 0.5f), (u, v) =>
        {
            float across = 1f - Mathf.Abs(v - 0.5f) * 2f;
            float a = Mathf.Clamp01(across * 2.5f) * u * u;
            return new Color(1f, 1f, 1f, a);
        });
        // otilganda qurol uchidagi olov (chap chetdan o'ngga yoyiladi)
        flash = Build(64, 32, new Vector2(0f, 0.5f), (u, v) =>
        {
            float half = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.6f)) * 0.5f * (1f - u * 0.3f);
            float off = Mathf.Abs(v - 0.5f);
            if (half <= 0.001f || off > half) return new Color(0f, 0f, 0f, 0f);
            float core = 1f - off / half;
            Color col = Color.Lerp(new Color(1f, 0.45f, 0.05f), new Color(1f, 1f, 0.85f), core * (1f - u * 0.5f));
            col.a = Mathf.Clamp01(core * 3f) * (1f - u * 0.4f);
            return col;
        });
        // mayda parcha (uchqun, tuproq)
        shard = Build(8, 8, new Vector2(0.5f, 0.5f), (u, v) => Color.white);
    }

    static Sprite Build(int w, int h, Vector2 pivot, System.Func<float, float, Color> f)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h);
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, w);
    }
}
