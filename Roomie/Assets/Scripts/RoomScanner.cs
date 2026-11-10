using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

// Модуль «Сканирование комнаты»: берёт скан комнаты из настроек Quest (Space Setup) через AR Foundation:
// плоскости (пол, стены, столы, диваны) и объёмы мебели (кровать, шкаф, растение…).
// Отдаёт панде высоту пола, свободные точки на полу и «интересные места» у мебели.
public class RoomScanner : MonoBehaviour
{
    public class Place
    {
        public string Label;      // Table, Couch, Bed…
        public string Name;       // по-русски, для интерфейса
        public Vector3 Spot;      // точка на полу рядом с мебелью
        public Vector3 LookAt;    // куда смотреть, стоя в этой точке
    }

    [SerializeField] private Transform head;            // камера игрока
    [SerializeField] private float waitForScan = 8f;    // сколько секунд ждём скан, потом «виртуальный пол»
    [SerializeField] private float fallbackRadius = 1.5f;

    public bool Ready { get; private set; }
    public bool HasRoom { get; private set; }
    public float FloorY { get; private set; }
    public readonly List<Place> Places = new List<Place>();
    public event Action RoomReady;

    private ARPlaneManager _planes;
    private ARBoundingBoxManager _boxes;
    private ARPlane _floor;
    private float _timer;

    private void Start()
    {
        _planes = FindFirstObjectByType<ARPlaneManager>(FindObjectsInactive.Include);
        _boxes = FindFirstObjectByType<ARBoundingBoxManager>(FindObjectsInactive.Include);
        if (_planes != null) { _planes.gameObject.SetActive(true); _planes.enabled = true; }
        if (_boxes != null) { _boxes.gameObject.SetActive(true); _boxes.enabled = true; }
    }

    private void Update()
    {
        _timer += Time.deltaTime;
        if (!Ready)
        {
            if (FindFloor()) { HasRoom = true; CollectPlaces(); Finish(); }
            else if (_timer > waitForScan) { FloorY = 0f; HasRoom = false; Finish(); }   // 0 — пол в режиме Floor
            return;
        }
        // Мебель может подгрузиться позже пола — раз в 2 секунды обновляем список мест
        if (HasRoom && _timer > 2f) { _timer = 0f; CollectPlaces(); }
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

    private void CollectPlaces()
    {
        Places.Clear();
        var seen = new HashSet<string>();
        Vector3 center = Flat(_floor.transform.TransformPoint(new Vector3(_floor.centerInPlaneSpace.x, 0f, _floor.centerInPlaneSpace.y)));

        if (_boxes != null)
            foreach (var box in _boxes.trackables)
            {
                string label = BoxLabel(box.classifications);
                if (label == null || !seen.Add(label)) continue;
                float size = Mathf.Max(box.size.x, box.size.z) * 0.5f;
                AddPlace(label, box.transform.position, size, center);
            }

        if (_planes != null)
            foreach (var plane in _planes.trackables)
            {
                string label = PlaneLabel(plane.classifications);
                if (label == null || !seen.Add(label)) continue;
                float size = Mathf.Max(plane.extents.x, plane.extents.y);
                AddPlace(label, plane.transform.position, size, center);
            }
    }

    private void AddPlace(string label, Vector3 position, float size, Vector3 roomCenter)
    {
        Vector3 pos = Flat(position);
        Vector3 toCenter = roomCenter - pos;
        Vector3 dir = toCenter.sqrMagnitude > 0.01f ? toCenter.normalized : Vector3.forward;
        Vector3 spot = pos + dir * (size + 0.35f);
        spot.y = FloorY;
        Places.Add(new Place { Label = label, Name = RussianName(label), Spot = spot, LookAt = new Vector3(pos.x, FloorY, pos.z) });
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
            if (HasRoom)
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
            if (d < minDistance || d > maxDistance || !IsInside(p)) continue;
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
