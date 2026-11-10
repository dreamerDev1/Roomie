using UnityEngine;

// Пушистость: поверх модели панды рисуется несколько «слоёв» шерсти (шейдер Roomie/FurShell).
// Слои — копии той же модели со скелетом, поэтому шерсть двигается вместе с пандой.
// furMesh готовит редактор (SetupRoomie): без усов, глаз и зубов, с координатами позы покоя для рисунка волосков.
public class PandaFur : MonoBehaviour
{
    [SerializeField] private Shader furShader;
    [SerializeField] private Texture2D baseTexture;
    [SerializeField] private Texture2D furMask;
    [SerializeField] private Mesh furMesh;
    [SerializeField] private int shells = 12;
    [SerializeField] private float furLength = 0.007f;  // м, длина шерсти
    [SerializeField] private float density = 380f;     // волосков на размер модели
    [SerializeField] private float thickness = 0.9f;

    private readonly System.Collections.Generic.List<(SkinnedMeshRenderer source, SkinnedMeshRenderer shell)> _shells = new();

    // Слои видны только вместе с самой моделью (панда появляется не сразу)
    private void LateUpdate()
    {
        foreach (var (source, shell) in _shells) shell.enabled = source.enabled;
    }

    private void Start()
    {
        if (furShader == null) return;
        foreach (var source in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            float lengthOS = furLength / Mathf.Max(0.0001f, source.transform.lossyScale.x);
            var mesh = furMesh != null ? furMesh : WithoutBareParts(source);
            if (mesh == null) continue;
            for (int i = 1; i <= shells; i++)
            {
                var go = new GameObject($"Fur_{i}");
                go.transform.SetParent(source.transform.parent, false);
                go.transform.localPosition = source.transform.localPosition;
                go.transform.localRotation = source.transform.localRotation;
                go.transform.localScale = source.transform.localScale;

                var shell = go.AddComponent<SkinnedMeshRenderer>();
                shell.sharedMesh = mesh;
                shell.bones = source.bones;
                shell.rootBone = source.rootBone;
                shell.localBounds = source.localBounds;
                shell.updateWhenOffscreen = true;
                shell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                shell.receiveShadows = true;

                var mat = new Material(furShader);
                mat.SetTexture("_BaseMap", baseTexture);
                mat.SetTexture("_FurMask", furMask);
                mat.SetFloat("_Shell", i / (float)shells);
                mat.SetFloat("_FurLength", lengthOS);
                mat.SetFloat("_Density", density);
                mat.SetFloat("_Thickness", thickness);
                mat.renderQueue = 2450 + i;
                var mats = new Material[source.sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                shell.sharedMaterials = mats;
                shell.enabled = source.enabled;
                _shells.Add((source, shell));
            }
        }
    }

    // Копия модели без усов, глаз и зубов: на них шерсть не нужна (у тонких усов слои выглядят как лесенка)
    private static Mesh WithoutBareParts(SkinnedMeshRenderer source)
    {
        var mesh = source.sharedMesh;
        if (!mesh.isReadable) return null;
        var bones = source.bones;
        var weights = mesh.boneWeights;
        if (weights == null || weights.Length != mesh.vertexCount) return null;
        var bare = new bool[mesh.vertexCount];
        for (int v = 0; v < bare.Length; v++)
        {
            int b = weights[v].boneIndex0;
            if (b < 0 || b >= bones.Length || bones[b] == null) continue;
            string n = bones[b].name;
            bare[v] = n.Contains("Whisker") || n.Contains("Eyeball") || n.Contains("Teeth");
        }
        var copy = Instantiate(mesh);
        copy.name = mesh.name + "_Fur";
        for (int sub = 0; sub < copy.subMeshCount; sub++)
        {
            var tris = copy.GetTriangles(sub);
            var kept = new System.Collections.Generic.List<int>(tris.Length);
            for (int i = 0; i < tris.Length; i += 3)
                if (!bare[tris[i]] && !bare[tris[i + 1]] && !bare[tris[i + 2]])
                { kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]); }
            copy.SetTriangles(kept, sub);
        }
        AddRestCoords(copy);
        return copy;
    }

    // Рисунок волосков привязан к позе покоя модели (UV2 — точка, UV3 — нормаль), а не к развёртке текстуры:
    // так волоски не вытягиваются в полосы там, где развёртка растянута, и не «плывут», когда лапы двигаются
    public static void AddRestCoords(Mesh mesh)
    {
        var verts = mesh.vertices;
        var normals = mesh.normals;
        var b = mesh.bounds;
        float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        var p = new System.Collections.Generic.List<Vector3>(verts.Length);
        for (int i = 0; i < verts.Length; i++) p.Add((verts[i] - b.center) / size);
        mesh.SetUVs(2, p);
        mesh.SetUVs(3, new System.Collections.Generic.List<Vector3>(normals));
    }
}
