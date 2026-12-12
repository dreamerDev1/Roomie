#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Tools → Roomie → Snapshot Panda: в режиме Play снимает панду (морду и в полный рост) в файлы Builds/panda_*.png.
// Tools → Roomie → Snapshot Poses: снимки поз — на четырёх лапах, шаг, сидит с бамбуком, стоит, спит клубком (Builds/pose_*.png).
public static class PandaSnapshot
{
    [MenuItem("Tools/Roomie/Snapshot Panda")]
    static void Snap()
    {
        var panda = Object.FindFirstObjectByType<PandaBrain>();
        if (panda == null) { Debug.LogError("[Roomie] Нет панды на сцене"); return; }
        Transform head = null, eyeL = null, eyeR = null;
        foreach (var t in panda.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Bip001_Head") head = t;
            if (t.name == "Bip001_Eyeball_L") eyeL = t;
            if (t.name == "Bip001_Eyeball_R") eyeR = t;
        }
        Vector3 up = panda.transform.up;
        Vector3 center = panda.transform.position + up * 0.25f;
        Vector3 forward = panda.transform.forward;
        if (head != null && eyeL != null && eyeR != null)
            forward = Vector3.ProjectOnPlane((eyeL.position + eyeR.position) * 0.5f - head.position, up).normalized;

        var layers = new System.Collections.Generic.Dictionary<GameObject, int>();
        foreach (var t in panda.GetComponentsInChildren<Transform>(true)) { layers[t.gameObject] = t.gameObject.layer; t.gameObject.layer = 31; }

        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds"));
        Directory.CreateDirectory(dir);
        Vector3 face = head != null ? (eyeL.position + eyeR.position) * 0.5f : center;
        Shot(face + forward * 0.35f + up * 0.03f, face, Path.Combine(dir, "panda_face.png"));
        Shot(center + forward * 1.1f + up * 0.15f, center, Path.Combine(dir, "panda_body.png"));
        Shot(center + (forward + panda.transform.right).normalized * 1.1f + up * 0.2f, center, Path.Combine(dir, "panda_side.png"));
        foreach (var kv in layers) kv.Key.layer = kv.Value;
        Debug.Log("[Roomie] Снимки панды сохранены в " + dir);
    }

    // Позы снимаем по одной: ставим позу, ждём пару кадров (кожа модели пересчитывается раз в кадр), снимаем
    static readonly (string name, float q, float s, float a, float gait, float phase, float h, float z)[] PoseList =
    {
        ("quad", 1, 0, 0, 0, 0, 0, 0), ("walk1", 1, 0, 0, 1, 0.1f, 0, 0), ("walk2", 1, 0, 0, 1, 0.6f, 0, 0),
        ("sit", 0, 1, 0, 0, 0, 1, 0), ("stand", 0, 0, 1, 0, 0, 0, 0), ("sleep", 1, 0, 0, 0, 0, 0, 1),
    };
    static PandaBody _body;
    static int _step, _frame;

    [MenuItem("Tools/Roomie/Snapshot Poses")]
    static void Poses()
    {
        var panda = Object.FindFirstObjectByType<PandaBrain>();
        _body = panda != null ? panda.GetComponent<PandaBody>() : null;
        if (_body == null || !Application.isPlaying) { Debug.LogError("[Roomie] Нужен режим Play и панда с PandaBody"); return; }
        _step = 0;
        StartPose();
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void StartPose()
    {
        var p = PoseList[_step];
        _body.PoseNow(p.q, p.s, p.a, p.gait, p.phase, p.h, p.z);
        _frame = Time.frameCount;
    }

    static void Tick()
    {
        if (_body == null || !Application.isPlaying) { EditorApplication.update -= Tick; return; }
        if (Time.frameCount < _frame + 4) return;

        var panda = _body.transform;
        var visual = panda.Find("Visual");
        var vPos = visual.localPosition; var vRot = visual.localRotation;
        visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;   // выпрямить (если спит или прыгает)
        var layers = new System.Collections.Generic.Dictionary<GameObject, int>();
        foreach (var t in panda.GetComponentsInChildren<Transform>(true)) { layers[t.gameObject] = t.gameObject.layer; t.gameObject.layer = 31; }

        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds"));
        Directory.CreateDirectory(dir);
        Vector3 up = panda.up, fwd = panda.forward, right = panda.right;
        Vector3 c = panda.position + up * 0.17f;
        string name = PoseList[_step].name;
        Shot(c + (fwd * 0.8f + right * 0.6f).normalized * 1.0f + up * 0.25f, c, Path.Combine(dir, $"pose_{name}_a.png"));
        Shot(c + right * 1.0f + up * 0.05f, c, Path.Combine(dir, $"pose_{name}_s.png"));

        foreach (var kv in layers) kv.Key.layer = kv.Value;
        visual.localPosition = vPos; visual.localRotation = vRot;

        _step++;
        if (_step < PoseList.Length) { StartPose(); return; }
        _body.debugPose = false;
        EditorApplication.update -= Tick;
        Debug.Log("[Roomie] Снимки поз сохранены в " + dir);
    }

    static void Shot(Vector3 from, Vector3 at, string path)
    {
        var go = new GameObject("SnapshotCamera");
        var cam = go.AddComponent<Camera>();
        cam.transform.position = from;
        cam.transform.LookAt(at);
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.01f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f, 1f);
        cam.stereoTargetEye = StereoTargetEyeMask.None;
        cam.cullingMask = 1 << 31;   // только панда (на время снимка она на слое 31)
        var rt = new RenderTexture(768, 768, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(768, 768, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 768, 768), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
    }
}
#endif
