using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// Google akkaunt va bulutdagi saqlash (Firebase). O'yin internetsiz va akkauntsiz ham to'liq ishlaydi.
// Firebase SDK ishlatilmaydi: hammasi oddiy so'rovlar bilan, faqat Google oynasini GoogleLogin.java ochadi.
// Bulutda har bir akkauntga bitta hujjat: saves/{uid}. Boshqalar uni o'qiy olmaydi (Firestore qoidasi).
//
// Qoida: bulutdagi nusxa shu telefonniki bo'lsa — ustiga yoziladi; boshqa telefonniki bo'lsa — o'yinchi tanlaydi.
public class CloudSave : MonoBehaviour
{
    // google-services.json dan. Bular maxfiy emas: ma'lumotni Firestore qoidalari himoya qiladi
    const string Project = "arec-survival";
    const string ApiKey = "AIzaSyC0jiWVCHnEf8Vztn5X08UqkNlHUO8xfj4";
    const string WebClientId = "736342585217-dq7i5r0e6kvtf9dkprhsnsjsjqfnl9b1.apps.googleusercontent.com";
    const string Package = "com.arec.survival";
    const string CertSha1 = "3CBDB17DDA46971FB29E74F9BD2AFB3BECE9EEB9";

    const string AuthUrl = "https://identitytoolkit.googleapis.com/v1/accounts:";
    const string TokenUrl = "https://securetoken.googleapis.com/v1/token";
    const string DocsUrl = "https://firestore.googleapis.com/v1/projects/" + Project + "/databases/(default)/documents/saves/";

    const float UploadEvery = 300f;     // o'ynab turganda bulutga shuncha soniyada bir marta
    const float RetryEvery = 60f;       // internet bo'lmasa qayta urinish
    const float QuotaPause = 1800f;     // kunlik tekin chegara tugasa
    const int MaxSize = 900000;         // Firestore hujjati 1 MB dan oshmaydi

    public static CloudSave Instance { get; private set; }
    public static event Action Changed;     // Sozlamalar oynasi yangilanadi

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("CloudSave");       // nomi GoogleLogin.java dagi bilan bir xil bo'lsin
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<CloudSave>();
    }

    // ---------- holat ----------
    static string Uid { get { return PlayerPrefs.GetString("fb_uid", ""); } }
    static string Refresh { get { return PlayerPrefs.GetString("fb_refresh", ""); } }
    public static bool SignedIn { get { return Refresh.Length > 0; } }
    public static string Email { get { return PlayerPrefs.GetString("fb_email", ""); } }
    public static bool Busy { get { return Instance != null && (Instance.working || Instance.waitingGoogle); } }

    public static string UserId { get { return Uid; } }

    // online tizimlar uchun kirish kaliti (kerak bo'lsa yangilanadi); bo'lmasa null
    public static IEnumerator Token(Action<string> got)
    {
        var c = Instance;
        while (c != null && c.working) yield return null;
        if (c == null || !SignedIn) { got(null); yield break; }
        var r = new Answer();
        yield return c.Fresh(r);
        got(r.ok && SignedIn ? c.idToken : null);
    }

    static string status = "";
    public static string Status { get { return status; } }

    static void Say(string s, bool toast = false)
    {
        status = s;
        if (toast) Toast.Show(s, 3f);
        if (Changed != null) Changed();
    }

    string idToken = "";
    float idTokenUntil;             // Time.realtimeSinceStartup
    string cloudTime = "";          // bulutdagi hujjatning oxirgi vaqti: boshqasi yozib qo'ygan bo'lsa bilinadi
    bool synced;                    // bulut va telefon shu safar solishtirildi
    bool working, waitingGoogle, dirty, deleting;
    float nextTry, lastUpload = -9999f, googleSince;
    string lastSent = "";
    GameObject choice;

    static float Now { get { return Time.realtimeSinceStartup; } }

    static string SavePath { get { return Path.Combine(Application.persistentDataPath, "save.json"); } }

    void Start()
    {
        if (SignedIn) StartCoroutine(Sync());
    }

    void Update()
    {
        // Google oynasi javob bermay yopilib qolsa, tugma abadiy band bo'lib qolmasin
        if (waitingGoogle && Now - googleSince > 180f) { waitingGoogle = false; deleting = false; Say("Kirish tugallanmadi"); }

        if (!SignedIn || working || waitingGoogle || choice != null || Now < nextTry) return;
        if (Application.internetReachability == NetworkReachability.NotReachable) return;
        if (!synced) StartCoroutine(Sync());
        else if (dirty && Now - lastUpload > UploadEvery) StartCoroutine(Upload());
    }

    // SaveSystem telefonga saqlaganda chaqiradi
    public static void LocalSaved() { if (Instance != null) Instance.dirty = true; }

    // o'yin yopilayotganda, menyuga chiqqanda yoki "Hozir saqlash" bosilganda: kutmasdan yuboriladi
    public static void Flush()
    {
        var c = Instance;
        if (c == null || !SignedIn || c.working || c.waitingGoogle || c.choice != null) return;
        if (Application.internetReachability == NetworkReachability.NotReachable) { Say("Internet yo'q. Telefonga saqlandi"); return; }
        if (Now < c.nextTry && c.quota) return;
        c.StartCoroutine(c.synced ? c.Upload() : c.Sync());
    }

    // o'yinchi o'yinini o'zi o'chirdi: bulutdagisi ham o'chsin (yangi o'yin keyin ustiga yoziladi)
    public static void NoteDeleted()
    {
        if (!SignedIn || Instance == null) return;
        PlayerPrefs.SetInt("fb_wipe", 1);
        PlayerPrefs.Save();
        Instance.synced = false;
        Instance.nextTry = 0f;
    }

    // ---------- kirish va chiqish ----------
    public void SignIn() { OpenGoogle(false); }

    // akkauntni o'chirish: Google yana bir marta kirishni talab qiladi (boshqa odam o'chirib qo'ymasin)
    public void DeleteAccount() { OpenGoogle(true); }

    void OpenGoogle(bool delete)
    {
        if (working || waitingGoogle) return;
        if (Application.internetReachability == NetworkReachability.NotReachable) { Say("Internet yo'q"); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            deleting = delete;
            waitingGoogle = true;
            googleSince = Now;
            Say("Google oynasi ochilmoqda...");
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var login = new AndroidJavaClass("com.arec.survival.auth.GoogleLogin"))
                login.CallStatic("signIn", act, WebClientId, name);
        }
        catch (Exception e)
        {
            waitingGoogle = false;
            deleting = false;
            Debug.LogWarning("Google oynasi ochilmadi: " + e.Message);
            Say("Google oynasi ochilmadi");
        }
#else
        deleting = delete;
        Say("Google orqali kirish faqat telefonda ishlaydi");
#endif
    }

    // GoogleLogin.java chaqiradi: Google tasdiqladi
    void OnGoogleToken(string token)
    {
        waitingGoogle = false;
        StartCoroutine(Login(token, deleting));
        deleting = false;
    }

    // GoogleLogin.java chaqiradi: "kod|tushuntirish"
    void OnGoogleError(string msg)
    {
        waitingGoogle = false;
        deleting = false;
        Debug.LogWarning("Google kirish: " + msg);
        string code = msg.Split('|')[0];
        Say(code == "CANCEL" ? "Kirish bekor qilindi" :
            code == "NOACCOUNT" ? "Telefonda Google akkaunt topilmadi" :
            code == "NOPLAY" ? "Google Play xizmatlarini yangilash kerak" :
            "Kirib bo'lmadi: " + msg.Substring(msg.IndexOf('|') + 1));
    }

    IEnumerator Login(string googleToken, bool delete)
    {
        working = true;
        Say("Kirilmoqda...");
        var body = "{\"postBody\":\"id_token=" + UnityWebRequest.EscapeURL(googleToken) + "&providerId=google.com\"," +
                   "\"requestUri\":\"http://localhost\",\"returnSecureToken\":true,\"returnIdpCredential\":true}";
        var r = new Answer();
        yield return Send("POST", AuthUrl + "signInWithIdp?key=" + ApiKey, body, null, r);
        working = false;
        if (!r.ok) { Say(r.offline ? "Internet yo'q" : "Kirib bo'lmadi: " + r.error); yield break; }

        var a = JsonUtility.FromJson<IdpReply>(r.text);
        if (a == null || string.IsNullOrEmpty(a.idToken)) { Say("Kirib bo'lmadi"); yield break; }
        if (delete)
        {
            if (a.localId != Uid) { Say("Boshqa akkaunt tanlandi. Hech narsa o'chirilmadi"); yield break; }
            yield return RemoveAccount(a.idToken);
            yield break;
        }
        PlayerPrefs.SetString("fb_refresh", a.refreshToken);
        PlayerPrefs.SetString("fb_uid", a.localId);
        PlayerPrefs.SetString("fb_email", a.email ?? "");
        PlayerPrefs.DeleteKey("fb_wipe");
        PlayerPrefs.Save();
        SetToken(a.idToken, a.expiresIn);
        synced = false;
        nextTry = 0f;
        Say("Kirdingiz. O'yin tekshirilmoqda...");
        yield return Sync();
    }

    public void SignOut()
    {
        if (working) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var login = new AndroidJavaClass("com.arec.survival.auth.GoogleLogin"))
                login.CallStatic("signOut", act);
        }
        catch (Exception e) { Debug.LogWarning("Google chiqish: " + e.Message); }
#endif
        OnlinePlayers.Leave(idToken, Uid);
        Forget();
        Say("Akkauntdan chiqdingiz. O'yin telefonda qoldi");
    }

    void Forget()
    {
        foreach (var k in new[] { "fb_refresh", "fb_uid", "fb_email", "fb_ids", "fb_wipe" }) PlayerPrefs.DeleteKey(k);
        PlayerPrefs.Save();
        idToken = "";
        cloudTime = "";
        lastSent = "";
        synced = false;
        dirty = false;
        if (choice != null) Destroy(choice);
        choice = null;
    }

    IEnumerator RemoveAccount(string token)
    {
        working = true;
        Say("Akkaunt o'chirilmoqda...");
        OnlinePlayers.Leave(token, Uid);
        ChatSystem.Forget(token, Uid);
        var r = new Answer();
        yield return Send("DELETE", DocsUrl + Uid, null, token, r);
        if (r.ok || r.code == 404)
        {
            r = new Answer();
            yield return Send("POST", AuthUrl + "delete?key=" + ApiKey, "{\"idToken\":\"" + token + "\"}", null, r);
        }
        working = false;
        if (!r.ok) { Say(r.offline ? "Internet yo'q. Keyinroq urinib ko'ring" : "O'chirib bo'lmadi: " + r.error); yield break; }
        Forget();
        Say("Akkaunt va bulutdagi o'yin o'chirildi. Telefondagi o'yin qoldi");
    }

    // ---------- kalitni yangilash (bir soatda eskiradi) ----------
    void SetToken(string token, string expires)
    {
        int sec;
        if (!int.TryParse(expires, out sec)) sec = 3600;
        idToken = token;
        idTokenUntil = Now + Mathf.Max(60, sec - 300);
    }

    IEnumerator Fresh(Answer res)
    {
        if (idToken.Length > 0 && Now < idTokenUntil) { res.ok = true; yield break; }
        yield return Send("POST", TokenUrl + "?key=" + ApiKey, "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(Refresh), null, res, true);
        if (!res.ok)
        {
            // akkaunt o'chirilgan yoki kirish bekor qilingan: qaytadan kirish kerak
            if (res.code == 400 && (res.error.Contains("TOKEN") || res.error.Contains("USER")))
            {
                Forget();
                Say("Google orqali qaytadan kiring", true);
            }
            yield break;
        }
        var t = JsonUtility.FromJson<TokenReply>(res.text);
        if (t == null || string.IsNullOrEmpty(t.id_token)) { res.ok = false; res.error = "javob bo'sh"; yield break; }
        SetToken(t.id_token, t.expires_in);
        PlayerPrefs.SetString("fb_refresh", t.refresh_token);
        PlayerPrefs.Save();
    }

    // ---------- solishtirish ----------
    IEnumerator Sync()
    {
        if (working) yield break;
        working = true;
        var r = new Answer();
        yield return Fresh(r);
        if (r.ok)
        {
            r = new Answer();
            yield return Send("GET", DocsUrl + Uid, null, idToken, r);
        }
        working = false;
        if (!SignedIn) yield break;
        if (!r.ok && r.code != 404) { Failed(r); yield break; }

        bool wipe = PlayerPrefs.GetInt("fb_wipe", 0) == 1;
        string local = ReadLocal();
        if (r.code == 404)
        {
            cloudTime = "";
            synced = true;
            PlayerPrefs.DeleteKey("fb_wipe");
            if (local != null) yield return Upload();
            else Say("Saqlangan o'yin yo'q");
            yield break;
        }

        var doc = JsonUtility.FromJson<Doc>(r.text);
        cloudTime = doc != null ? doc.updateTime : "";
        bool mine = doc != null && doc.fields != null && Ids().Contains(doc.fields.id.stringValue);
        if (doc == null || doc.fields == null) { Say("Bulutdagi o'yinni o'qib bo'lmadi"); nextTry = Now + RetryEvery; yield break; }

        if (mine && wipe && local == null) { yield return Wipe(); yield break; }
        if (mine && local != null) { synced = true; PlayerPrefs.DeleteKey("fb_wipe"); yield return Upload(); yield break; }

        // boshqa telefonda o'ynalgan (yoki shu telefonda o'yin yo'q)
        int v;
        int.TryParse(doc.fields.v.integerValue, out v);
        if (v > SaveSystem.CurrentVersion) { Say("Bulutdagi o'yin yangiroq versiyada. O'yinni yangilang", true); nextTry = Now + QuotaPause; yield break; }
        string cloud = Unpack(doc.fields.data.stringValue);
        var cd = Parse(cloud);
        if (cd == null) { Say("Bulutdagi o'yin buzilgan"); nextTry = Now + QuotaPause; yield break; }
        var ld = Parse(local);
        if (ld == null || (ld.level <= 1 && ld.days < 0.25f)) { TakeCloud(cloud, doc.fields.id.stringValue); yield break; }
        ShowChoice(ld, cd, cloud, doc.fields.id.stringValue);
    }

    IEnumerator Wipe()
    {
        working = true;
        var r = new Answer();
        yield return Send("DELETE", DocsUrl + Uid, null, idToken, r);
        working = false;
        if (!r.ok && r.code != 404) { Failed(r); yield break; }
        PlayerPrefs.DeleteKey("fb_wipe");
        cloudTime = "";
        lastSent = "";
        synced = true;
        Say("Bulutdagi o'yin ham o'chirildi");
    }

    // ---------- yuborish ----------
    IEnumerator Upload()
    {
        if (working) yield break;
        string json = ReadLocal();
        var d = Parse(json);
        if (d == null) { dirty = false; yield break; }
        if (json == lastSent) { dirty = false; Say("Bulutda saqlangan: " + d.savedAt); yield break; }
        string data = Pack(json);
        if (data.Length > MaxSize) { dirty = false; Say("O'yin bulutga sig'madi. Telefonda saqlangan"); yield break; }

        working = true;
        dirty = false;
        Say("Bulutga saqlanmoqda...");
        var r = new Answer();
        yield return Fresh(r);
        if (r.ok)
        {
            // belgi yuborishdan OLDIN yozib qo'yiladi: javob kelmay qolsa ham nusxa o'zimizniki ekani ma'lum bo'ladi
            string id = Guid.NewGuid().ToString("N");
            AddId(id);
            string body = "{\"fields\":{\"data\":{\"stringValue\":\"" + data + "\"},\"id\":{\"stringValue\":\"" + id + "\"}," +
                          "\"level\":{\"integerValue\":\"" + d.level + "\"},\"v\":{\"integerValue\":\"" + d.version + "\"}," +
                          "\"at\":{\"stringValue\":\"" + Clean(d.savedAt) + "\"}}}";
            string cond = cloudTime.Length > 0 ? "currentDocument.updateTime=" + UnityWebRequest.EscapeURL(cloudTime) : "currentDocument.exists=false";
            r = new Answer();
            yield return Send("PATCH", DocsUrl + Uid + "?" + cond + "&mask.fieldPaths=id", body, idToken, r);
        }
        working = false;
        if (!SignedIn) yield break;
        if (r.ok)
        {
            var doc = JsonUtility.FromJson<Doc>(r.text);
            cloudTime = doc != null && doc.updateTime != null ? doc.updateTime : "";
            lastSent = json;
            lastUpload = Now;
            quota = false;
            Say("Bulutda saqlangan: " + d.savedAt);
            yield break;
        }
        dirty = true;
        // orada boshqa telefon yozib qo'ygan: qaytadan solishtiriladi
        if (r.code == 409 || r.code == 404 || (r.code == 400 && r.error.Contains("base version")) || r.error.Contains("FAILED_PRECONDITION"))
        {
            synced = false;
            nextTry = Now + 3f;
            Say("Bulut tekshirilmoqda...");
            yield break;
        }
        Failed(r);
    }

    bool quota;

    void Failed(Answer r)
    {
        if (!SignedIn) return;
        quota = r.code == 429;
        nextTry = Now + (quota ? QuotaPause : RetryEvery);
        if (r.code == 401) idToken = "";
        if (r.offline) Say("Internet yo'q. O'yin telefonda saqlanyapti");
        else if (quota) Say("Bulut band. O'yin telefonda saqlanyapti");
        else { Say("Bulutga ulanib bo'lmadi (" + r.code + ")"); Debug.LogWarning("Bulut: " + r.code + " " + r.error); }
    }

    // ---------- bulutdagi o'yinni olish ----------
    void TakeCloud(string json, string id) { working = true; StartCoroutine(TakeRun(json, id)); }

    IEnumerator TakeRun(string json, string id)
    {
        // o'yin sahnasi ochilayotgan bo'lsa, tugashi kutiladi: yozish va qayta ochish bir vaqtda bo'lsin
        while (FindFirstObjectByType<LoadingScreen>() != null) yield return null;
        yield return null;
        working = false;
        try
        {
            // ehtiyot uchun telefondagi eski o'yin yonida qoladi
            if (File.Exists(SavePath)) File.Copy(SavePath, SavePath + ".old", true);
            string tmp = SavePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Copy(tmp, SavePath, true);
            File.Delete(tmp);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Bulutdagi o'yinni yozib bo'lmadi: " + e.Message);
            Say("Telefonga yozib bo'lmadi. Xotirani tekshiring", true);
            nextTry = Now + RetryEvery;
            yield break;
        }
        AddId(id);
        PlayerPrefs.DeleteKey("fb_wipe");
        lastSent = json;
        dirty = false;
        synced = true;
        Say("O'yiningiz bulutdan yuklandi", true);
        SaveSystem.Reload();
    }

    void ShowChoice(SaveData phone, SaveData cloud, string cloudJson, string cloudId)
    {
        if (choice != null) return;
        Say("Qaysi o'yinni davom ettirishni tanlang");
        var canvas = UiKit.MakeCanvas("CloudChoice", 950);
        PlateUi.Scale(canvas);
        choice = canvas.gameObject;
        DontDestroyOnLoad(choice);
        var back = UiKit.NewImage("Back", canvas.transform, new Color(0f, 0f, 0f, 0.75f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var sp = Resources.Load<Sprite>("Icons/ui/ui_medal_window");
        var win = UiKit.NewImage("Window", back.transform, sp != null ? Color.white : UiKit.PanelColor, sp);
        UiKit.PlaceFixed(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1408f, 880f));
        var t = UiKit.NewText("Title", win.transform, 44, TextAnchor.MiddleCenter);
        PlateUi.Area(t.rectTransform, 420, 66, 440, 74, 1280, 800);
        t.text = "Ikkita o'yin topildi";
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 20;
        t.resizeTextMaxSize = 44;

        Column(win.transform, 190, "Telefondagi o'yin", phone, "Shuni davom ettirish", () =>
        {
            CloseChoice();
            synced = true;              // cloudTime ma'lum: bulutdagisi ustiga yoziladi
            lastSent = "";
            StartCoroutine(Upload());
        });
        Column(win.transform, 660, "Bulutdagi o'yin", cloud, "Shuni davom ettirish", () =>
        {
            CloseChoice();
            TakeCloud(cloudJson, cloudId);
        });
        var n = UiKit.NewText("Note", win.transform, 30, TextAnchor.MiddleCenter);
        PlateUi.Area(n.rectTransform, 190, 540, 900, 60, 1280, 800);
        n.color = PlateUi.Accent;
        n.text = "Tanlanmagan o'yin o'rniga tanlangani yoziladi.";
    }

    void Column(Transform win, float x, string head, SaveData d, string btn, UnityEngine.Events.UnityAction act)
    {
        var h = UiKit.NewText("Head", win, 40, TextAnchor.MiddleCenter);
        PlateUi.Area(h.rectTransform, x, 225, 430, 60, 1280, 800);
        h.color = PlateUi.Accent;
        h.fontStyle = FontStyle.Bold;
        h.text = head;
        var i = UiKit.NewText("Info", win, 36, TextAnchor.UpperCenter);
        PlateUi.Area(i.rectTransform, x, 300, 430, 230, 1280, 800);
        i.color = PlateUi.Ink;
        i.text = d.level + "-daraja\n" + (Mathf.FloorToInt(d.days) + 1) + "-kun\n" + Mathf.RoundToInt(d.km) + " km yurilgan\n" + d.savedAt;
        var b = PlateUi.Button(win, btn, act, 34);
        PlateUi.Area(b.rectTransform, x == 190 ? 293 : 660, 632, 330, 92, 1280, 800);
    }

    void CloseChoice()
    {
        if (choice != null) Destroy(choice);
        choice = null;
    }

    // ---------- yordamchilar ----------
    static List<string> Ids() { return new List<string>(PlayerPrefs.GetString("fb_ids", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); }

    static void AddId(string id)
    {
        var l = Ids();
        l.Remove(id);
        l.Add(id);
        while (l.Count > 6) l.RemoveAt(0);
        PlayerPrefs.SetString("fb_ids", string.Join(",", l.ToArray()));
        PlayerPrefs.Save();
    }

    static string ReadLocal()
    {
        try { return File.Exists(SavePath) ? File.ReadAllText(SavePath) : null; }
        catch (Exception e) { Debug.LogWarning("Saqlash faylini o'qib bo'lmadi: " + e.Message); return null; }
    }

    static SaveData Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<SaveData>(json); }
        catch (Exception) { return null; }
    }

    static string Clean(string s) { return (s ?? "").Replace("\\", "").Replace("\"", ""); }

    public static string Pack(string s)
    {
        using (var ms = new MemoryStream())
        {
            using (var z = new GZipStream(ms, CompressionMode.Compress, true))
            {
                var b = Encoding.UTF8.GetBytes(s);
                z.Write(b, 0, b.Length);
            }
            return Convert.ToBase64String(ms.ToArray());
        }
    }

    public static string Unpack(string s)
    {
        try
        {
            using (var ms = new MemoryStream(Convert.FromBase64String(s ?? "")))
            using (var z = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(z, Encoding.UTF8)) return r.ReadToEnd();
        }
        catch (Exception e) { Debug.LogWarning("Bulutdagi o'yinni ochib bo'lmadi: " + e.Message); return null; }
    }

    class Answer
    {
        public bool ok, offline;
        public long code;
        public string text = "", error = "";
    }

    static IEnumerator Send(string method, string url, string body, string bearer, Answer res, bool form = false)
    {
        using (var q = new UnityWebRequest(url, method))
        {
            q.downloadHandler = new DownloadHandlerBuffer();
            q.timeout = 25;
            if (body != null)
            {
                q.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                q.SetRequestHeader("Content-Type", form ? "application/x-www-form-urlencoded" : "application/json");
            }
            if (bearer != null) q.SetRequestHeader("Authorization", "Bearer " + bearer);
            q.SetRequestHeader("X-Android-Package", Package);
            q.SetRequestHeader("X-Android-Cert", CertSha1);
            yield return q.SendWebRequest();
            res.code = q.responseCode;
            res.text = q.downloadHandler.text ?? "";
            res.offline = q.result == UnityWebRequest.Result.ConnectionError;
            res.ok = q.result == UnityWebRequest.Result.Success;
            if (!res.ok)
            {
                ErrReply e = null;
                try { e = JsonUtility.FromJson<ErrReply>(res.text); } catch (Exception) { }
                res.error = e != null && e.error != null && !string.IsNullOrEmpty(e.error.message) ? e.error.message + " " + e.error.status : (q.error ?? "");
            }
        }
    }

    // server javoblari (JsonUtility uchun nomlari aynan shunday)
    [Serializable] class IdpReply { public string idToken; public string refreshToken; public string expiresIn; public string localId; public string email; }
    [Serializable] class TokenReply { public string id_token; public string refresh_token; public string expires_in; }
    [Serializable] class ErrBody { public string message; public string status; }
    [Serializable] class ErrReply { public ErrBody error; }
    [Serializable] class Val { public string stringValue; public string integerValue; }
    [Serializable] class DocFields { public Val data; public Val id; public Val level; public Val v; public Val at; }
    [Serializable] class Doc { public string name; public DocFields fields; public string updateTime; }
}
