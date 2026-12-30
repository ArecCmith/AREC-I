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
    static Sprite dot, soft, tracer, flash, shard, star, halo, flameOut, flameIn, bubble;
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
        nextFloat.Clear();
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

    // o'q teshib o'ta olmadi (tosh, daraxt, qalqon, zirh): uchqun chiqib, yonga qaytib ketadi
    public static void Ricochet(Vector3 pos, Vector3 from)
    {
        I.enabled = true;
        pos.z = 0f;
        Vector3 dir = pos - from;
        dir.z = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.right;
        Vector3 at = pos - dir * cell * 0.3f;               // otuvchi tomondagi cheti
        Impact(at, from, HitKind.Spark);
        float side = Random.Range(30f, 65f) * (Random.value < 0.5f ? -1f : 1f);
        Vector3 back = Quaternion.Euler(0f, 0f, side) * -dir;
        var b = Spawn(tracer, at, cell * 0.45f, new Color(1f, 0.93f, 0.55f), Order + 3);
        b.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(back.y, back.x) * Mathf.Rad2Deg);
        I.StartCoroutine(Particle(b, back * cell * 11f, 0f, 0.32f, 0.8f, 0f));
    }

    // daraxt yoki tosh parchalanib ketdi
    public static void Debris(Vector3 pos, Vector3 from)
    {
        I.enabled = true;
        pos.z = 0f;
        Vector3 dir = pos - from;
        dir.z = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
        Puff(pos, cell * 0.8f, new Color(0.5f, 0.45f, 0.36f, 0.6f), 0.6f, 1.8f, Vector3.up * cell * 0.3f);
        for (int i = 0; i < 14; i++)
        {
            Vector3 v = (Quaternion.Euler(0f, 0f, Random.Range(-80f, 80f)) * dir) * Random.Range(1f, 3.5f) * cell + Vector3.up * cell * 1.5f;
            var s = Spawn(shard, pos + (Vector3)(Random.insideUnitCircle * cell * 0.25f), cell * Random.Range(0.06f, 0.14f), Color.Lerp(new Color(0.3f, 0.2f, 0.12f), new Color(0.5f, 0.42f, 0.3f), Random.value), Order + 3);
            I.StartCoroutine(Particle(s, v, cell * 9f, Random.Range(0.45f, 0.75f), 1f, Random.Range(-540f, 540f)));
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

    // ---------- uchuvchi yozuvlar ----------

    public static readonly Color DmgColor = new Color(1f, 0.92f, 0.6f);
    public static readonly Color BurnColor = new Color(1f, 0.55f, 0.15f);
    public static readonly Color PoisonColor = new Color(0.55f, 0.95f, 0.3f);
    public static readonly Color BleedColor = new Color(1f, 0.25f, 0.25f);
    public static readonly Color StunColor = new Color(1f, 0.9f, 0.3f);
    public static readonly Color MissColor = new Color(0.85f, 0.85f, 0.85f);

    // bir raqibga ketma-ket chiqqan yozuvlar bir-birining ustiga tushmasligi uchun navbat
    static readonly Dictionary<Transform, float> nextFloat = new Dictionary<Transform, float>();

    // Raqib boshi ustida yozuv chiqadi, 1 soniyada yuqoriga ko'tarilib so'nadi.
    public static void Float(Transform anchor, string text, Color col)
    {
        if (anchor == null || string.IsNullOrEmpty(text)) return;
        I.enabled = true;
        float now = Time.time, at;
        if (!nextFloat.TryGetValue(anchor, out at) || at < now) at = now;
        nextFloat[anchor] = at + 0.28f;
        Vector3 pos = anchor.position + Vector3.up * cell * 0.45f;
        I.StartCoroutine(FloatRun(pos, text, col, at - now));
    }

    static IEnumerator FloatRun(Vector3 pos, string text, Color col, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        var go = new GameObject("floatText");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        SetWorldScale(go.transform, 1f);

        // qora hoshiya: 4 ta siljigan soya, ustida rangli yozuv
        var meshes = new List<TextMesh>();
        Vector2[] offs = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1), Vector2.zero };
        float o = cell * 0.018f;
        for (int i = 0; i < offs.Length; i++)
        {
            var child = new GameObject(i < 4 ? "shadow" : "text");
            child.transform.SetParent(go.transform, false);
            child.transform.localPosition = new Vector3(offs[i].x * o, offs[i].y * o, 0f) / Mathf.Max(0.0001f, go.transform.lossyScale.x);
            var tm = child.AddComponent<TextMesh>();
            tm.font = UiKit.Font;
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = cell * 0.05f / Mathf.Max(0.0001f, go.transform.lossyScale.x);
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = i < 4 ? new Color(0f, 0f, 0f, 0.9f) : col;
            var mr = child.GetComponent<MeshRenderer>();
            mr.sharedMaterial = UiKit.Font.material;
            mr.sortingOrder = Order + 10 + (i < 4 ? 0 : 1);
            meshes.Add(tm);
        }

        const float life = 1f;
        float t = 0f;
        Vector3 start = go.transform.position;
        while (t < life)
        {
            if (go == null) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / life);
            go.transform.position = start + Vector3.up * cell * 0.6f * (1f - (1f - k) * (1f - k));
            float pop = k < 0.12f ? Mathf.Lerp(0.6f, 1.15f, k / 0.12f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((k - 0.12f) / 0.15f));
            go.transform.localScale = Vector3.one * pop / Mathf.Max(0.0001f, go.transform.parent != null ? go.transform.parent.lossyScale.x : 1f);
            float a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
            for (int i = 0; i < meshes.Count; i++)
            {
                var c = meshes[i].color;
                c.a = (i < 4 ? 0.9f : 1f) * a;
                meshes[i].color = c;
            }
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    // ---------- holat belgilari ----------

    // Bosh ustidagi holat belgilari. Har kadrda chaqiriladi.
    // stun — gangigan (halqa va aylanuvchi yulduzchalar), burn — yonmoqda (alanga),
    // poison — zaharlangan (qaynayotgan yashil pufakchalar).
    // Kichik belgilar (alanga va keyingilari) sog'lik chizig'i ustida qator bo'lib turadi,
    // yulduzchali halqa ulardan yuqorida.
    public static void Marks(Transform unit, bool stun, bool burn, bool poison)
    {
        if (unit == null) return;
        var t = unit.Find("marks");
        if (t == null)
        {
            if (!stun && !burn && !poison) return;
            if (dot == null) MakeSprites();
            var go = new GameObject("marks");
            go.transform.SetParent(unit, false);
            go.transform.position = unit.position;
            t = go.transform;
            go.AddComponent<MarkSet>();
        }
        t.GetComponent<MarkSet>().Set(stun, burn, poison);
    }

    class MarkSet : MonoBehaviour
    {
        GameObject stunGo, burnGo, poisonGo;

        // Belgilar boshga nisbatan qat'iy joyda turadi: raqib bilan birga yuradi,
        // yonidagi yoki tepasidagi katakdagi raqibga qarab siljimaydi.
        public void Set(bool stun, bool burn, bool poison)
        {
            if (stun && stunGo == null) stunGo = Make("stun", go => go.AddComponent<StunStars>().Build(cell));
            if (burn && burnGo == null) burnGo = Make("burn", go => go.AddComponent<FlameMark>().Build(cell));
            if (poison && poisonGo == null) poisonGo = Make("poison", go => go.AddComponent<PoisonMark>().Build(cell));

            // kichik belgilar qatori
            var row = new List<GameObject>();
            if (burn) row.Add(burnGo);       // chapdan o'ngga: alanga, zahar, ...
            if (poison) row.Add(poisonGo);
            float y = cell * 0.7f, gap = cell * 0.3f;
            for (int i = 0; i < row.Count; i++)
                row[i].transform.position = transform.position + new Vector3((i - (row.Count - 1) * 0.5f) * gap, y, 0f);
            if (burnGo != null && burnGo.activeSelf != burn) burnGo.SetActive(burn);
            if (poisonGo != null && poisonGo.activeSelf != poison) poisonGo.SetActive(poison);

            if (stunGo != null)
            {
                if (stunGo.activeSelf != stun) stunGo.SetActive(stun);
                if (stun) stunGo.transform.position = transform.position + Vector3.up * (row.Count > 0 ? cell * 1.02f : cell * 0.66f);
            }
        }

        GameObject Make(string n, System.Action<GameObject> build)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.transform.position = transform.position + Vector3.up * cell * 0.66f;
            build(go);
            return go;
        }
    }

    // Zahar belgisi: uchta yashil pufak qaynab turadi, ulardan mayda pufakchalar ko'tariladi
    class PoisonMark : MonoBehaviour
    {
        SpriteRenderer[] bubbles;
        Vector3[] offs;
        float[] sizes;
        float size, t, rise;

        public void Build(float c)
        {
            size = c * 0.26f;
            offs = new[] { new Vector3(0f, -0.05f, 0f), new Vector3(-0.32f, 0.22f, 0f), new Vector3(0.3f, 0.3f, 0f) };
            sizes = new[] { 0.78f, 0.42f, 0.32f };
            bubbles = new SpriteRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                bubbles[i] = Spawn(bubble, transform.position + offs[i] * size, size * sizes[i], Color.white, Order + i);
                bubbles[i].transform.SetParent(transform, true);
            }
            t = Random.value * 10f;
        }

        void Update()
        {
            if (bubbles == null) return;
            t += Time.deltaTime;
            float ps = Mathf.Max(0.0001f, transform.lossyScale.x);
            for (int i = 0; i < bubbles.Length; i++)
            {
                float k = 1f + 0.1f * Mathf.Sin(t * (5f + i * 1.7f) + i * 2f);
                bubbles[i].transform.localScale = Vector3.one * size * sizes[i] * k / ps;
                bubbles[i].transform.position = transform.position + (offs[i] + Vector3.up * 0.04f * Mathf.Sin(t * 3f + i)) * size;
            }
            rise -= Time.deltaTime;
            if (rise <= 0f)
            {
                rise = Random.Range(0.25f, 0.45f);
                Vector3 p = transform.position + new Vector3(Random.Range(-0.3f, 0.3f) * size, size * 0.35f, 0f);
                var b = Spawn(bubble, p, cell * Random.Range(0.03f, 0.05f), Color.white, Order + 3);
                Vector3 v = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(0.35f, 0.55f), 0f) * cell;
                I.StartCoroutine(Particle(b, v, 0f, Random.Range(0.5f, 0.8f), 1.3f, 0f));
            }
        }
    }

    // Yonish belgisi: lipillab turgan alanga va undan ko'tariladigan uchqunlar
    class FlameMark : MonoBehaviour
    {
        SpriteRenderer outer, inner;
        float size, t, ember;

        public void Build(float c)
        {
            size = c * 0.26f;
            outer = Spawn(flameOut, transform.position, size, new Color(1f, 0.38f, 0.08f), Order);
            outer.transform.SetParent(transform, true);
            inner = Spawn(flameIn, transform.position + Vector3.down * size * 0.12f, size * 0.55f, new Color(1f, 0.9f, 0.35f), Order + 1);
            inner.transform.SetParent(transform, true);
            t = Random.value * 10f;
        }

        void Update()
        {
            if (outer == null) return;
            t += Time.deltaTime;
            float ps = Mathf.Max(0.0001f, transform.lossyScale.x);
            float ox = 1f + 0.06f * Mathf.Sin(t * 13f);
            float oy = 1f + 0.12f * Mathf.Sin(t * 9.7f) + 0.05f * Mathf.Sin(t * 23f);
            outer.transform.localScale = new Vector3(ox, oy, 1f) * size / ps;
            float ix = 1f + 0.08f * Mathf.Sin(t * 15f + 1f);
            float iy = 1f + 0.15f * Mathf.Sin(t * 11f + 2f);
            inner.transform.localScale = new Vector3(ix, iy, 1f) * size * 0.55f / ps;
            outer.transform.localRotation = Quaternion.Euler(0f, 0f, 4f * Mathf.Sin(t * 6f));

            ember -= Time.deltaTime;
            if (ember <= 0f)
            {
                ember = Random.Range(0.18f, 0.35f);
                Vector3 p = transform.position + new Vector3(Random.Range(-0.3f, 0.3f) * size, size * 0.5f, 0f);
                var e = Spawn(dot, p, cell * Random.Range(0.025f, 0.045f), new Color(1f, Random.Range(0.5f, 0.85f), 0.2f), Order + 2);
                Vector3 v = new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(0.5f, 0.8f), 0f) * cell;
                I.StartCoroutine(Particle(e, v, 0f, Random.Range(0.4f, 0.7f), 0.5f, 0f));
            }
        }
    }

    class StunStars : MonoBehaviour
    {
        SpriteRenderer[] stars;
        float rx, ry, ang;

        public void Build(float c)
        {
            rx = c * 0.26f;
            ry = c * 0.08f;
            var ring = Spawn(halo, transform.position, c * 0.62f, new Color(1f, 0.92f, 0.45f, 0.85f), Order - 2);
            ring.transform.SetParent(transform, true);
            stars = new SpriteRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                stars[i] = Spawn(star, transform.position, c * 0.2f, new Color(1f, 0.88f, 0.2f), Order);
                stars[i].transform.SetParent(transform, true);
            }
        }

        void Update()
        {
            if (stars == null) return;
            ang += Time.deltaTime * 300f;
            for (int i = 0; i < stars.Length; i++)
            {
                float a = (ang + i * 180f) * Mathf.Deg2Rad;
                float front = Mathf.Sin(a);              // > 0 — halqaning oldida, < 0 — orqasida
                var tr = stars[i].transform;
                tr.position = transform.position + new Vector3(Mathf.Cos(a) * rx, -front * ry, 0f);
                tr.localRotation = Quaternion.Euler(0f, 0f, ang * 0.6f);
                float k = 0.75f + 0.25f * front;
                tr.localScale = Vector3.one * k / Mathf.Max(0.0001f, transform.lossyScale.x) * cell * 0.2f;
                stars[i].sortingOrder = front >= 0f ? Order : Order - 3;
                var col = stars[i].color;
                col.a = 0.65f + 0.35f * (front * 0.5f + 0.5f);
                stars[i].color = col;
            }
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
        if (cam == null || shaking || !GameSettings.Shake) return;
        I.StartCoroutine(ShakeRun(dur, amp));
    }

    static IEnumerator ShakeRun(float dur, float amp)
    {
        shaking = true;
        var tr = cam.transform;
        Vector3 off = Vector3.zero;          // maydon surilayotgan bo'lsa ham xalaqit bermaydi
        float t = 0f;
        while (t < dur && tr != null)
        {
            t += Time.deltaTime;
            float a = amp * (1f - t / dur);
            Vector3 n = Random.insideUnitCircle * a;
            tr.position += n - off;
            off = n;
            yield return null;
        }
        if (tr != null) tr.position -= off;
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
        // besh burchakli yulduzcha (qora chiziq bilan)
        star = Build(48, 48, new Vector2(0.5f, 0.5f), (u, v) =>
        {
            float x = u - 0.5f, y = v - 0.5f;
            float r = Mathf.Sqrt(x * x + y * y) * 2f;
            float th = Mathf.Atan2(y, x) - Mathf.PI * 0.5f;
            float seg = Mathf.PI * 2f / 5f;
            float m = Mathf.Abs(Mathf.Repeat(th, seg) - seg * 0.5f) / (seg * 0.5f);   // 0 — botiqda, 1 — uchida
            float edge = Mathf.Lerp(0.42f, 0.95f, m);
            if (r > edge) return new Color(0f, 0f, 0f, 0f);
            float a = Mathf.Clamp01((edge - r) * 25f);
            return r > edge - 0.12f ? new Color(0.25f, 0.15f, 0f, a) : new Color(1f, 1f, 1f, a);
        });
        // yassi halqa (ellips chiziq)
        halo = Build(64, 24, new Vector2(0.5f, 0.5f), (u, v) =>
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) * 9f);
            return new Color(1f, 1f, 1f, a);
        });
        // alanga: pastda dumaloq, tepaga qarab ingichkalashib uchli bo'ladi (tashqisi qora chiziqli)
        flameOut = Build(32, 48, new Vector2(0.5f, 0.42f), (u, v) => Flame(u, v, true));
        flameIn = Build(32, 48, new Vector2(0.5f, 0.42f), (u, v) => Flame(u, v, false));
        // pufak: qora-yashil chiziqli doira, yuqori chap tomonida oq yaltiroq
        bubble = Build(40, 40, new Vector2(0.5f, 0.5f), (u, v) =>
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > 0.97f) return new Color(0f, 0f, 0f, 0f);
            float a = Mathf.Clamp01((0.97f - r) * 25f);
            if (r > 0.8f) return new Color(0.05f, 0.18f, 0.02f, a);
            float hx = x + 0.32f, hy = y - 0.32f;
            if (hx * hx + hy * hy < 0.05f) return new Color(0.95f, 1f, 0.9f, 1f);
            return new Color(0.45f, 0.85f, 0.2f, a);
        });
        // mayda parcha (uchqun, tuproq)
        shard = Build(8, 8, new Vector2(0.5f, 0.5f), (u, v) => Color.white);
    }

    static Color Flame(float u, float v, bool outline)
    {
        float x = (u - 0.5f), y = v * 1.5f;        // 1 kenglik, 1.5 balandlik
        const float cy = 0.42f, r = 0.4f, top = 1.45f;
        float s;
        if (y <= cy) s = 1f - Mathf.Sqrt(x * x + (y - cy) * (y - cy)) / r;
        else
        {
            float half = r * Mathf.Pow(Mathf.Clamp01((top - y) / (top - cy)), 1.4f);
            s = half > 0.001f ? 1f - Mathf.Abs(x) / half : -1f;
        }
        if (s <= 0f) return new Color(0f, 0f, 0f, 0f);
        float a = Mathf.Clamp01(s * 12f);
        if (outline && s < 0.14f) return new Color(0.3f, 0.08f, 0f, a);
        return new Color(1f, 1f, 1f, a);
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
