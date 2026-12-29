using System.Collections.Generic;
using UnityEngine;

// Jangdagi raqib, hamroh va o'yinchi rasmini jonlantiradi: yurish, sudralish, uchish, sakrash.
// Yangi rasm kerak emas: bitta rasm kod bilan tebratiladi, og'diriladi va cho'ziladi.
// Rasm obyektiga ("img") qo'yiladi. Ustidagi obyektni GridBattle suradi, bu yerda faqat rasm qimirlaydi,
// shuning uchun jon chizig'i, belgilar va jang hisobiga ta'sir qilmaydi.
public class UnitMotion : MonoBehaviour
{
    public enum Kind { Walk, Heavy, Crawl, Slither, Fly, Human, Jump, Vehicle }

    // hammasi katak o'lchamiga nisbatan
    struct Style
    {
        public float hops;      // bir katakda necha qadam
        public float hop;       // qadamda ko'tarilish
        public float tilt;      // chayqalish, gradus
        public float stretch;   // cho'zilib-qisqarish
        public float breath;    // turganda nafas olish
        public float breathHz;
        public float hover;     // havoda suzish
        public float lean;      // yurganda oldinga egilish, gradus
        public Style(float hops, float hop, float tilt, float stretch, float breath, float breathHz, float hover, float lean)
        {
            this.hops = hops; this.hop = hop; this.tilt = tilt; this.stretch = stretch;
            this.breath = breath; this.breathHz = breathHz; this.hover = hover; this.lean = lean;
        }
    }

    static readonly Style[] Styles =
    {
        new Style(1f,   0.09f,  4f,   0.05f, 0.020f, 0.45f, 0f,    2f),   // Walk: bo'ri, it, tulki, to'ng'iz
        new Style(1f,   0.05f,  4.5f, 0.05f, 0.025f, 0.30f, 0f,    0f),   // Heavy: ayiq, timsoh, toshbaqa
        new Style(1.5f, 0.03f,  3f,   0.02f, 0.012f, 0.90f, 0f,    0f),   // Crawl: chumoli, o'rgimchak, chayon
        new Style(1f,   0f,     3f,   0.13f, 0.030f, 0.50f, 0f,    0f),   // Slither: ilon, zuluk
        new Style(1f,   0f,     2f,   0f,    0f,     1.10f, 0.05f, 9f),   // Fly: ari, chivin
        new Style(1f,   0.06f,  4f,   0.02f, 0.012f, 0.40f, 0f,    3f),   // Human: askar, bandit, o'yinchi
        new Style(1f,   0.30f,  0f,   0.14f, 0.035f, 0.60f, 0f,    0f),   // Jump: qurbaqa
        new Style(1.5f, 0.012f, 0.8f, 0f,    0f,     0f,    0f,    0f),   // Vehicle: BTR, tank
    };

    static readonly string[] CrawlIds = { "ant_", "termite", "widow", "spider", "tarantula", "scorpion", "cockroach" };
    static readonly string[] FlyIds = { "bee", "yellowjacket", "hornet", "mosquito" };
    static readonly string[] HeavyIds = { "bear", "grizzly", "crocodile", "turtle" };

    // rasmida boshi chap tomonda bo'lganlar (qolganlar o'ngga qaragan)
    static readonly HashSet<string> LeftFacing = new HashSet<string>
    {
        "black_ant_worker", "black_ant_soldier", "red_ant_worker", "red_ant_soldier",
        "termite_worker", "termite_soldier", "cockroach", "cockroach_mutant", "cockroach_boss"
    };

    public static Kind KindOf(EnemyDef d)
    {
        if (d == null) return Kind.Walk;
        string id = d.id ?? "";
        if (d.vehicle || d.tankArmor || id == "bandit_technical") return Kind.Vehicle;
        if (d.flying || Any(id, FlyIds)) return Kind.Fly;
        if (Any(id, CrawlIds)) return Kind.Crawl;
        if (id.StartsWith("snake") || id.StartsWith("leech")) return Kind.Slither;
        if (id.StartsWith("frog")) return Kind.Jump;
        if (Any(id, HeavyIds)) return Kind.Heavy;
        if (id == "bandit_dog") return Kind.Walk;
        if (id.StartsWith("mil_") || id.StartsWith("bandit_") || id.StartsWith("ghoul")) return Kind.Human;
        return Kind.Walk;
    }

    public static bool FacesLeft(EnemyDef d)
    {
        return d != null && LeftFacing.Contains(string.IsNullOrEmpty(d.icon) ? d.id : d.icon);
    }

    static bool Any(string id, string[] keys)
    {
        foreach (var k in keys) if (id.Contains(k)) return true;
        return false;
    }

    [System.NonSerialized] public int dir;        // yurayotganda qaraydigan tomoni: -1 chap, 1 o'ng, 0 nishonga
    [System.NonSerialized] public bool strike;    // zarba berayapti: qadam yo'q, oldinga egiladi
    [System.NonSerialized] public bool frozen;    // karaxt: qimirlamaydi

    Style st;
    Kind kind;
    float cell = 1f, half, seed, steps, walk, hit;
    bool leftArt;
    Vector3 baseScale, lastPos;
    SpriteRenderer sr;

    public static UnitMotion Add(SpriteRenderer img, Kind kind, float cellSize, bool leftArt)
    {
        var m = img.gameObject.AddComponent<UnitMotion>();
        m.kind = kind;
        m.st = Styles[(int)kind];
        m.cell = Mathf.Max(0.0001f, cellSize);
        m.leftArt = leftArt;
        m.sr = img;
        m.baseScale = img.transform.localScale;
        m.half = img.sprite != null ? img.sprite.bounds.extents.y * m.baseScale.y : cellSize * 0.5f;
        m.seed = Random.value * 10f;   // hammasi bir vaqtda nafas olmasin
        m.lastPos = img.transform.parent.position;
        return m;
    }

    // nishon qaysi tomonda bo'lsa, o'sha yoqqa qaraydi; yurayotganda yurgan tomoniga
    public void Face(int target)
    {
        int d = dir != 0 ? dir : target;
        if (d != 0) sr.flipX = (d < 0) != leftArt;
    }

    void LateUpdate()
    {
        Vector3 p = transform.parent.position;
        float dist = ((Vector2)(p - lastPos)).magnitude / cell;
        lastPos = p;
        float dt = Time.deltaTime;
        bool moving = dist > 0.0005f && !strike;
        if (moving) steps += Mathf.Min(dist, 1f) * st.hops;
        walk = Mathf.MoveTowards(walk, moving ? 1f : 0f, dt * 9f);
        hit = Mathf.MoveTowards(hit, strike ? 1f : 0f, dt * 12f);
        if (walk <= 0f && !moving) { steps = 0f; dir = 0; }     // to'xtadi: yana nishonga qaraydi

        float face = (sr.flipX != leftArt) ? -1f : 1f;          // 1 = o'ngga qarab turibdi
        float s = Mathf.Abs(Mathf.Sin(steps * Mathf.PI));       // 0 = oyoq yerda, 1 = eng tepada
        float sway = Mathf.Sin(steps * Mathf.PI);               // qadam almashgani sari u yoq-bu yoqqa
        float time = Time.time + seed;
        float idle = frozen ? 0f : Mathf.Sin(time * st.breathHz * 2f * Mathf.PI);

        float y = s * st.hop * walk + idle * st.hover;
        float sy = 1f + idle * st.breath * (1f - walk);
        float sx = 1f;
        if (st.stretch > 0f)
        {
            // yurganlar yerga tushganda biroz yassilanadi; sudraluvchi cho'zilib-yig'iladi
            float k = kind == Kind.Slither ? sway : kind == Kind.Jump ? -(s - 0.4f) : (0.5f - s);
            sx += k * st.stretch * walk;
            sy -= k * st.stretch * walk * (kind == Kind.Slither ? 0.6f : 1f);
        }
        if (kind == Kind.Vehicle && !frozen) y += (Mathf.PerlinNoise(time * 9f, seed) - 0.5f) * 0.012f;

        float rot = sway * st.tilt * walk - face * (st.lean * walk + 10f * hit);
        // oyoqlari joyida qoladi: rasm pastki chetidan cho'ziladi va og'adi
        float r = rot * Mathf.Deg2Rad;
        float foot = kind == Kind.Fly ? 0f : half * sy;
        Vector3 off = new Vector3(-Mathf.Sin(r) * foot, y * cell + (Mathf.Cos(r) * foot - (kind == Kind.Fly ? 0f : half)), 0f);
        transform.localPosition = off;
        transform.localRotation = Quaternion.Euler(0f, 0f, rot);
        transform.localScale = new Vector3(baseScale.x * sx, baseScale.y * sy, baseScale.z);
    }
}
