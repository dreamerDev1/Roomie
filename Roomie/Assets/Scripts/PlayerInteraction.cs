using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.OpenXR.Input;

// Модуль «Взаимодействие»: контроллеры Quest 3.
//   Правый курок — положить бамбук туда, куда показывает луч на полу.
//   Кнопка A, когда луч на панде, или погладить её контроллером рукой — панда радуется.
//   Кнопка B — позвать панду к себе.
public class PlayerInteraction : MonoBehaviour
{
    [SerializeField] private Transform rightHand;     // Right Controller из XR Origin
    [SerializeField] private Transform leftHand;      // Left Controller
    [SerializeField] private RoomScanner room;
    [SerializeField] private PandaBrain panda;
    [SerializeField] private FoodBowl bowl;
    [SerializeField] private SaveSystem save;
    [SerializeField] private Transform reticle;       // кружок на полу, куда ляжет бамбук

    [Header("Поглаживание рукой")]
    [SerializeField] private float petDistance = 0.25f;
    [SerializeField] private float petCooldown = 1.2f;

    // Кнопки контроллеров через Input System (работает с OpenXR на Quest)
    private InputAction _trigger, _buttonA, _buttonB, _hapticRight, _hapticLeft;
    private Collider _pandaCollider;
    private Vector3 _lastRight, _lastLeft;
    private float _petTimer;

    private void Awake()
    {
        _trigger = new InputAction("Trigger", InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
        _buttonA = new InputAction("A", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        _buttonB = new InputAction("B", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
        _hapticRight = new InputAction("HapticRight", InputActionType.PassThrough, "<XRController>{RightHand}/haptic");
        _hapticLeft = new InputAction("HapticLeft", InputActionType.PassThrough, "<XRController>{LeftHand}/haptic");
    }

    private void OnEnable()
    {
        _trigger.Enable(); _buttonA.Enable(); _buttonB.Enable(); _hapticRight.Enable(); _hapticLeft.Enable();
    }

    private void OnDisable()
    {
        _trigger.Disable(); _buttonA.Disable(); _buttonB.Disable(); _hapticRight.Disable(); _hapticLeft.Disable();
    }

    private void Start()
    {
        _pandaCollider = panda.GetComponentInChildren<Collider>(true);
    }

    private void Update()
    {
        _petTimer -= Time.deltaTime;
        if (rightHand == null || !room.Ready) { reticle.gameObject.SetActive(false); return; }

        // Куда показывает правый контроллер: на панду или на пол
        Vector3 origin = rightHand.position;
        Vector3 dir = rightHand.forward;
        bool hitSomething = Physics.Raycast(origin, dir, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore);
        bool onPanda = hitSomething && IsPanda(hit.collider);

        bool onFloor = false;
        Vector3 floorPoint = Vector3.zero;
        var floor = new Plane(Vector3.up, new Vector3(0f, room.FloorY, 0f));
        if (!onPanda && floor.Raycast(new Ray(origin, dir), out float floorDist) && floorDist < 6f)
        {
            floorPoint = origin + dir * floorDist;
            // Пол виден, если до него ничего не загораживает (мебель, стена)
            bool blocked = hitSomething && hit.distance < floorDist - 0.05f && hit.normal.y < 0.7f;
            onFloor = !blocked && room.IsInside(floorPoint);
        }

        reticle.gameObject.SetActive(onFloor);
        if (onFloor) reticle.position = floorPoint + Vector3.up * 0.005f;

        if (_trigger.WasPressedThisFrame() && onFloor)
        {
            bowl.PlaceAndFill(floorPoint);
            save.Stats.feeds++;
            panda.OnBowlFilled();
            Buzz(_hapticRight);
        }

        if (_buttonA.WasPressedThisFrame() && onPanda) Pet(_hapticRight);
        if (_buttonB.WasPressedThisFrame()) { panda.OnCalled(); Buzz(_hapticRight); }

        CheckStroke(rightHand, ref _lastRight, _hapticRight);
        CheckStroke(leftHand, ref _lastLeft, _hapticLeft);
    }

    // Погладить рукой: контроллер рядом с пандой и движется
    private void CheckStroke(Transform hand, ref Vector3 last, InputAction haptic)
    {
        if (hand == null || _pandaCollider == null || !_pandaCollider.enabled) return;
        Vector3 p = hand.position;
        float speed = (p - last).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        last = p;
        if (Vector3.Distance(_pandaCollider.ClosestPoint(p), p) < petDistance && speed > 0.2f) Pet(haptic);
    }

    private void Pet(InputAction haptic)
    {
        if (_petTimer > 0f) return;
        _petTimer = petCooldown;
        panda.OnPetted();
        Buzz(haptic);
    }

    private bool IsPanda(Collider c) => c != null && c.transform.IsChildOf(panda.transform);

    private static void Buzz(InputAction haptic)
    {
        try { OpenXRInput.SendHapticImpulse(haptic, 0.5f, 0.12f); } catch { /* нет контроллера — без вибрации */ }
    }
}
