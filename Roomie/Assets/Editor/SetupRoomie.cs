#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tools → Roomie → Build Scene: собирает сцену Roomie из готовых частей шаблона Mixed Reality
// (XR Origin с passthrough, AR Session, разрешения на скан комнаты) и скриптов игры.
public static class SetupRoomie
{
    const string ScenePath = "Assets/Scenes/Roomie.unity";
    const string RigPrefab = "Assets/MRTemplateAssets/Prefabs/MR Interaction Setup.prefab";
    const string PermissionsPrefab = "Assets/MRTemplateAssets/Prefabs/Permissions Manager Variant.prefab";
    const string PandaDir = "Assets/Panda/";
    const string MatDir = "Assets/Panda/Materials/";
    const string FontPath = "Assets/Fonts/RussoOne-Regular.ttf";
    const string GenDir = "Assets/Panda/Generated/";
    const string FoodDir = "Assets/Food/";
    const float PandaHeight = 0.5f;   // м
    const string MusicPath = "Assets/Audio/FriendsAndBenefits.mp3";

    [MenuItem("Tools/Roomie/Build Scene")]
    public static void Build()
    {
        System.IO.Directory.CreateDirectory(MatDir);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Свет
        var light = new GameObject("Directional Light", typeof(Light));
        light.GetComponent<Light>().type = LightType.Directional;
        light.GetComponent<Light>().shadows = LightShadows.Soft;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // XR Origin + AR Session из шаблона, разрешения на скан комнаты
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefab));
        var permissions = AssetDatabase.LoadAssetAtPath<GameObject>(PermissionsPrefab);
        if (permissions != null) PrefabUtility.InstantiatePrefab(permissions);
        foreach (var name in new[] { "Goal Manager", "Object Spawner" })
        {
            var t = FindDeep(rig.transform, name);
            if (t != null) t.gameObject.SetActive(false);
        }

        // Окклюзия из шаблона требует своих настроек (в его сцене) — у нас она не нужна
        foreach (var mb in rig.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb != null && mb.GetType().Name == "OcclusionManager") mb.enabled = false;

        var cam = rig.GetComponentInChildren<Camera>(true);
        Transform right = FindByNameContains(rig.transform, "Right Controller");
        Transform left = FindByNameContains(rig.transform, "Left Controller");

        // Логика игры
        var game = new GameObject("Roomie");
        var room = game.AddComponent<RoomScanner>();
        var needs = game.AddComponent<PandaNeeds>();
        var save = game.AddComponent<SaveSystem>();
        Set(room, "head", cam != null ? cam.transform : null);
        Set(save, "needs", needs);

        var bowl = CreateBowl();
        var panda = CreatePanda();
        var brain = panda.GetComponent<PandaBrain>();
        Set(brain, "room", room);
        Set(brain, "needs", needs);
        Set(brain, "save", save);
        Set(brain, "bowl", bowl);
        Set(brain, "visual", panda.transform.Find("Visual"));
        Set(brain, "body", panda.GetComponent<PandaBody>());

        var reticle = CreateReticle();
        var input = game.AddComponent<PlayerInteraction>();
        Set(input, "rightHand", right);
        Set(input, "leftHand", left);
        Set(input, "room", room);
        Set(input, "panda", brain);
        Set(input, "bowl", bowl);
        Set(input, "save", save);
        Set(input, "reticle", reticle);

        CreatePanel(left, cam, needs, brain, room, save);
        AddMusic();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Debug.Log($"[Roomie] Сцена собрана: {ScenePath}. Контроллеры: правый {(right != null ? right.name : "НЕТ")}, левый {(left != null ? left.name : "НЕТ")}, камера {(cam != null ? cam.name : "НЕТ")}");
    }

    // Tools → Roomie → Add Music: в открытую сцену — фоновую мелодию
    [MenuItem("Tools/Roomie/Add Music")]
    public static void AddMusicToScene()
    {
        var scene = SceneManager.GetActiveScene();
        AddMusic();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void AddMusic()
    {
        // Музыка: длинный трек не грузим в память целиком, а проигрываем потоком
        if (AssetImporter.GetAtPath(MusicPath) is AudioImporter ai && ai.defaultSampleSettings.loadType != AudioClipLoadType.Streaming)
        {
            var settings = ai.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming;
            ai.defaultSampleSettings = settings;
            ai.SaveAndReimport();
        }
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(MusicPath);
        if (clip == null) { Debug.LogError("[Roomie] Нет " + MusicPath); return; }
        var oldMusic = GameObject.Find("Music");
        if (oldMusic != null) Object.DestroyImmediate(oldMusic);
        var music = new GameObject("Music");
        var source = music.AddComponent<AudioSource>();
        source.clip = clip;
        source.playOnAwake = false;
        music.AddComponent<BackgroundMusic>();
        Debug.Log("[Roomie] Добавлена фоновая музыка");
    }

    // ---------- Панда ----------

    static GameObject CreatePanda()
    {
        var root = new GameObject("Panda");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);

        string model = AssetDatabase.FindAssets("t:Model", new[] { PandaDir.TrimEnd('/') })
            .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        GameObject body;
        if (model != null)
        {
            // Шерсти нужен доступ к костям вершин модели — включаем Read/Write у FBX
            if (AssetImporter.GetAtPath(model) is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }
            body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
            body.transform.SetParent(visual.transform, false);
            ConvertMaterials(body);
            var furMesh = PrepareMeshes(body);
            foreach (var a in body.GetComponentsInChildren<Animator>()) a.enabled = a.runtimeAnimatorController != null;
            root.AddComponent<PandaFace>();
            root.AddComponent<PandaBody>();
            var fur = root.AddComponent<PandaFur>();
            Set(fur, "furMesh", furMesh);
            Set(fur, "furShader", Shader.Find("Roomie/FurShell"));
            Set(fur, "baseTexture", PandaTexture());
            Set(fur, "furMask", AssetDatabase.LoadAssetAtPath<Texture2D>(PandaDir + "FurMask.png"));
        }
        else
        {
            body = Placeholder();
            body.transform.SetParent(visual.transform, false);
        }

        // Подгоняем размер: панда высотой PandaHeight, стоит на полу, смотрит вперёд (+Z)
        var bounds = Bounds(body);
        float scale = bounds.size.y > 0.001f ? PandaHeight / bounds.size.y : 1f;
        body.transform.localScale *= scale;
        bounds = Bounds(body);
        body.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        foreach (var r in body.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var col = root.AddComponent<CapsuleCollider>();
        bounds = Bounds(body);
        col.center = new Vector3(0f, bounds.size.y * 0.5f, 0f);
        col.height = bounds.size.y;
        col.radius = Mathf.Min(bounds.extents.x, bounds.extents.z, bounds.size.y * 0.5f);
        root.AddComponent<PandaBrain>();

        // Стебель бамбука, который панда держит в лапах, когда ест
        var held = BambooModel("BambooStalk.fbx", 0.17f, true);
        if (held != null && root.GetComponent<PandaBody>() != null)
        {
            held.name = "HeldBamboo";
            held.transform.SetParent(root.transform, false);
            Set(root.GetComponent<PandaBody>(), "heldFood", held.transform);
        }
        return root;
    }

    // Меш панды без усов (для самой модели) и без усов, глаз и зубов (для слоёв шерсти).
    // Вершины узнаём по костям, к которым они привязаны: Bip001_Whiskers_*, Bip001_Eyeball_*, Bip001_Teeth_*.
    static Mesh PrepareMeshes(GameObject body)
    {
        var smr = body.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null || smr.sharedMesh == null) return null;
        System.IO.Directory.CreateDirectory(GenDir);
        var src = smr.sharedMesh;
        var clean = Without(src, smr.bones, "PandaBody", "Whisker");
        smr.sharedMesh = SaveMesh(clean, GenDir + "PandaBody.asset");
        var fur = Without(src, smr.bones, "PandaFur", "Whisker", "Eyeball", "Teeth", "Tongue");
        PandaFur.AddRestCoords(fur);
        return SaveMesh(fur, GenDir + "PandaFur.asset");
    }

    static Mesh Without(Mesh src, Transform[] bones, string name, params string[] boneNames)
    {
        var weights = src.boneWeights;
        var bad = new bool[src.vertexCount];
        for (int v = 0; v < bad.Length && v < weights.Length; v++)
        {
            int b = weights[v].boneIndex0;
            if (b < 0 || b >= bones.Length || bones[b] == null) continue;
            foreach (var n in boneNames) if (bones[b].name.Contains(n)) bad[v] = true;
        }
        var copy = Object.Instantiate(src);
        copy.name = name;
        int removed = 0;
        for (int sub = 0; sub < copy.subMeshCount; sub++)
        {
            var tris = copy.GetTriangles(sub);
            var kept = new System.Collections.Generic.List<int>(tris.Length);
            for (int i = 0; i < tris.Length; i += 3)
            {
                if (bad[tris[i]] || bad[tris[i + 1]] || bad[tris[i + 2]]) { removed++; continue; }
                kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
            }
            copy.SetTriangles(kept, sub);
        }
        Debug.Log($"[Roomie] {name}: убрано треугольников {removed} ({string.Join(", ", boneNames)})");
        return copy;
    }

    static Mesh SaveMesh(Mesh mesh, string path)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // Временная панда из простых фигур, пока нет модели
    static GameObject Placeholder()
    {
        var red = Mat("Panda_Red", new Color(0.78f, 0.33f, 0.16f));
        var dark = Mat("Panda_Dark", new Color(0.18f, 0.1f, 0.08f));
        var white = Mat("Panda_White", new Color(0.95f, 0.92f, 0.86f));
        var root = new GameObject("PlaceholderPanda");
        Part(root, PrimitiveType.Sphere, red, new Vector3(0, 0.22f, 0), new Vector3(0.3f, 0.3f, 0.36f));       // тело
        Part(root, PrimitiveType.Sphere, red, new Vector3(0, 0.42f, 0.12f), new Vector3(0.24f, 0.22f, 0.22f)); // голова
        Part(root, PrimitiveType.Sphere, white, new Vector3(0, 0.39f, 0.22f), new Vector3(0.12f, 0.08f, 0.06f)); // морда
        Part(root, PrimitiveType.Sphere, dark, new Vector3(0, 0.41f, 0.25f), new Vector3(0.035f, 0.025f, 0.02f)); // нос
        foreach (float s in new[] { -1f, 1f })
        {
            Part(root, PrimitiveType.Sphere, dark, new Vector3(0.05f * s, 0.45f, 0.225f), new Vector3(0.03f, 0.035f, 0.02f)); // глаза
            Part(root, PrimitiveType.Sphere, white, new Vector3(0.08f * s, 0.47f, 0.2f), new Vector3(0.05f, 0.03f, 0.02f));  // брови
            Part(root, PrimitiveType.Sphere, red, new Vector3(0.09f * s, 0.54f, 0.1f), new Vector3(0.07f, 0.07f, 0.03f));    // уши
            Part(root, PrimitiveType.Capsule, dark, new Vector3(0.09f * s, 0.06f, 0.1f), new Vector3(0.07f, 0.06f, 0.07f));  // лапы
            Part(root, PrimitiveType.Capsule, dark, new Vector3(0.09f * s, 0.06f, -0.1f), new Vector3(0.07f, 0.06f, 0.07f));
        }
        var tail = Part(root, PrimitiveType.Capsule, red, new Vector3(0, 0.2f, -0.24f), new Vector3(0.08f, 0.14f, 0.08f));
        tail.transform.localRotation = Quaternion.Euler(-60f, 0, 0);
        return root;
    }

    static GameObject Part(GameObject parent, PrimitiveType type, Material mat, Vector3 pos, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // Материалы модели со Sketchfab → URP Lit (иначе будут розовыми)
    static void ConvertMaterials(GameObject body)
    {
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var src = mats[i];
                if (src == null) continue;
                if (src.name.StartsWith("URP_")) continue;
                string path = MatDir + "URP_" + Safe(src.name) + ".mat";
                var dst = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (dst == null)
                {
                    dst = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(dst, path);
                }
                var tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
                var cute = PandaTexture();
                if (cute != null) tex = cute;   // перерисованная текстура (крупнее зрачки, теплее цвет)
                if (tex != null) dst.SetTexture("_BaseMap", tex);
                dst.SetColor("_BaseColor", tex != null ? Color.white : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white));
                var normal = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null;
                if (normal != null) { dst.SetTexture("_BumpMap", normal); dst.EnableKeyword("_NORMALMAP"); }
                dst.SetFloat("_Smoothness", 0.1f);
                EditorUtility.SetDirty(dst);
                mats[i] = dst;
            }
            r.sharedMaterials = mats;
        }
    }

    static Texture2D PandaTexture()
    {
        var cute = AssetDatabase.LoadAssetAtPath<Texture2D>(PandaDir + "mei_panda_cute.png");
        return cute != null ? cute : AssetDatabase.LoadAssetAtPath<Texture2D>(PandaDir + "mei_panda_diff.png");
    }

    // ---------- Бамбук, прицел ----------

    static FoodBowl CreateBowl()
    {
        var bowl = new GameObject("FoodBowl");
        var food = BambooModel("BambooBundle.fbx", 0.26f, false);
        if (food == null) food = SimpleBamboo();
        food.name = "Bamboo";
        food.transform.SetParent(bowl.transform, false);
        var fb = bowl.AddComponent<FoodBowl>();
        Set(fb, "food", food);
        return fb;
    }

    // Модель бамбука из набора (Assets/Food). size — длина (стебель) или ширина (кучка), м
    static GameObject BambooModel(string file, float size, bool upright)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FoodDir + file);
        if (model == null) { Debug.LogWarning("[Roomie] Нет " + FoodDir + file); return null; }
        PrepareFoodTextures();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        BambooMaterials(go);
        var holder = new GameObject(System.IO.Path.GetFileNameWithoutExtension(file));
        go.transform.SetParent(holder.transform, false);
        var b = Bounds(go);
        float current = upright ? b.size.y : Mathf.Max(b.size.x, b.size.z);
        if (current > 0.0001f) go.transform.localScale *= size / current;
        b = Bounds(go);
        go.transform.position -= upright ? b.center : new Vector3(b.center.x, b.min.y, b.center.z);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return holder;
    }

    static void PrepareFoodTextures()
    {
        if (AssetImporter.GetAtPath(FoodDir + "BambooStalk_N.png") is TextureImporter n && n.textureType != TextureImporterType.NormalMap)
        { n.textureType = TextureImporterType.NormalMap; n.SaveAndReimport(); }
        if (AssetImporter.GetAtPath(FoodDir + "BambooLeaves.png") is TextureImporter l && !l.alphaIsTransparency)
        { l.alphaIsTransparency = true; l.SaveAndReimport(); }
    }

    static void BambooMaterials(GameObject go)
    {
        var stalk = FoodMat("Bamboo_Stalk", "BambooStalk.png", "BambooStalk_N.png", false);
        var branch = FoodMat("Bamboo_Branch", "BambooBranch.png", null, false);
        var leaves = FoodMat("Bamboo_Leaves", "BambooLeaves.png", null, true);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                mats[i] = n.Contains("alpha") ? leaves : n.Contains("branch") ? branch : stalk;
            }
            r.sharedMaterials = mats;
        }
    }

    static Material FoodMat(string name, string texture, string normal, bool cutout)
    {
        var m = Mat(name, Color.white);
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FoodDir + texture));
        if (normal != null)
        {
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FoodDir + normal));
            m.EnableKeyword("_NORMALMAP");
        }
        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);   // листья видно с обеих сторон
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = 2450;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    // Запасной бамбук из цилиндров, если модели нет
    static GameObject SimpleBamboo()
    {
        var food = new GameObject("Bamboo");
        var green = Mat("Bamboo", new Color(0.45f, 0.7f, 0.25f));
        for (int i = 0; i < 5; i++)
        {
            var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(stick.GetComponent<Collider>());
            stick.transform.SetParent(food.transform, false);
            float a = i * 72f * Mathf.Deg2Rad;
            stick.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.035f, 0.02f, Mathf.Sin(a) * 0.035f);
            stick.transform.localRotation = Quaternion.Euler(85f, i * 72f, 0f);
            stick.transform.localScale = new Vector3(0.015f, 0.06f, 0.015f);
            stick.GetComponent<Renderer>().sharedMaterial = green;
        }
        return food;
    }

    static Transform CreateReticle()
    {
        var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(r.GetComponent<Collider>());
        r.name = "Reticle";
        r.transform.localScale = new Vector3(0.12f, 0.002f, 0.12f);
        var m = Mat("Reticle", new Color(0.6f, 1f, 0.6f, 0.6f));
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        r.GetComponent<Renderer>().sharedMaterial = m;
        r.SetActive(false);
        return r.transform;
    }

    // ---------- Панель на левой руке ----------

    static void CreatePanel(Transform left, Camera cam, PandaNeeds needs, PandaBrain brain, RoomScanner room, SaveSystem save)
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath) ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        var go = new GameObject("NeedsPanel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        var rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(320, 290);
        if (left != null) go.transform.SetParent(left, false);
        rect.localPosition = new Vector3(0f, 0.07f, 0.03f);
        rect.localRotation = Quaternion.Euler(35f, 0f, 0f);
        rect.localScale = Vector3.one * 0.0004f;

        var bg = Child(go.transform, "Background", Vector2.zero, rect.sizeDelta).gameObject.AddComponent<Image>();
        bg.sprite = sprite; bg.type = Image.Type.Sliced; bg.color = new Color(0.12f, 0.08f, 0.07f, 0.85f);

        var title = Label(go.transform, "Title", font, 30, new Vector2(0, 88), new Vector2(300, 40), new Color(1f, 0.75f, 0.45f));
        title.text = "Roomie";
        var fullness = Bar(go.transform, "Сытость", font, sprite, 42, new Color(0.95f, 0.6f, 0.2f));
        var mood = Bar(go.transform, "Настроение", font, sprite, 4, new Color(0.95f, 0.45f, 0.6f));
        var energy = Bar(go.transform, "Энергия", font, sprite, -34, new Color(0.45f, 0.75f, 0.95f));
        var status = Label(go.transform, "Status", font, 20, new Vector2(0, -70), new Vector2(300, 28), Color.white);
        var places = Label(go.transform, "Places", font, 16, new Vector2(0, -96), new Vector2(300, 24), new Color(1f, 1f, 1f, 0.7f));

        // Кнопки «Скан комнаты» и «Выход» — нажимаются лучом правого контроллера или рукой
        go.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
        var scanButton = PanelButton(go.transform, "ScanButton", "Скан комнаты", font, sprite, -76, new Color(0.3f, 0.55f, 0.4f));
        var quitButton = PanelButton(go.transform, "QuitButton", "Выход", font, sprite, 76, new Color(0.75f, 0.3f, 0.25f));

        var panel = go.AddComponent<NeedsPanel>();
        UnityEditor.Events.UnityEventTools.AddPersistentListener(scanButton.onClick, room.ScanRoom);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(quitButton.onClick, panel.QuitGame);
        Set(panel, "needs", needs);
        Set(panel, "panda", brain);
        Set(panel, "room", room);
        Set(panel, "save", save);
        Set(panel, "fullnessBar", fullness);
        Set(panel, "moodBar", mood);
        Set(panel, "energyBar", energy);
        Set(panel, "status", status);
        Set(panel, "places", places);
    }

    static Button PanelButton(Transform parent, string name, string text, Font font, Sprite sprite, float x, Color color)
    {
        var go = Child(parent, name, new Vector2(x, -128), new Vector2(140, 34)).gameObject;
        var image = go.AddComponent<Image>();
        image.sprite = sprite; image.type = Image.Type.Sliced; image.color = color;
        var label = Label(go.transform, "Text", font, 18, Vector2.zero, new Vector2(140, 34), Color.white);
        label.text = text;
        return go.AddComponent<Button>();
    }

    static Image Bar(Transform parent, string name, Font font, Sprite sprite, float y, Color color)
    {
        var label = Label(parent, name + "Label", font, 18, new Vector2(-90, y), new Vector2(120, 26), Color.white);
        label.text = name;
        label.alignment = TextAnchor.MiddleLeft;
        var back = Child(parent, name + "Back", new Vector2(60, y), new Vector2(170, 18)).gameObject.AddComponent<Image>();
        back.sprite = sprite; back.type = Image.Type.Sliced; back.color = new Color(1f, 1f, 1f, 0.15f);
        var fill = Child(parent, name + "Fill", new Vector2(60, y), new Vector2(170, 18)).gameObject.AddComponent<Image>();
        fill.sprite = sprite; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.color = color;
        return fill;
    }

    static Text Label(Transform parent, string name, Font font, int size, Vector2 pos, Vector2 box, Color color)
    {
        var t = Child(parent, name, pos, box).gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    static RectTransform Child(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = go.GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchoredPosition = pos;
        r.sizeDelta = size;
        return r;
    }

    // ---------- Утилиты ----------

    static Material Mat(string name, Color color)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.2f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Set(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[Roomie] Нет поля {field} у {target.GetType().Name}"); return; }
        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Transform FindByNameContains(Transform root, string part)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name.Contains(part)) return t;
        return null;
    }

    static string Safe(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }
}
#endif
