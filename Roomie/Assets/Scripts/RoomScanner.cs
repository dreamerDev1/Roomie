using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

// Модуль «Сканирование комнаты»: берёт скан комнаты из настроек Quest (Space Setup) через AR Foundation:
// плоскости (пол, стены, столы, диваны) и объёмы мебели (кровать, шкаф, растение…).
// Отдаёт панде высоту пола, свободные точки на полу и «интересные места» у мебели.
// Если Quest скан не отдаёт, мебель можно отметить вручную (левый контроллер на столе + курок) —
// отметки сохраняются и работают так же, как мебель из скана.
public class RoomScanner : MonoBehaviour
{
    public class Place
    {
        public string Label;      // Table, Couch, Bed…
        public string Name;       // по-русски, для интерфейса
        public Vector3 Spot;      // точка на полу рядом с мебелью
        public Vector3 LookAt;    // куда смотреть, стоя в этой точке
        public bool CanJump;      // низкая мебель (кровать, диван, стол, стул) — можно запрыгнуть
        public Vector3 Top;       // точка на верхней поверхности, куда панда приземляется
    }

    [SerializeField] private Transform head;            // камера игрока
    [SerializeField] private float waitForScan = 8f;    // сколько секунд ждём скан, потом «виртуальный пол»
    [SerializeField] private float fallbackRadius = 1.5f;
    [SerializeField] private float askSpaceSetupAfter = 5f;   // пола в скане нет столько секунд — просим Quest открыть Space Setup

    public bool Ready { get; private set; }
    public bool HasRoom { get; private set; }
    public float FloorY { get; private set; }
    public readonly List<Place> Places = new List<Place>();
    public event Action RoomReady;

    private ARPlaneManager _planes;
    private ARBoundingBoxManager _boxes;
    private ARPlane _floor;
    private float _timer;
    private bool _scanning;       // сканеры включены (разрешение получено)
    private bool _asked, _askedSpaceSetup, _rescan;
    private readonly HashSet<string> _logged = new HashSet<string>();

    // Ручные отметки мебели: точки на верхней поверхности стола / кровати
    private readonly List<Vector3> _marks = new List<Vector3>();
    public IReadOnlyList<Vector3> Marks => _marks;
    private const string MarksKey = "roomie_marks";
    private const string SetupKey = "roomie_asked_setup";

    // Без этого разрешения Quest не отдаёт скан комнаты (пол, стены, мебель)
    private const string ScenePermission = "com.oculus.permission.USE_SCENE";

    private void Start()
    {
        _planes = FindFirstObjectByType<ARPlaneManager>(FindObjectsInactive.Include);
        _boxes = FindFirstObjectByType<ARBoundingBoxManager>(FindObjectsInactive.Include);
        // Сканеры включаем только ПОСЛЕ разрешения: если включить раньше, Quest ничего не вернёт
        if (_planes != null) _planes.enabled = false;
        if (_boxes != null) _boxes.enabled = false;
        LoadMarks();
        _askedSpaceSetup = PlayerPrefs.GetInt(SetupKey, 0) == 1;   // Space Setup предлагаем только при первом запуске
    }

    private void Update()
    {
        _timer += Time.deltaTime;

        if (!_scanning)
        {
            if (HasScenePermission()) StartScanners();
            else if (!_asked && _timer > 2f) { _asked = true; RequestScenePermission(); }
        }

        // Пол нашёлся — даже если панда уже гуляет по «виртуальному полу», переходим на настоящий
        if (_scanning && !HasRoom && FindFloor())
        {
            HasRoom = true;
            RefreshPlaces();
            if (Ready) Debug.Log($"[Roomie] Скан комнаты появился: пол {FloorY:F2}, мест у мебели {Places.Count}");
            else Finish();
            return;
        }

        // Комната ещё не отсканирована — один раз (за всё время) просим Quest открыть Space Setup
        if (_scanning && !HasRoom && !_askedSpaceSetup && _timer > askSpaceSetupAfter)
        {
            _askedSpaceSetup = true;
            PlayerPrefs.SetInt(SetupKey, 1);
            PlayerPrefs.Save();
            RequestSpaceSetup();
        }

        if (!Ready)
        {
            if (_timer > waitForScan) { FloorY = 0f; RefreshPlaces(); Finish(); }   // скана пока нет: 0 — пол в режиме Floor, но ищем дальше
            return;
        }
        // Мебель может подгрузиться позже пола — раз в 2 секунды обновляем список мест
        if (HasRoom && _timer > 2f) { _timer = 0f; RefreshPlaces(); }
    }

    private void StartScanners()
    {
        _scanning = true;
        _timer = 0f;
        if (_planes != null) { _planes.gameObject.SetActive(true); _planes.enabled = true; }
        if (_boxes != null) { _boxes.gameObject.SetActive(true); _boxes.enabled = true; }
        Debug.Log("[Roomie] Разрешение на скан комнаты есть, ищем пол и мебель");
    }

    // Кнопка «Скан комнаты» на панели: открыть Space Setup в любой момент
    public void ScanRoom()
    {
        _askedSpaceSetup = true;
        _rescan = true;
        RequestSpaceSetup();
    }

    // Вернулись в игру после Space Setup — перезапускаем сканеры, чтобы они подхватили новый скан
    private void OnApplicationFocus(bool focus)
    {
        if (!focus || !_scanning) return;
        if (!_rescan && !(_askedSpaceSetup && !HasRoom)) return;
        _rescan = false;
        if (_planes != null) { _planes.enabled = false; _planes.enabled = true; }
        if (_boxes != null) { _boxes.enabled = false; _boxes.enabled = true; }
    }

    private static void RequestSpaceSetup()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var session = FindFirstObjectByType<ARSession>();
        if (session != null && session.subsystem is MetaOpenXRSessionSubsystem meta)
            Debug.Log("[Roomie] Просим Quest открыть Space Setup: " + (meta.TryRequestSceneCapture() ? "открыт" : "не удалось"));
#endif
    }

    private static bool HasScenePermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission);
#else
        return true;
#endif
    }

    private static void RequestScenePermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        UnityEngine.Android.Permission.RequestUserPermission(ScenePermission);
#endif
    }

    private bool FindFloor()
    {
        if (_planes == null) return false;
        ARPlane best = null;
        foreach (var plane in _planes.trackables)
        {
            if ((plane.classifications & PlaneClassifications.Floor) == 0) continue;
            if (best == null || plane.size.x * plane.size.y > best.size.x * best.size.y) best = plane;
        }
        if (best == null) return false;
        _floor = best;
        FloorY = best.transform.position.y;
        return true;
    }

    // Места = мебель из скана (если есть) + ручные отметки
    private void RefreshPlaces()
    {
        Places.Clear();
        if (HasRoom) CollectPlaces();
        foreach (var m in _marks) AddMark(m);
    }

    private void CollectPlaces()
    {
        if (_floor == null) { HasRoom = false; return; }   // пол пропал из скана — поищем заново
        Places.Clear();
        var seen = new HashSet<string>();
        Vector3 center = Flat(_floor.transform.TransformPoint(new Vector3(_floor.centerInPlaneSpace.x, 0f, _floor.centerInPlaneSpace.y)));

        // Высота сиденья / столешницы: у Quest это горизонтальная плоскость с той же меткой
        var surfaceY = new Dictionary<string, float>();
        if (_planes != null)
            foreach (var plane in _planes.trackables)
            {
                string label = PlaneLabel(plane.classifications);
                if (label != null && plane.alignment == PlaneAlignment.HorizontalUp) surfaceY[label] = plane.transform.position.y;
            }

        if (_boxes != null)
            foreach (var box in _boxes.trackables)
            {
                string label = BoxLabel(box.classifications);
                if (label == null || !seen.Add(label)) continue;
                float size = Mathf.Max(box.size.x, box.size.z) * 0.5f;
                float inner = Mathf.Min(box.size.x, box.size.z) * 0.5f;
                // Верх мебели: плоскость сиденья, если есть; иначе мебель стоит на полу, и верх = пол + высота
                // (у дивана высота объёма — со спинкой, поэтому берём чуть больше половины)
                float topY = surfaceY.TryGetValue(label, out float y) ? y
                    : FloorY + box.size.y * (label == "Couch" ? 0.55f : 1f);
                AddPlace(label, box.transform.position, size, center, topY, inner);
            }

        if (_planes != null)
            foreach (var plane in _planes.trackables)
            {
                string label = PlaneLabel(plane.classifications);
                if (label == null || !seen.Add(label)) continue;
                float size = Mathf.Max(plane.extents.x, plane.extents.y);
                float inner = Mathf.Min(plane.extents.x, plane.extents.y);
                AddPlace(label, plane.transform.position, size, center, plane.transform.position.y, inner);
            }
    }

    private void AddPlace(string label, Vector3 position, float size, Vector3 roomCenter, float topY, float inner)
    {
        Vector3 pos = Flat(position);
        Vector3 toCenter = roomCenter - pos;
        Vector3 dir = toCenter.sqrMagnitude > 0.01f ? toCenter.normalized : Vector3.forward;
        Vector3 spot = pos + dir * (size + 0.35f);
        spot.y = FloorY;
        // Запрыгнуть можно на кровать, диван, стол или стул высотой 20–90 см; приземляется у края, ближе к панде
        float height = topY - FloorY;
        bool canJump = (label == "Bed" || label == "Couch" || label == "Table" || label == "Chair") && height > 0.2f && height < 1.0f;
        Vector3 top = pos + dir * Mathf.Max(0f, inner - 0.25f);
        top.y = topY;
        Places.Add(new Place { Label = label, Name = RussianName(label), Spot = spot, LookAt = new Vector3(pos.x, FloorY, pos.z),
                               CanJump = canJump, Top = top });
        if (_logged.Add(label)) Debug.Log($"[Roomie] Мебель: {RussianName(label)}, высота {height:F2} м, {(canJump ? "можно запрыгнуть" : "не запрыгнуть")}");
    }

    // Ручная отметка → место для панды: низкое (до 60 см) — кровать/диван, там можно спать; выше — стол
    private void AddMark(Vector3 m)
    {
        float height = m.y - FloorY;
        bool low = height < 0.6f;
        Vector3 dir = -Flat(m);   // встаём со стороны центра игровой зоны
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;
        Vector3 spot = Flat(m) + dir * 0.55f;
        spot.y = FloorY;
        Places.Add(new Place { Label = low ? "Bed" : "Table", Name = low ? "Кровать или диван" : "Стол",
                               Spot = spot, LookAt = new Vector3(m.x, FloorY, m.z),
                               CanJump = height > 0.2f && height < 1.0f, Top = m });
    }

    // Отметить мебель в точке p (верх стола/кровати). Рядом уже есть отметка — убираем её.
    public bool ToggleMark(Vector3 p)
    {
        int near = _marks.FindIndex(m => Vector3.Distance(Flat(m), Flat(p)) < 0.4f);
        if (near >= 0)
        {
            _marks.RemoveAt(near);
            Debug.Log("[Roomie] Отметка мебели убрана");
        }
        else
        {
            float height = p.y - FloorY;
            if (height < 0.15f) return false;   // это пол, а не мебель
            _marks.Add(p);
            Debug.Log($"[Roomie] Отмечена мебель: высота {height:F2} м");
        }
        SaveMarks();
        RefreshPlaces();
        return true;
    }

    private void LoadMarks()
    {
        foreach (var item in PlayerPrefs.GetString(MarksKey, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var v = item.Split(',');
            if (v.Length == 3 && float.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                              && float.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                              && float.TryParse(v[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                _marks.Add(new Vector3(x, y, z));
        }
    }

    private void SaveMarks()
    {
        var parts = _marks.ConvertAll(m => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", m.x, m.y, m.z));
        PlayerPrefs.SetString(MarksKey, string.Join(";", parts));
        PlayerPrefs.Save();
    }

    // Точка внутри мебели (ручные отметки и объёмы мебели из скана Quest) — туда панда не ходит
    public bool InFurniture(Vector3 p, float margin)
    {
        foreach (var m in _marks)
            if (Vector3.Distance(Flat(m), Flat(p)) < 0.3f + margin) return true;
        if (!HasRoom || _boxes == null) return false;
        foreach (var box in _boxes.trackables)
        {
            string label = BoxLabel(box.classifications);
            if (label == "Screen" || label == "Lamp" || label == "Laptop") continue;   // телевизор на стене, лампа, ноутбук на столе
            Vector3 local = box.transform.InverseTransformPoint(p);
            if (Mathf.Abs(local.x) < box.size.x * 0.5f + margin && Mathf.Abs(local.z) < box.size.z * 0.5f + margin) return true;
        }
        return false;
    }

    private void Finish()
    {
        Ready = true;
        _timer = 0f;
        Debug.Log($"[Roomie] Комната готова: скан {(HasRoom ? "есть" : "нет")}, пол {FloorY:F2}, мест у мебели {Places.Count}");
        RoomReady?.Invoke();
    }

    // Случайная свободная точка на полу
    public Vector3 RandomFloorPoint(Vector3 from, float minDistance, float maxDistance)
    {
        for (int i = 0; i < 30; i++)
        {
            Vector3 p;
            if (HasRoom && _floor != null)
            {
                Vector2 c = _floor.centerInPlaneSpace;
                Vector2 e = _floor.extents;
                var local = new Vector3(c.x + UnityEngine.Random.Range(-e.x, e.x), 0f, c.y + UnityEngine.Random.Range(-e.y, e.y));
                p = _floor.transform.TransformPoint(local);
            }
            else
            {
                Vector2 c = UnityEngine.Random.insideUnitCircle * fallbackRadius;
                Vector3 h = head != null ? head.position : Vector3.zero;
                p = new Vector3(h.x + c.x, 0f, h.z + c.y);
            }
            p.y = FloorY;
            float d = Vector3.Distance(Flat(from), Flat(p));
            if (d < minDistance || d > maxDistance || !IsInside(p) || InFurniture(p, 0.15f)) continue;
            // Не внутри мебели
            if (Physics.CheckSphere(p + Vector3.up * 0.25f, 0.15f, ~0, QueryTriggerInteraction.Ignore)) continue;
            return p;
        }
        return new Vector3(from.x, FloorY, from.z);
    }

    // Точка внутри контура пола
    public bool IsInside(Vector3 p)
    {
        if (!HasRoom || _floor == null) return true;
        Vector3 local = _floor.transform.InverseTransformPoint(p);
        var poly = _floor.boundary;
        if (!poly.IsCreated || poly.Length < 3) return true;
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.y > local.z) != (b.y > local.z) &&
                local.x < (b.x - a.x) * (local.z - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    // Точка на полу перед игроком — сюда панда приходит, когда её зовут
    public Vector3 PointNearPlayer(float distance)
    {
        Vector3 h = head != null ? head.position : Vector3.zero;
        Vector3 f = head != null ? Flat(head.forward) : Vector3.forward;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        Vector3 p = new Vector3(h.x, FloorY, h.z) + f.normalized * distance;
        return IsInside(p) ? p : new Vector3(h.x, FloorY, h.z);
    }

    private static string BoxLabel(BoundingBoxClassifications c)
    {
        if ((c & BoundingBoxClassifications.Bed) != 0) return "Bed";
        if ((c & BoundingBoxClassifications.Couch) != 0) return "Couch";
        if ((c & BoundingBoxClassifications.Table) != 0) return "Table";
        if ((c & BoundingBoxClassifications.Chair) != 0) return "Chair";
        if ((c & BoundingBoxClassifications.Storage) != 0) return "Storage";
        if ((c & BoundingBoxClassifications.Screen) != 0) return "Screen";
        if ((c & BoundingBoxClassifications.Plant) != 0) return "Plant";
        if ((c & BoundingBoxClassifications.Lamp) != 0) return "Lamp";
        if ((c & BoundingBoxClassifications.Laptop) != 0) return "Laptop";
        if ((c & BoundingBoxClassifications.Refrigerator) != 0) return "Refrigerator";
        return null;
    }

    private static string PlaneLabel(PlaneClassifications c)
    {
        if ((c & PlaneClassifications.Table) != 0) return "Table";
        if ((c & PlaneClassifications.Couch) != 0) return "Couch";
        if ((c & PlaneClassifications.Seat) != 0) return "Chair";
        if ((c & PlaneClassifications.DoorFrame) != 0) return "Door";
        if ((c & PlaneClassifications.WindowFrame) != 0) return "Window";
        return null;
    }

    public static string RussianName(string label)
    {
        switch (label)
        {
            case "Bed": return "Кровать";
            case "Couch": return "Диван";
            case "Table": return "Стол";
            case "Chair": return "Стул";
            case "Storage": return "Шкаф";
            case "Screen": return "Экран";
            case "Plant": return "Растение";
            case "Lamp": return "Лампа";
            case "Laptop": return "Ноутбук";
            case "Refrigerator": return "Холодильник";
            case "Door": return "Дверь";
            case "Window": return "Окно";
            default: return label;
        }
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
