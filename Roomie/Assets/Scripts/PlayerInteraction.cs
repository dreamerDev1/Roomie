using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;
using UnityEngine.XR.OpenXR.Input;


public class PlayerInteraction : MonoBehaviour
{
    [SerializeField] private Transform rightHand;     
    [SerializeField] private Transform leftHand;      
    [SerializeField] private RoomScanner room;
    [SerializeField] private PandaBrain panda;
    [SerializeField] private FoodBowl bowl;
    [SerializeField] private SaveSystem save;
    [SerializeField] private Transform reticle;       

    [Header("Поглаживание рукой")]
    [SerializeField] private float petDistance = 0.25f;
    [SerializeField] private float petCooldown = 1.2f;

    
    private InputAction _trigger, _leftTrigger, _buttonA, _buttonB, _hapticRight, _hapticLeft;
    private readonly List<GameObject> _markViews = new List<GameObject>();
    private int _shownMarks = -1;
    private Collider _pandaCollider;
    private Vector3 _lastRight, _lastLeft;
    private float _petTimer;

    // Отслеживание рук
    private readonly HandInput _handR = new HandInput(Handedness.Right);
    private readonly HandInput _handL = new HandInput(Handedness.Left);
    private Transform _head;
    private Vector3 _lastPalmL;
    private float _raiseTimer, _callTimer;

    
    private Transform _panel, _panelHome;
    private Vector3 _panelPos;
    private Quaternion _panelRot;

    private void Awake()
    {
        _trigger = new InputAction("Trigger", InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
        _leftTrigger = new InputAction("LeftTrigger", InputActionType.Button, "<XRController>{LeftHand}/triggerPressed");
        _buttonA = new InputAction("A", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        _buttonB = new InputAction("B", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
        _hapticRight = new InputAction("HapticRight", InputActionType.PassThrough, "<XRController>{RightHand}/haptic");
        _hapticLeft = new InputAction("HapticLeft", InputActionType.PassThrough, "<XRController>{LeftHand}/haptic");
    }

    private void OnEnable()
    {
        _trigger.Enable(); _leftTrigger.Enable(); _buttonA.Enable(); _buttonB.Enable(); _hapticRight.Enable(); _hapticLeft.Enable();
    }

    private void OnDisable()
    {
        _trigger.Disable(); _leftTrigger.Disable(); _buttonA.Disable(); _buttonB.Disable(); _hapticRight.Disable(); _hapticLeft.Disable();
    }

    private void Start()
    {
        _pandaCollider = panda.GetComponentInChildren<Collider>(true);
        if (Camera.main != null) _head = Camera.main.transform;

       
        var needsPanel = FindAnyObjectByType<NeedsPanel>(FindObjectsInactive.Include);
        if (needsPanel != null)
        {
            _panel = needsPanel.transform;
            _panelHome = _panel.parent;
            _panelPos = _panel.localPosition;
            _panelRot = _panel.localRotation;
            _panel.SetParent(null, true);
            _panel.gameObject.SetActive(true);
        }
    }

    private void LateUpdate()
    {
        if (_panel == null) return;
        if (_panelHome != null && _panelHome.gameObject.activeInHierarchy)
            _panel.SetPositionAndRotation(_panelHome.TransformPoint(_panelPos), _panelHome.rotation * _panelRot);
        else if (_handL.Tracked && _head != null)
        {
            Vector3 pos = _handL.Palm + Vector3.up * 0.12f;
            _panel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - _head.position, Vector3.up));
        }
    }

    private void Update()
    {
        _petTimer -= Time.deltaTime;
        _callTimer -= Time.deltaTime;
        _handR.Update();
        _handL.Update();
        if (rightHand == null || !room.Ready) { reticle.gameObject.SetActive(false); return; }

        
        Vector3 origin = rightHand.position;
        Vector3 dir = rightHand.forward;
        if (_handR.Tracked && _head != null)
        {
            Vector3 shoulder = _head.position + Vector3.down * 0.25f + _head.right * 0.15f;
            origin = _handR.Palm;
            dir = (_handR.Palm - shoulder).normalized;
        }
        bool hitSomething = Physics.Raycast(origin, dir, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore);
        bool onPanda = hitSomething && IsPanda(hit.collider);

        bool onFloor = false;
        Vector3 floorPoint = Vector3.zero;
        var floor = new Plane(Vector3.up, new Vector3(0f, room.FloorY, 0f));
        if (!onPanda && floor.Raycast(new Ray(origin, dir), out float floorDist) && floorDist < 6f)
        {
            floorPoint = origin + dir * floorDist;
            
            bool blocked = hitSomething && hit.distance < floorDist - 0.05f && hit.normal.y < 0.7f;
            onFloor = !blocked && room.IsInside(floorPoint);
        }

        reticle.gameObject.SetActive(onFloor);
        if (onFloor) reticle.position = floorPoint + Vector3.up * 0.005f;

        bool rightClick = _trigger.WasPressedThisFrame() || _handR.PinchStarted;
        if (rightClick && onFloor)
        {
            bowl.PlaceAndFill(floorPoint);
            save.Stats.feeds++;
            panda.OnBowlFilled();
            Buzz(_hapticRight);
        }

        if ((_buttonA.WasPressedThisFrame() || _handR.PinchStarted) && onPanda) Pet(_hapticRight);
        if (_buttonB.WasPressedThisFrame()) { panda.OnCalled(); Buzz(_hapticRight); }
        CheckRaisedHand();

        
        if (_leftTrigger.WasPressedThisFrame() && leftHand != null && room.ToggleMark(leftHand.position + Vector3.down * 0.03f))
            Buzz(_hapticLeft);
        
        if (_handL.Tracked)
        {
            float palmSpeed = (_handL.Palm - _lastPalmL).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            _lastPalmL = _handL.Palm;
            if (_handL.PinchStarted && palmSpeed < 0.15f) room.ToggleMark(_handL.Palm + Vector3.down * 0.02f);
        }
        if (_shownMarks != room.Marks.Count) ShowMarks();

        CheckStroke(_handR.Tracked ? _handR.Palm : rightHand.position, ref _lastRight, _hapticRight);
        if (_handL.Tracked || leftHand != null)
            CheckStroke(_handL.Tracked ? _handL.Palm : leftHand.position, ref _lastLeft, _hapticLeft);
    }

    
    private void CheckRaisedHand()
    {
        if (_head == null) return;
        float top = _head.position.y + 0.05f;
        bool raised = (_handR.Tracked && _handR.Palm.y > top) || (_handL.Tracked && _handL.Palm.y > top);
        _raiseTimer = raised ? _raiseTimer + Time.deltaTime : 0f;
        if (_raiseTimer > 0.5f && _callTimer <= 0f)
        {
            panda.OnCalled();
            _callTimer = 3f;
            _raiseTimer = 0f;
        }
    }

   
    private void ShowMarks()
    {
        foreach (var v in _markViews) Destroy(v);
        _markViews.Clear();
        foreach (var m in room.Marks)
        {
            var v = Instantiate(reticle.gameObject, m + Vector3.up * 0.005f, Quaternion.identity);
            v.name = "Mark";
            v.transform.localScale = new Vector3(0.3f, 0.002f, 0.3f);
            v.SetActive(true);
            _markViews.Add(v);
        }
        _shownMarks = room.Marks.Count;
    }

    private void CheckStroke(Vector3 p, ref Vector3 last, InputAction haptic)
    {
        if (_pandaCollider == null || !_pandaCollider.enabled) return;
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
