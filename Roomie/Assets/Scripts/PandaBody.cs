using UnityEngine;

// Поза и походка панды без готовых анимаций: кости скелета Bip001 поворачиваются кодом каждый кадр.
// - На четырёх лапах: тело наклоняется вперёд, задние лапы и голова поворачиваются обратно, передние смотрят в пол.
// - Шаг как у настоящей малой панды: задняя лапа, затем передняя с той же стороны, потом другая сторона
//   (порядок «ЛЗ → ЛП → ПЗ → ПП», так ходят малые панды по земле).
// - Встать на задние лапы: просто убираем наклон (модель изначально стоит).
// - Сесть и есть: бёдра вперёд, тело опускается на пол, передние лапы держат стебель бамбука.
// - Спать клубком: лёжа на животе, лапы поджаты, спина дугой, голова лежит на хвосте, хвост обнимает тело.
// Сначала PandaFace делает милое лицо, затем здесь ставится поза, в конце тело «опускается» на пол.
[DefaultExecutionOrder(100)]
public class PandaBody : MonoBehaviour
{
    [Header("Поза на четырёх лапах")]
    [SerializeField] private float bodyPitch = 87f;     // наклон корпуса вперёд, градусов
    [SerializeField] private float stepAngle = 22f;     // размах шага
    [SerializeField] private float stepLift = 28f;      // насколько сгибается лапа, когда её переносят
    [SerializeField] private float blendSpeed = 2.5f;   // как быстро меняется поза (в долях за секунду)

    [Header("Сон клубком")]
    [SerializeField] private float curlAngle = 32f;     // изгиб спины вбок на каждый позвонок, градусов
    [SerializeField] private float tailWrap = 50f;      // насколько хвост заворачивается вокруг тела (на каждый сегмент)

    [Header("Бамбук в лапах")]
    [SerializeField] private Transform heldFood;

    // Что телу делать — задаёт PandaBrain (значения 0..1, переходы плавные)
    [HideInInspector] public float quad = 1f;      // 1 — на четырёх лапах, 0 — стоит на задних
    [HideInInspector] public float sit;            // сидит
    [HideInInspector] public float armsUp;         // тянет лапки вперёд (стоя)
    [HideInInspector] public float headDown;       // нюхает пол
    [HideInInspector] public float chew;           // жуёт
    [HideInInspector] public float tailWag;        // виляет хвостом
    [HideInInspector] public float hold;           // держит бамбук
    [HideInInspector] public float foodLeft = 1f;  // сколько осталось бамбука в лапах
    [HideInInspector] public float curl;           // спит клубком
    [HideInInspector] public float speed;          // скорость ходьбы, м/с
    [HideInInspector] public bool grounded = true; // ставить на пол

    private class Bone
    {
        public Transform t;
        public Vector3 pos;
        public Quaternion rot;
        public void Reset() { t.localPosition = pos; t.localRotation = rot; }
    }

    private Transform _visual;
    private PandaFace _face;
    private Bone _hips, _neck, _tail, _handL, _handR, _thighL, _thighR, _calfL, _calfR;
    private Bone _spine, _spine1, _tail1, _tail2;
    private Bone[] _own;
    private Transform _head, _armL, _armR, _foreL, _foreR, _footL, _footR, _fingerL, _fingerR;
    private float _hipHeight, _footClear, _q, _s, _a, _d, _c, _w, _h, _z, _gait, _phase;

    private void Start()
    {
        _visual = transform.Find("Visual") ?? transform;
        _face = GetComponent<PandaFace>();
        if (_face != null) _face.drivenByBody = true;

        _hips = Own("Bip001"); _neck = Own("Bip001_Neck"); _tail = Own("Bip001_Tail");
        _thighL = Own("Bip001_L_Thigh"); _thighR = Own("Bip001_R_Thigh");
        _calfL = Own("Bip001_L_Calf"); _calfR = Own("Bip001_R_Calf");
        _handL = Own("Bip001_L_Hand"); _handR = Own("Bip001_R_Hand");
        _spine = Own("Bip001_Spine"); _spine1 = Own("Bip001_Spine1");
        _tail1 = Own("Bip001_Tail1"); _tail2 = Own("Bip001_Tail2");
        _own = new[] { _hips, _neck, _tail, _thighL, _thighR, _calfL, _calfR, _handL, _handR, _spine, _spine1, _tail1, _tail2 };

        _head = Find("Bip001_Head");
        _armL = Find("Bip001_L_UpperArm"); _armR = Find("Bip001_R_UpperArm");
        _foreL = Find("Bip001_L_Forearm"); _foreR = Find("Bip001_R_Forearm");
        _footL = Find("Bip001_L_Foot"); _footR = Find("Bip001_R_Foot");
        _fingerL = Find("Bip001_L_Finger1"); _fingerR = Find("Bip001_R_Finger1");

        if (_hips == null || _thighL == null || _armL == null || _footL == null || _fingerL == null)
        {
            Debug.LogWarning("[Roomie] PandaBody: у модели нет нужных костей Bip001 — позу не меняем");
            if (_face != null) _face.drivenByBody = false;
            enabled = false;
            return;
        }
        _hipHeight = Height(_hips.t.position);
        _footClear = Mathf.Min(Height(_footL.position), Height(_footR.position));
        _q = quad; _s = sit;
        if (heldFood != null) heldFood.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        float k = Time.deltaTime * blendSpeed;
        _q = Mathf.MoveTowards(_q, quad, k);
        _s = Mathf.MoveTowards(_s, sit, k);
        _a = Mathf.MoveTowards(_a, armsUp, k);
        _d = Mathf.MoveTowards(_d, headDown, k);
        _c = Mathf.MoveTowards(_c, chew, k * 2f);
        _w = Mathf.MoveTowards(_w, tailWag, k * 2f);
        _h = Mathf.MoveTowards(_h, hold, k * 2f);
        _z = Mathf.MoveTowards(_z, curl, k * 0.6f);   // в клубок сворачивается не спеша
        _gait = Mathf.MoveTowards(_gait, Mathf.Clamp01(speed / 0.15f), Time.deltaTime * 4f);

        // Частота шагов под скорость: за время опоры лапа проходит назад 2·L·sin(размаха)
        float legLength = _hipHeight - _footClear;
        float stride = 2f * legLength * Mathf.Sin(stepAngle * Mathf.Deg2Rad) / 0.6f;
        if (stride > 0.001f) _phase = Mathf.Repeat(_phase + Time.deltaTime * Mathf.Min(speed / stride, 3.5f), 1f);

        if (debugPose)
        {
            _q = _dq; _s = _ds; _a = _da; _gait = _dg; _phase = _dp; _h = _dh; _z = _dz;
            _d = _c = _w = 0f;
            foodLeft = 1f;
            grounded = true;
        }
        Pose();
    }

    // Зафиксировать позу (для снимков из редактора): пока debugPose включён, PandaBrain на позу не влияет
    [HideInInspector] public bool debugPose;
    private float _dq, _ds, _da, _dg, _dp, _dh, _dz;

    public void PoseNow(float q, float s, float a, float gait, float phase, float h, float z = 0f)
    {
        debugPose = true;
        _dq = q; _ds = s; _da = a; _dg = gait; _dp = phase; _dh = h; _dz = z;
    }

    private void Pose()
    {
        foreach (var b in _own) b?.Reset();
        if (_face != null) { _face.eyesClosed = _z > 0.5f; _face.Apply(); }   // лицо, голова, опущенные руки

        Vector3 up = _visual.up, fwd = _visual.forward, right = _visual.right;
        float t = Time.time;

        // ---------- На четырёх лапах ----------
        float p = bodyPitch * _q;
        Rotate(_hips.t, Pitch(p, right));
        Leg(_thighL.t, _calfL.t, -p, 0.00f, right);     // ЛЗ
        Leg(_thighR.t, _calfR.t, -p, 0.50f, right);     // ПЗ
        Rotate(_neck.t, Pitch(-p * 0.35f, right));
        if (_tail != null) Rotate(_tail.t, Pitch(-p * 0.6f, right));

        if (_q > 0.001f)
        {
            Arm(_armL, _foreL, _handL.t, _fingerL, 0.25f, up, fwd, right);   // ЛП
            Arm(_armR, _foreR, _handR.t, _fingerR, 0.75f, up, fwd, right);   // ПП
        }

        // ---------- Сидит ----------
        if (_s > 0.001f)
        {
            Rotate(_thighL.t, Pitch(-75f * _s, right)); Rotate(_thighR.t, Pitch(-75f * _s, right));
            Rotate(_calfL.t, Pitch(25f * _s, right)); Rotate(_calfR.t, Pitch(25f * _s, right));
            Rotate(_hips.t, Pitch(-8f * _s, right));
            HoldArms(_armL, _foreL, Side(_armL) * right, up, fwd, _s);
            HoldArms(_armR, _foreR, Side(_armR) * right, up, fwd, _s);
        }

        // ---------- Стоит и тянет лапки ----------
        float reach = _a * (1f - _q) * (1f - _s);
        if (reach > 0.001f)
        {
            foreach (var (arm, fore) in new[] { (_armL, _foreL), (_armR, _foreR) })
            {
                Vector3 outward = Side(arm) * right;
                Aim(arm, fore, outward * 0.45f + fwd + up * 0.25f, reach);
                Aim(fore, fore == _foreL ? _handL.t : _handR.t, outward * 0.2f + fwd + up * 0.6f, reach);
            }
        }

        // ---------- Спит клубком ----------
        if (_z > 0.001f)
        {
            // лапы поджаты под живот
            Rotate(_thighL.t, Pitch(-70f * _z, right)); Rotate(_thighR.t, Pitch(-70f * _z, right));
            Rotate(_calfL.t, Pitch(120f * _z, right)); Rotate(_calfR.t, Pitch(120f * _z, right));
            foreach (var (arm, fore, hand) in new[] { (_armL, _foreL, _handL.t), (_armR, _foreR, _handR.t) })
            {
                Vector3 outward = Side(arm) * right;
                Aim(arm, fore, fwd * 0.6f - up * 0.5f + outward * 0.1f, _z);
                Aim(fore, hand, fwd - up * 0.1f - outward * 0.25f, _z);
            }
            // спина дугой вбок, голова заворачивается к хвосту
            Quaternion bend = Quaternion.AngleAxis(curlAngle * _z, up);
            Rotate(_spine?.t, bend);
            Rotate(_spine1?.t, bend);
            Rotate(_neck.t, Quaternion.AngleAxis(curlAngle * 1.3f * _z, up));
            // хвост ложится на пол и обнимает тело с той же стороны, куда смотрит голова
            Quaternion wrap = Quaternion.AngleAxis(-tailWrap * _z, up);
            Rotate(_tail?.t, Pitch(-55f * _z, right) * wrap);   // вниз, к полу
            Rotate(_tail1?.t, wrap);
            Rotate(_tail2?.t, wrap);
        }

        // ---------- Голова и хвост ----------
        float nod = _z * 35f + _d * (25f + Mathf.Sin(t * 5f) * 6f) + _c * (10f + Mathf.Sin(t * 11f) * 5f) + _s * 15f - (1f - _q) * (1f - _s) * 10f * _a;
        Vector3 headRight = Quaternion.AngleAxis(curlAngle * 3.3f * _z, up) * right;   // во сне голова повёрнута вбок
        Rotate(_head, Pitch(-p * 0.45f + nod, headRight));
        if (_tail != null && _w > 0.001f && _z < 0.5f) Rotate(_tail.t, Quaternion.AngleAxis(Mathf.Sin(t * 12f) * 25f * _w, up));

        // Переваливание с боку на бок при ходьбе (у малой панды короткие передние лапы — она косолапит)
        Rotate(_hips.t, Quaternion.AngleAxis(Mathf.Sin(_phase * Mathf.PI * 4f) * 3f * _gait * _q, fwd));

        if (grounded) Ground(up);
        PlaceFood(up, fwd, right);
    }

    // Задняя лапа: поворот бедра против наклона тела + шаг; когда лапа идёт вперёд, она сгибается и приподнимается
    private void Leg(Transform thigh, Transform calf, float counterPitch, float phaseOffset, Vector3 right)
    {
        float a = 2f * Mathf.PI * (_phase - phaseOffset);
        float amount = _gait * _q;
        Rotate(thigh, Pitch(counterPitch + stepAngle * amount * Mathf.Sin(a), right));
        float lift = Mathf.Max(0f, -Mathf.Cos(a)) * amount;
        Rotate(calf, Pitch(stepLift * lift, right));
    }

    // Передняя лапа: прямо вниз к полу (чуть в стороны и вперёд), плюс шаг
    private void Arm(Transform arm, Transform fore, Transform hand, Transform finger, float phaseOffset, Vector3 up, Vector3 fwd, Vector3 right)
    {
        float a = 2f * Mathf.PI * (_phase - phaseOffset);
        float amount = _gait * _q;
        Vector3 outward = Side(arm) * right;
        Vector3 down = Pitch(stepAngle * amount * Mathf.Sin(a), right) * (outward * 0.12f + fwd * 0.1f - up);
        Aim(arm, fore, down, _q);
        Aim(fore, hand, down, _q);
        Aim(hand, finger, outward * 0.1f + fwd - up * 0.25f, _q);
        float lift = Mathf.Max(0f, -Mathf.Cos(a)) * amount;
        Rotate(fore, Pitch(stepLift * lift, right));
    }

    private void HoldArms(Transform arm, Transform fore, Vector3 outward, Vector3 up, Vector3 fwd, float w)
    {
        Aim(arm, fore, outward * 0.2f + fwd - up * 0.45f, w);
        Aim(fore, fore == _foreL ? _handL.t : _handR.t, -outward * 0.6f + fwd * 0.5f + up * 0.55f, w);   // лапки сходятся у рта
    }

    // Опускаем/поднимаем всё тело так, чтобы самая нижняя точка (лапа или колено) встала на пол
    private void Ground(Vector3 up)
    {
        float need = float.MinValue;
        need = Mathf.Max(need, _footClear - Height(_footL.position));
        need = Mathf.Max(need, _footClear - Height(_footR.position));
        need = Mathf.Max(need, _hipHeight * 0.23f - Height(_calfL.t.position));
        need = Mathf.Max(need, _hipHeight * 0.23f - Height(_calfR.t.position));
        if (_z > 0.3f)
        {
            // лёжа: таз, грудь и голова не проваливаются в пол
            need = Mathf.Max(need, _hipHeight * 0.30f - Height(_hips.t.position));
            if (_spine1 != null) need = Mathf.Max(need, _hipHeight * 0.30f - Height(_spine1.t.position));
            need = Mathf.Max(need, _hipHeight * 0.22f - Height(_head.position));
        }
        else if (_q > 0.3f)
        {
            need = Mathf.Max(need, _hipHeight * 0.18f - Height(_fingerL.position));
            need = Mathf.Max(need, _hipHeight * 0.18f - Height(_fingerR.position));
        }
        _hips.t.position += up * need;
    }

    // Стебель бамбука между передними лапами, верхушкой ко рту
    private void PlaceFood(Vector3 up, Vector3 fwd, Vector3 right)
    {
        if (heldFood == null) return;
        bool show = _h > 0.5f && foodLeft > 0.02f;
        if (heldFood.gameObject.activeSelf != show) heldFood.gameObject.SetActive(show);
        if (!show) return;
        // держит наискосок, как кукурузу: листья в сторону, чтобы не закрывали мордочку
        Vector3 mid = (_handL.t.position + _handR.t.position) * 0.5f;
        Vector3 axis = (up * 0.6f + right * 0.65f + fwd * 0.3f).normalized;
        float scale = Mathf.Lerp(0.5f, 1f, foodLeft);
        heldFood.SetPositionAndRotation(mid + fwd * 0.02f * transform.lossyScale.y + axis * 0.02f * scale,
            Quaternion.LookRotation(Vector3.Cross(right, axis), axis));
        heldFood.localScale = Vector3.one * scale;
    }

    // ---------- Вспомогательное ----------

    private static Quaternion Pitch(float degrees, Vector3 right) => Quaternion.AngleAxis(degrees, right);

    private static void Rotate(Transform bone, Quaternion worldRotation)
    {
        if (bone != null) bone.rotation = worldRotation * bone.rotation;
    }

    // Повернуть кость так, чтобы она (направление к дочерней кости) смотрела в target; w — сила 0..1
    private static void Aim(Transform bone, Transform child, Vector3 target, float w)
    {
        if (bone == null || child == null || w <= 0.001f) return;
        Vector3 d = child.position - bone.position;
        if (d.sqrMagnitude < 1e-10f) return;
        Quaternion q = Quaternion.FromToRotation(d, target);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
    }

    // +1 — кость справа от панды, -1 — слева
    private float Side(Transform bone) => Mathf.Sign(Vector3.Dot(bone.position - _hips.t.position, _visual.right));

    private float Height(Vector3 p) => Vector3.Dot(p - _visual.position, _visual.up);

    private Bone Own(string name)
    {
        var t = Find(name);
        return t == null ? null : new Bone { t = t, pos = t.localPosition, rot = t.localRotation };
    }

    private Transform Find(string name)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
