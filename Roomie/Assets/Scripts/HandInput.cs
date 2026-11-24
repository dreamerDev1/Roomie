using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

// Руки без контроллеров (отслеживание рук Quest через XR Hands):
// где ладонь и сведены ли большой и указательный пальцы («щипок»).
public class HandInput
{
    public bool Tracked;          // рука видна шлему
    public Vector3 Palm;          // центр ладони в мире
    public bool Pinch;            // пальцы сведены
    public bool PinchStarted;     // свели пальцы в этом кадре

    private readonly Handedness _side;
    private static XRHandSubsystem _hands;
    private static readonly List<XRHandSubsystem> _found = new List<XRHandSubsystem>();
    private static Transform _origin;

    public HandInput(Handedness side) { _side = side; }

    public void Update()
    {
        PinchStarted = false;
        Tracked = false;
        if (_hands == null || !_hands.running)
        {
            SubsystemManager.GetSubsystems(_found);
            _hands = _found.Find(s => s.running);
        }
        if (_origin == null)
        {
            var xr = Object.FindAnyObjectByType<XROrigin>();
            if (xr != null) _origin = xr.transform;
        }
        if (_hands == null) { Pinch = false; return; }

        XRHand hand = _side == Handedness.Left ? _hands.leftHand : _hands.rightHand;
        if (!hand.isTracked
            || !Joint(hand, XRHandJointID.Palm, out Vector3 palm)
            || !Joint(hand, XRHandJointID.ThumbTip, out Vector3 thumb)
            || !Joint(hand, XRHandJointID.IndexTip, out Vector3 index))
        {
            Pinch = false;
            return;
        }

        Tracked = true;
        Palm = palm;
        float gap = Vector3.Distance(thumb, index);
        bool now = Pinch ? gap < 0.04f : gap < 0.02f;   // запас, чтобы щипок не «дребезжал»
        PinchStarted = now && !Pinch;
        Pinch = now;
    }

    // Суставы приходят относительно XR Origin — переводим в мировые координаты
    private static bool Joint(XRHand hand, XRHandJointID id, out Vector3 position)
    {
        position = default;
        if (!hand.GetJoint(id).TryGetPose(out Pose pose)) return false;
        position = _origin != null ? _origin.TransformPoint(pose.position) : pose.position;
        return true;
    }
}
