using UnityEngine;

// Делает панду милее, двигая кости её лица и рук (риг модели Bip001):
// рот закрыт в лёгкой улыбке, брови подняты домиком, глаза шире и крупнее, голова чуть больше,
// руки опущены из T-позы. Иногда панда моргает.
// Все смещения считаются от размера морды (расстояния между глазами), поэтому не зависят от масштаба модели.
public class PandaFace : MonoBehaviour
{
    [Header("Сила изменений")]
    [Range(0f, 1f)] [SerializeField] private float closeMouth = 1f;
    [SerializeField] private float smile = 0.10f;          // подъём уголков рта, в долях расстояния между глазами
    [SerializeField] private float browRaiseInner = 0.16f;
    [SerializeField] private float browRaiseOuter = 0.06f;
    [SerializeField] private float lidOpen = 0.06f;
    [SerializeField] private float eyeScale = 1.18f;
    [SerializeField] private float headScale = 1.12f;
    [SerializeField] private bool lowerArms = true;
    [SerializeField] private bool blink = true;

    private class Bone
    {
        public Transform t;
        public Vector3 pos, scale;
        public Quaternion rot;
        public void Reset() { t.localPosition = pos; t.localRotation = rot; t.localScale = scale; }
    }

    private Bone _head, _jaw, _eyeL, _eyeR, _cornerL, _cornerR, _lipBottom, _lipTopL, _lipTopR;
    private Bone _browL1, _browL2, _browR1, _browR2, _lidTopL, _lidTopR, _lidBotL, _lidBotR;
    private Bone _armL, _armR, _foreL, _foreR;
    private Bone[] _all;
    private float _blinkTimer = 3f, _blink;

    private void Start()
    {
        _head = Find("Bip001_Head"); _jaw = Find("Bip001_Jaw");
        _eyeL = Find("Bip001_Eyeball_L"); _eyeR = Find("Bip001_Eyeball_R");
        _cornerL = Find("Bip001_Mouth_Corner_L"); _cornerR = Find("Bip001_Mouth_Corner_R");
        _lipBottom = Find("Bip001_Mouth_Bottom_Middle");
        _lipTopL = Find("Bip001_Mouth_Top_L1"); _lipTopR = Find("Bip001_Mouth_Top_R1");
        _browL1 = Find("Bip001_Eyebrow_L1"); _browL2 = Find("Bip001_Eyebrow_L2");
        _browR1 = Find("Bip001_Eyebrow_R1"); _browR2 = Find("Bip001_Eyebrow_R2");
        _lidTopL = Find("Bip001_Eyelid_Top_L"); _lidTopR = Find("Bip001_Eyelid_Top_R");
        _lidBotL = Find("Bip001_Eyelid_Bottom_L"); _lidBotR = Find("Bip001_Eyelid_Bottom_R");
        _armL = Find("Bip001_L_UpperArm"); _armR = Find("Bip001_R_UpperArm");
        _foreL = Find("Bip001_L_Forearm"); _foreR = Find("Bip001_R_Forearm");
        _all = new[] { _head, _jaw, _eyeL, _eyeR, _cornerL, _cornerR, _lipBottom, _lipTopL, _lipTopR,
                       _browL1, _browL2, _browR1, _browR2, _lidTopL, _lidTopR, _lidBotL, _lidBotR, _armL, _armR, _foreL, _foreR };
        if (_head == null || _eyeL == null || _eyeR == null)
        {
            Debug.LogWarning("[Roomie] PandaFace: у модели нет костей лица Bip001 — лицо не меняем");
            enabled = false;
        }
    }

    private Bone Find(string name)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == name) return new Bone { t = t, pos = t.localPosition, rot = t.localRotation, scale = t.localScale };
        return null;
    }

    [HideInInspector] public bool drivenByBody;   // если есть PandaBody, лицо ставит он (сначала лицо, потом поза тела)
    [HideInInspector] public bool eyesClosed;     // спит — глаза закрыты

    private void LateUpdate()
    {
        if (!drivenByBody) Apply();
    }

    public void Apply()
    {
        if (_all == null || _head == null || _eyeL == null || _eyeR == null) return;
        foreach (var b in _all) b?.Reset();
        _head.t.localScale = _head.scale * headScale;

        // Оси морды: вправо — от левого глаза к правому, вверх — вверх панды, вперёд — куда смотрят глаза
        Vector3 eyeMid = (_eyeL.t.position + _eyeR.t.position) * 0.5f;
        Vector3 right = _eyeR.t.position - _eyeL.t.position;
        float unit = right.magnitude;
        right /= unit;
        Vector3 up = transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(eyeMid - _head.t.position, up).normalized;

        if (lowerArms) { LowerArm(_armL, _foreL, right, up, forward); LowerArm(_armR, _foreR, right, up, forward); }

        // Рот: поворачиваем челюсть, пока нижняя губа не встанет к верхней
        if (_jaw != null && _lipBottom != null && _lipTopL != null && _lipTopR != null && closeMouth > 0f)
        {
            Vector3 upperLip = (_lipTopL.t.position + _lipTopR.t.position) * 0.5f;
            Vector3 pivot = _jaw.t.position;
            Vector3 lip = _lipBottom.t.position - pivot;
            float best = 0f, bestDist = float.MaxValue;
            for (float a = -40f; a <= 40f; a += 1f)
            {
                float d = Vector3.Distance(pivot + Quaternion.AngleAxis(a, right) * lip, upperLip);
                if (d < bestDist) { bestDist = d; best = a; }
            }
            _jaw.t.rotation = Quaternion.AngleAxis(best * closeMouth, right) * _jaw.t.rotation;
        }

        // Улыбка: уголки рта вверх и чуть назад
        Lift(_cornerL, up * smile * unit - forward * 0.02f * unit);
        Lift(_cornerR, up * smile * unit - forward * 0.02f * unit);

        // Брови домиком: внутренние концы выше внешних
        RaiseBrows(_browL1, _browL2, eyeMid, right, up * unit, browRaiseInner, browRaiseOuter);
        RaiseBrows(_browR1, _browR2, eyeMid, right, up * unit, browRaiseInner, browRaiseOuter);

        // Глаза: шире и крупнее, иногда моргают
        if (blink && Application.isPlaying) UpdateBlink();
        float open = lidOpen - (eyesClosed ? 1f : _blink) * 0.35f;
        Lift(_lidTopL, up * open * unit);
        Lift(_lidTopR, up * open * unit);
        Lift(_lidBotL, -up * lidOpen * 0.5f * unit);
        Lift(_lidBotR, -up * lidOpen * 0.5f * unit);
        if (_eyeL != null) _eyeL.t.localScale = _eyeL.scale * eyeScale;
        if (_eyeR != null) _eyeR.t.localScale = _eyeR.scale * eyeScale;
    }

    private void UpdateBlink()
    {
        _blinkTimer -= Time.deltaTime;
        if (_blinkTimer < 0f) { _blinkTimer = Random.Range(2.5f, 5f); _blink = 1f; }
        _blink = Mathf.MoveTowards(_blink, 0f, Time.deltaTime * 6f);
    }

    private static void Lift(Bone b, Vector3 worldOffset)
    {
        if (b != null) b.t.position += worldOffset;
    }

    private static void RaiseBrows(Bone a, Bone b, Vector3 eyeMid, Vector3 right, Vector3 upUnit, float innerLift, float outerLift)
    {
        if (a == null || b == null) return;
        // внутренняя бровь — та, что ближе к середине морды
        bool aInner = Mathf.Abs(Vector3.Dot(a.t.position - eyeMid, right)) < Mathf.Abs(Vector3.Dot(b.t.position - eyeMid, right));
        var inner = aInner ? a : b;
        var outer = aInner ? b : a;
        inner.t.position += upUnit * innerLift;
        outer.t.position += upUnit * outerLift;
    }

    private static void LowerArm(Bone arm, Bone fore, Vector3 right, Vector3 up, Vector3 forward)
    {
        if (arm == null || fore == null) return;
        Vector3 dir = fore.t.position - arm.t.position;
        float side = Mathf.Sign(Vector3.Dot(dir, right));
        Vector3 target = (-up + right * side * 0.45f + forward * 0.35f).normalized;
        arm.t.rotation = Quaternion.FromToRotation(dir, target * dir.magnitude) * arm.t.rotation;
    }
}
