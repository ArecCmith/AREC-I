using UnityEngine;

[RequireComponent(typeof(Camera))]
public class MapCameraController : MonoBehaviour
{
    public float minSize = 2f;
    public float maxSize = 32f;
    public Vector2 worldMin = new Vector2(-30f, -30f);   // Map Quad ulanmagan bo'lsa ishlatiladi
    public Vector2 worldMax = new Vector2(30f, 30f);

    [Header("Xarita chegarasi")]
    public Transform mapQuad;      // BiomeGround: ko'rinish xaritadan tashqariga chiqmaydi
    public float topLat = 90f;     // ko'rinishning yuqori chegarasi (dunyo xaritasida 84)

    Camera cam;
    Vector3 lastMouse;
    bool dragBlocked;
    bool pinchBlocked;

    public bool followPlayer = true;   // yurganda o'yinchi doim ekran markazida
    TravelController travel;

    void Awake()
    {
        cam = GetComponent<Camera>();
        cam.orthographic = true;
    }

    void Update()
    {
        if (Input.touchCount >= 2) HandlePinch();
        else if (Input.touchCount == 1) HandleTouchDrag();
        else HandleMouse();
        ClampPosition();
    }

    // surish va kattalashtirishdan keyin ishlaydi: yurish paytida kamera o'yinchida qoladi
    void LateUpdate()
    {
        if (!followPlayer) return;
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (travel == null || !travel.IsMoving) return;
        var p = travel.MarkerPos;
        transform.position = new Vector3(p.x, p.y, transform.position.z);
        ClampPosition();
    }

    void Move(Vector2 screenDelta)
    {
        float unitsPerPixel = 2f * cam.orthographicSize / Screen.height;
        transform.position += new Vector3(-screenDelta.x, -screenDelta.y, 0f) * unitsPerPixel;
    }

    void ZoomAt(Vector2 screenPoint, float factor)
    {
        Vector3 before = cam.ScreenToWorldPoint(screenPoint);
        cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * factor, minSize, maxSize);
        Vector3 after = cam.ScreenToWorldPoint(screenPoint);
        transform.position += before - after;
    }

    void HandleMouse()
    {
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f && !UiBlocker.IsOver(Input.mousePosition))
            ZoomAt(Input.mousePosition, Mathf.Pow(0.88f, scroll));

        if (Input.GetMouseButtonDown(0))
        {
            lastMouse = Input.mousePosition;
            dragBlocked = UiBlocker.IsOver(Input.mousePosition);
        }
        if (Input.GetMouseButton(0) && !dragBlocked)
        {
            Vector3 d = Input.mousePosition - lastMouse;
            Move(d);
        }
        lastMouse = Input.mousePosition;
    }

    void HandleTouchDrag()
    {
        Touch t = Input.GetTouch(0);
        if (t.phase == TouchPhase.Began) dragBlocked = UiBlocker.IsOver(t.position);
        if (t.phase == TouchPhase.Moved && !dragBlocked) Move(t.deltaPosition);
    }

    void HandlePinch()
    {
        Touch t0 = Input.GetTouch(0);
        Touch t1 = Input.GetTouch(1);
        if (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began)
            pinchBlocked = UiBlocker.IsOver(t0.position) || UiBlocker.IsOver(t1.position);
        if (pinchBlocked) return;

        Vector2 prev0 = t0.position - t0.deltaPosition;
        Vector2 prev1 = t1.position - t1.deltaPosition;
        float prevDist = (prev0 - prev1).magnitude;
        float dist = (t0.position - t1.position).magnitude;
        if (dist < 1f || prevDist < 1f) return;
        ZoomAt((t0.position + t1.position) * 0.5f, prevDist / dist);
    }

    void ClampPosition()
    {
        Vector3 p = transform.position;
        if (mapQuad == null)
        {
            p.x = Mathf.Clamp(p.x, worldMin.x, worldMax.x);
            p.y = Mathf.Clamp(p.y, worldMin.y, worldMax.y);
            transform.position = p;
            return;
        }

        Vector3 s = mapQuad.lossyScale;
        float left = mapQuad.position.x - s.x * 0.5f, right = mapQuad.position.x + s.x * 0.5f;
        float bottom = mapQuad.position.y - s.y * 0.5f;
        float top = mapQuad.position.y + Mathf.Clamp(topLat, -90f, 90f) / 180f * s.y;

        // ko'rinish ruxsat etilgan hududdan katta bo'lmasin
        float lim = Mathf.Min((top - bottom) * 0.5f, (right - left) * 0.5f / Mathf.Max(0.1f, cam.aspect));
        if (cam.orthographicSize > lim) cam.orthographicSize = lim;

        float half = cam.orthographicSize;
        float halfW = half * cam.aspect;
        p.x = Mathf.Clamp(p.x, left + halfW, right - halfW);
        p.y = Mathf.Clamp(p.y, bottom + half, top - half);
        transform.position = p;
    }
}