using System.Collections;
using UnityEngine;

// Модуль «Поведение панды»: простая машина состояний.
// Панда гуляет по полу на четырёх лапах, исследует мебель, ест бамбук, спит, радуется, когда её гладят, и приходит, когда зовут.
// Что делать дальше, она решает по своим потребностям (PandaNeeds).
public class PandaBrain : MonoBehaviour
{
    public enum State { Waiting, Idle, Walk, Sniff, Eat, Sleep, Happy, Beg }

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

    public State Current { get; private set; } = State.Waiting;
    public string Status { get; private set; } = "Ищет комнату…";

    private Vector3 _target;
    private RoomScanner.Place _targetPlace;
    private bool _goingToBowl, _goingToPlayer;
    private bool _standUp, _idleSit, _moving;
    private float _stateTime;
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
        Vector3 toPlayer = room.PointNearPlayer(0f) - p;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);
        SetVisible(true);
        Enter(State.Happy, "Привет!");
    }

    private void Update()
    {
        if (Current == State.Waiting) return;
        _stateTime += Time.deltaTime;
        KeepOnFloor();

        switch (Current)
        {
            case State.Idle:
                if (_stateTime > Random.Range(2f, 4f)) Decide();
                break;
            case State.Walk:
                WalkStep();
                break;
            case State.Sniff:
                if (_stateTime > 3f) FinishSniff();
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
                if (_stateTime > (_standUp ? 3.5f : 1.6f)) Enter(State.Idle, "Отдыхает");
                break;
            case State.Beg:
                FacePlayer();
                if (bowl.HasFood) GoToBowl();
                else if (_stateTime > 6f) Enter(State.Idle, "Ждёт еду");
                break;
        }
        AnimateBody();
        UpdateBody();
    }

    // ---------- Решения ----------

    private void Decide()
    {
        if (needs.Tired) { GoToSleep(); return; }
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
        if (bed != null && Vector3.Distance(transform.position, bed.Spot) > 0.3f)
        {
            _targetPlace = null;
            WalkTo(bed.Spot, "Идёт спать: " + bed.Name);
            _sleepAfterWalk = true;
            return;
        }
        needs.Sleeping = true;
        Enter(State.Sleep, "Спит");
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

        // Впереди мебель или стена — ищем другую дорогу
        Vector3 eye = transform.position + Vector3.up * 0.2f;
        if (Physics.SphereCast(eye, bodyRadius * 0.6f, transform.forward, out RaycastHit hit, bodyRadius + 0.1f,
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
        if (_sleepAfterWalk) { _sleepAfterWalk = false; needs.Sleeping = true; Enter(State.Sleep, "Спит"); return; }
        if (_targetPlace != null) { FaceTo(_targetPlace.LookAt); Enter(State.Sniff, "Принюхивается: " + _targetPlace.Name); return; }
        Enter(State.Idle, "Отдыхает");
    }

    private void FinishSniff()
    {
        if (_targetPlace != null && !save.IsDiscovered(_targetPlace.Label))
        {
            save.Discover(_targetPlace.Label);
            needs.Discover();
            _targetPlace = null;
            Enter(State.Happy, "Нашла новое место!");
            return;
        }
        _targetPlace = null;
        Enter(State.Idle, "Отдыхает");
    }

    // ---------- Вспомогательное ----------

    private void Enter(State state, string status)
    {
        if (state != State.Walk) _goingToBowl = _goingToPlayer = _sleepAfterWalk = false;
        Current = state;
        Status = status;
        _stateTime = 0f;
        _moving = false;
        // Подошла к игроку (или её гладят) — иногда встаёт на задние лапы; просит еду всегда стоя
        _standUp = state == State.Beg || (state == State.Happy && NearPlayer(1.3f) && Random.value < 0.55f);
        _idleSit = state == State.Idle && Random.value < 0.35f;
    }

    private void KeepOnFloor()
    {
        Vector3 p = transform.position;
        p.y = room.FloorY;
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
        body.quad = stand || sitting || Current == State.Sleep ? 0f : 1f;
        body.sit = sitting ? 1f : 0f;
        body.armsUp = stand ? 1f : 0f;
        body.headDown = Current == State.Sniff ? 1f : 0f;
        body.chew = Current == State.Eat ? 1f : 0f;
        body.hold = Current == State.Eat ? 1f : 0f;
        body.foodLeft = bowl.Amount;
        body.tailWag = Current == State.Happy || Current == State.Beg ? 1f : 0f;
        body.speed = Current == State.Walk && _moving ? walkSpeed : 0f;
        body.grounded = Current != State.Sleep;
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
                tilt = Quaternion.Euler(0f, 0f, 75f);
                offset.y = -0.05f;
                scale = Vector3.one * (1f + Mathf.Sin(t * 1.5f) * 0.02f);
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
