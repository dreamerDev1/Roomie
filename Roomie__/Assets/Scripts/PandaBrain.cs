using System.Collections;
using UnityEngine;

// Модуль «Поведение панды»: простая машина состояний.
// Панда гуляет по полу на четырёх лапах, исследует мебель, запрыгивает на кровать, диван или стол,
// ест бамбук, спит, радуется, когда её гладят, и приходит, когда зовут.
// Что делать дальше, она решает по своим потребностям (PandaNeeds).
public class PandaBrain : MonoBehaviour
{
    public enum State { Waiting, Idle, Walk, Sniff, Eat, Sleep, Happy, Beg, Jump }

    [SerializeField] private RoomScanner room;
    [SerializeField] private PandaNeeds needs;
    [SerializeField] private SaveSystem save;
    [SerializeField] private FoodBowl bowl;
    [SerializeField] private Transform visual;        // модель панды (её качаем и наклоняем)
    [SerializeField] private PandaBody body;          // поза: на четырёх лапах, стоя, сидя

    [Header("Движение")]
    [SerializeField] private float walkSpeed = 0.4f;
    [SerializeField] private float turnSpeed = 240f;    // градусов в секунду
    [SerializeField] private float bodyRadius = 0.15f;

    [Header("Темп (сколько секунд держится состояние)")]
    [SerializeField] private Vector2 idleTime = new Vector2(4f, 8f);   // отдыхает от и до, потом решает, что делать
    [SerializeField] private float happyTime = 3f;
    [SerializeField] private float sniffTime = 4.5f;

    [Header("Прыжки на мебель")]
    [SerializeField] private float jumpChance = 0.6f;   // насколько часто запрыгивает на мебель, которую обнюхала
    [SerializeField] private float climbChance = 0.3f;  // насколько часто сама идёт к кровати/дивану/столу, чтобы на них залезть
    [SerializeField] private float jumpTime = 0.6f;     // сколько длится прыжок, с

    public State Current { get; private set; } = State.Waiting;
    public string Status { get; private set; } = "Ищет комнату…";

    private Vector3 _target;
    private RoomScanner.Place _targetPlace;
    private bool _goingToBowl, _goingToPlayer;
    private bool _standUp, _idleSit, _moving;
    private float _stateTime, _idleFor;
    private RoomScanner.Place _topPlace, _sleepPlace, _climbPlace;   // на какой мебели сидит / где будет спать / куда хочет залезть
    private bool _onTop, _jumpUp, _sleepAfterJump, _walkAfterJump, _climbAfterWalk;
    private Vector3 _jumpFrom, _jumpTo, _walkTarget;
    private string _walkStatus;
    private Vector3 _visualRest;
    private Quaternion _visualRestRot;

    private void Awake()
    {
        _visualRest = visual.localPosition;
        _visualRestRot = visual.localRotation;
        _visualScale = visual.localScale;
        SetVisible(false);
    }

    private void OnEnable() => room.RoomReady += Appear;
    private void OnDisable() => room.RoomReady -= Appear;

    // Комната найдена: панда появляется на полу перед игроком
    private void Appear()
    {
        Vector3 p = room.PointNearPlayer(1.0f);
        transform.position = p;
        _onTop = false;
        _topPlace = null;
        Vector3 toPlayer = room.PointNearPlayer(0f) - p;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);
        SetVisible(true);
        Enter(State.Happy, "Привет!");
    }

    private void Update()
    {
        if (Current == State.Waiting) return;
        _stateTime += Time.deltaTime;
        if (Current != State.Jump) KeepOnFloor();

        switch (Current)
        {
            case State.Idle:
                if (_stateTime > _idleFor) Decide();
                break;
            case State.Walk:
                WalkStep();
                break;
            case State.Jump:
                JumpStep();
                break;
            case State.Sniff:
                if (_stateTime > sniffTime) FinishSniff();
                break;
            case State.Eat:
                if (!bowl.HasFood) { Enter(State.Happy, "Вкусно!"); break; }
                needs.Eat(Time.deltaTime * 0.12f);
                bowl.Consume(Time.deltaTime * 0.25f);
                break;
            case State.Sleep:
                if (needs.Rested) { needs.Sleeping = false; Enter(State.Idle, "Проснулась"); }
                break;
            case State.Happy:
                if (_standUp) FacePlayer();
                if (_stateTime > (_standUp ? happyTime + 1.5f : happyTime)) Enter(State.Idle, "Отдыхает");
                break;
            case State.Beg:
                FacePlayer();
                if (bowl.HasFood) GoToBowl();
                else if (_stateTime > 8f) Enter(State.Idle, "Ждёт еду");
                break;
        }
        AnimateBody();
        UpdateBody();
    }

    // ---------- Решения ----------

    private void Decide()
    {
        if (needs.Tired) { GoToSleep(); return; }
        // Сидит на мебели: иногда остаётся ещё посидеть, иначе спрыгивает
        if (_onTop)
        {
            if (!needs.Hungry && Random.value < 0.4f) { Enter(State.Idle, "Сидит: " + _topPlace.Name); return; }
            JumpDown("Спрыгивает");
            return;
        }
        if (needs.Hungry)
        {
            if (bowl.HasFood) GoToBowl();
            else { _targetPlace = null; _goingToPlayer = true; WalkTo(room.PointNearPlayer(0.7f), "Идёт просить еду"); }
            return;
        }
        if (bowl.HasFood && needs.Fullness < 0.8f) { GoToBowl(); return; }

        // Рядом с игроком иногда встаёт на задние лапы и смотрит на него
        if (NearPlayer(1.5f) && Random.value < 0.3f)
        {
            FacePlayer();
            Enter(State.Happy, "Встала посмотреть на тебя");
            _standUp = true;
            return;
        }

        // Иногда идёт к низкой мебели, чтобы на неё запрыгнуть
        var climbable = room.Places.FindAll(p => p.CanJump);
        if (climbable.Count > 0 && Random.value < climbChance)
        {
            _climbPlace = climbable[Random.Range(0, climbable.Count)];
            _targetPlace = null;
            WalkTo(_climbPlace.Spot, "Хочет залезть: " + _climbPlace.Name);
            _climbAfterWalk = true;
            return;
        }

        // Исследование: сначала мебель, которую ещё не видела
        var unseen = room.Places.FindAll(p => !save.IsDiscovered(p.Label));
        if (unseen.Count > 0 && Random.value < 0.6f)
        {
            _targetPlace = unseen[Random.Range(0, unseen.Count)];
            WalkTo(_targetPlace.Spot, "Исследует: " + _targetPlace.Name);
            return;
        }
        if (room.Places.Count > 0 && Random.value < 0.25f)
        {
            _targetPlace = room.Places[Random.Range(0, room.Places.Count)];
            WalkTo(_targetPlace.Spot, "Идёт к месту: " + _targetPlace.Name);
            return;
        }
        WalkTo(room.RandomFloorPoint(transform.position, 0.5f, 2.5f), "Гуляет");
    }

    private void GoToBowl()
    {
        _targetPlace = null;
        _goingToBowl = true;
        Vector3 toPanda = transform.position - bowl.transform.position;
        toPanda.y = 0f;
        Vector3 spot = bowl.transform.position + (toPanda.sqrMagnitude > 0.01f ? toPanda.normalized : Vector3.back) * 0.25f;
        WalkTo(spot, "Идёт к бамбуку");
    }

    private void GoToSleep()
    {
        var bed = room.Places.Find(p => p.Label == "Bed" || p.Label == "Couch");
        if (_onTop || bed == null)
        {
            needs.Sleeping = true;
            Enter(State.Sleep, "Спит");
            return;
        }
        _sleepPlace = bed;
        _targetPlace = null;
        WalkTo(bed.Spot, "Идёт спать: " + bed.Name);
        _sleepAfterWalk = true;
    }
    private bool _sleepAfterWalk;

    // ---------- Действия игрока ----------

    public void OnPetted()
    {
        if (Current == State.Waiting) return;
        needs.Pet();
        save.Stats.pets++;
        if (Current == State.Sleep) needs.Sleeping = false;
        FacePlayer();
        Enter(State.Happy, "Мурчит от удовольствия");
    }

    public void OnCalled()
    {
        if (Current == State.Waiting) return;
        if (Current == State.Sleep) { needs.Sleeping = false; }
        _targetPlace = null;
        _goingToPlayer = true;
        WalkTo(room.PointNearPlayer(0.7f), "Бежит к тебе");
    }

    public void OnBowlFilled()
    {
        if (Current == State.Sleep || Current == State.Waiting) return;
        if (needs.Fullness < 0.9f) GoToBowl();
    }

    // ---------- Ходьба ----------

    private void WalkTo(Vector3 target, string status)
    {
        target.y = room.FloorY;
        // Сидит на мебели — сначала спрыгивает, потом идёт
        if (_onTop)
        {
            _walkAfterJump = true;
            _walkTarget = target;
            _walkStatus = status;
            JumpDown("Спрыгивает");
            return;
        }
        _target = target;
        Enter(State.Walk, status);
    }

    private void WalkStep()
    {
        Vector3 to = _target - transform.position;
        to.y = 0f;
        _moving = false;
        if (to.magnitude < 0.08f) { Arrive(); return; }

        Quaternion look = Quaternion.LookRotation(to.normalized);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);

        // Впереди мебель (из скана комнаты) или стена — ищем другую дорогу
        Vector3 eye = transform.position + Vector3.up * 0.2f;
        bool furniture = room.InFurniture(transform.position + transform.forward * (bodyRadius + 0.05f), 0f);
        if (furniture || Physics.SphereCast(eye, bodyRadius * 0.6f, transform.forward, out RaycastHit hit, bodyRadius + 0.1f,
                ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform))
        {
            if (_stateTime > 1f) Enter(State.Idle, "Обходит препятствие");
            return;
        }

        if (Quaternion.Angle(transform.rotation, look) < 45f)
        {
            transform.position += transform.forward * (walkSpeed * Time.deltaTime);
            _moving = true;
        }

        if (_stateTime > 15f) Enter(State.Idle, "Передумала");
    }

    private void Arrive()
    {
        if (_goingToBowl) { _goingToBowl = false; FaceTo(bowl.transform.position); Enter(State.Eat, "Ест бамбук"); return; }
        if (_goingToPlayer) { _goingToPlayer = false; FacePlayer(); Enter(needs.Hungry ? State.Beg : State.Happy, needs.Hungry ? "Просит есть" : "Рада тебя видеть"); return; }
        if (_sleepAfterWalk)
        {
            _sleepAfterWalk = false;
            if (_sleepPlace != null && _sleepPlace.CanJump) { JumpUp(_sleepPlace); _sleepAfterJump = true; return; }   // спать — на кровать
            needs.Sleeping = true;
            Enter(State.Sleep, "Спит");
            return;
        }
        if (_climbAfterWalk) { _climbAfterWalk = false; JumpUp(_climbPlace); return; }
        if (_targetPlace != null) { FaceTo(_targetPlace.LookAt); Enter(State.Sniff, "Принюхивается: " + _targetPlace.Name); return; }
        Enter(State.Idle, "Отдыхает");
    }

    private void FinishSniff()
    {
        var place = _targetPlace;
        _targetPlace = null;
        if (place != null && !save.IsDiscovered(place.Label))
        {
            save.Discover(place.Label);
            needs.Discover();
            if (place.CanJump && Random.value < jumpChance) { JumpUp(place); return; }   // нашла — и сразу залезла
            Enter(State.Happy, "Нашла новое место!");
            return;
        }
        // Обнюхала низкую мебель — иногда запрыгивает на неё
        if (place != null && place.CanJump && Random.value < jumpChance) { JumpUp(place); return; }
        Enter(State.Idle, "Отдыхает");
    }

    // ---------- Прыжки на мебель ----------

    private void JumpUp(RoomScanner.Place place)
    {
        _topPlace = place;
        StartJump(place.Top, true, "Запрыгивает: " + place.Name);
    }

    private void JumpDown(string status)
    {
        Vector3 to = _topPlace != null ? _topPlace.Spot : transform.position;
        to.y = room.FloorY;
        StartJump(to, false, status);
    }

    private void StartJump(Vector3 to, bool up, string status)
    {
        _jumpFrom = transform.position;
        _jumpTo = to;
        _jumpUp = up;
        FaceTo(to);
        Enter(State.Jump, status);
    }

    // Прыжок по дуге: от точки к точке за jumpTime секунд
    private void JumpStep()
    {
        float t = Mathf.Clamp01(_stateTime / jumpTime);
        float arc = 4f * t * (1f - t) * (Mathf.Abs(_jumpTo.y - _jumpFrom.y) * 0.5f + 0.2f);
        transform.position = Vector3.Lerp(_jumpFrom, _jumpTo, t) + Vector3.up * arc;
        if (t < 1f) return;

        _onTop = _jumpUp;
        if (!_onTop) _topPlace = null;
        if (_sleepAfterJump) { _sleepAfterJump = false; needs.Sleeping = true; Enter(State.Sleep, "Спит: " + _topPlace?.Name); return; }
        if (_walkAfterJump) { _walkAfterJump = false; _target = _walkTarget; Enter(State.Walk, _walkStatus); return; }
        Enter(State.Idle, _onTop ? "Сидит: " + _topPlace.Name : "Отдыхает");
    }

    // ---------- Вспомогательное ----------

    private void Enter(State state, string status)
    {
        // Флаги «куда идёт» живут, пока она идёт или прыгает
        if (state != State.Walk && state != State.Jump) _goingToBowl = _goingToPlayer = _sleepAfterWalk = _sleepAfterJump = _walkAfterJump = _climbAfterWalk = false;
        Current = state;
        Status = status;
        _stateTime = 0f;
        _moving = false;
        // Подошла к игроку (или её гладят) — иногда встаёт на задние лапы; просит еду всегда стоя
        _standUp = state == State.Beg || (state == State.Happy && NearPlayer(1.3f) && Random.value < 0.55f);
        _idleSit = state == State.Idle && Random.value < 0.35f;
        _idleFor = Random.Range(idleTime.x, idleTime.y);
    }

    private void KeepOnFloor()
    {
        Vector3 p = transform.position;
        p.y = _onTop && _topPlace != null ? _topPlace.Top.y : room.FloorY;   // на мебели — высота её верха
        transform.position = p;
    }

    private bool NearPlayer(float distance)
    {
        Vector3 d = room.PointNearPlayer(0f) - transform.position;
        d.y = 0f;
        return d.magnitude < distance;
    }

    // Передаём телу, какую позу держать
    private void UpdateBody()
    {
        if (body == null) return;
        bool stand = _standUp && (Current == State.Happy || Current == State.Beg);
        bool sitting = Current == State.Eat || (Current == State.Idle && _idleSit);
        body.quad = stand || sitting ? 0f : 1f;          // спит тоже «на четырёх лапах» — лёжа на животе
        body.sit = sitting ? 1f : 0f;
        body.armsUp = stand ? 1f : 0f;
        body.headDown = Current == State.Sniff ? 1f : 0f;
        body.chew = Current == State.Eat ? 1f : 0f;
        body.hold = Current == State.Eat ? 1f : 0f;
        body.foodLeft = bowl.Amount;
        body.tailWag = Current == State.Happy || Current == State.Beg ? 1f : 0f;
        body.curl = Current == State.Sleep ? 1f : 0f;     // спит клубком
        body.speed = Current == State.Walk && _moving ? walkSpeed : 0f;
    }

    private void FacePlayer() => FaceTo(room.PointNearPlayer(0f));

    private void FaceTo(Vector3 point)
    {
        Vector3 d = point - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(d);
    }

    private void SetVisible(bool on)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = on;
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = on;
    }

    // Движения всего тела целиком: подпрыгивания от радости, покачивание, лёжа во сне (позу лап делает PandaBody)
    private void AnimateBody()
    {
        float t = Time.time;
        Vector3 offset = Vector3.zero;
        Quaternion tilt = Quaternion.identity;
        Vector3 scale = Vector3.one;

        switch (Current)
        {
            case State.Walk:
                break;   // шаги и покачивание делает PandaBody
            case State.Happy:
                offset.y = Mathf.Abs(Mathf.Sin(t * 7f)) * (_standUp ? 0.05f : 0.02f);
                tilt = Quaternion.Euler(0f, Mathf.Sin(t * 7f) * (_standUp ? 6f : 10f), 0f);
                break;
            case State.Eat:
                break;   // сидит и жуёт (PandaBody)
            case State.Sniff:
                tilt = Quaternion.Euler(0f, Mathf.Sin(t * 3f) * 15f, 0f);
                break;
            case State.Sleep:
                scale = Vector3.one * (1f + Mathf.Sin(t * 1.5f) * 0.015f);   // дышит; позу клубком делает PandaBody
                break;
            case State.Beg:
                offset.y = Mathf.Abs(Mathf.Sin(t * 4f)) * 0.03f;
                break;
            default:
                scale = new Vector3(1f, 1f + Mathf.Sin(t * 2f) * 0.015f, 1f);
                break;
        }

        float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
        visual.localPosition = Vector3.Lerp(visual.localPosition, _visualRest + offset, k);
        visual.localRotation = Quaternion.Slerp(visual.localRotation, _visualRestRot * tilt, k);
        visual.localScale = Vector3.Lerp(visual.localScale, Vector3.Scale(_visualScale, scale), k);
    }

    private Vector3 _visualScale;
}
