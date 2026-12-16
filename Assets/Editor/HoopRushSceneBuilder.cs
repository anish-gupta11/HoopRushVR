using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Builds the Court scene from scratch: environment, XR rig, ball rack, hoop, score UI and game manager.
/// Menu: Hoop Rush/Build Court Scene. Re-running it regenerates the scene and the generated assets.
/// Player stands at the origin facing +Z; the hoop is in front of them.
/// </summary>
public static class HoopRushSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Court.unity";
    const string GeneratedDir = "Assets/Generated";
    const string XriSamples = "Assets/Samples/XR Interaction Toolkit/3.6.1";

    // Real hoops are 3.05 m high; a lower rim is easier while learning to throw with hands.
    const float RimHeight = 2.6f;
    const float HoopDistance = 4.5f;
    const float RimRadius = 0.23f;
    const string PolyHaven = "Assets/ThirdParty/PolyHaven";

    [MenuItem("Hoop Rush/Import TMP Essentials")]
    public static void ImportTmpEssentials()
    {
        if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
            return;
        string pkg = System.IO.Directory.GetFiles(System.IO.Path.GetFullPath("Packages/com.unity.ugui"),
            "TMP Essential Resources.unitypackage", System.IO.SearchOption.AllDirectories).FirstOrDefault();
        if (pkg == null)
        {
            Debug.LogError("[HoopRush] TMP Essential Resources package not found");
            return;
        }
        AssetDatabase.ImportPackage(pkg, false);
        Debug.Log("[HoopRush] Imported TMP Essential Resources");
    }

    [MenuItem("Hoop Rush/Build Court Scene")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Hoop Rush", "Stop Play mode first (press the Play button at the top), then build the scene again.", "OK");
            return;
        }

        EnsureFolder("Assets/Scenes");
        EnsureFolder(GeneratedDir);

        AddTag("Ground");   // the court floor: a shot that touches them without scoring is a miss
        PrepareThirdPartyTextures();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Materials. Most textures are generated in code and saved to Assets/Generated. The court markings are
        // painted over a real hardwood photo, and its normal map adds plank detail (CC0 textures from Poly Haven).
        var wood = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PolyHaven}/laminate_floor_02_diff_1k.jpg");
        var floorMat = MakeMaterial("Floor", Color.white, 0.6f);   // polished hardwood
        floorMat.mainTexture = SaveTexture(CourtTexture(wood), "CourtTex", alpha: false, repeat: false);
        var woodNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PolyHaven}/laminate_floor_02_nor_gl_1k.jpg");
        if (woodNormal != null)
        {
            // Detail maps tile independently of the markings: one wood tile every 2.5 m.
            floorMat.SetTexture("_DetailAlbedoMap", SaveTexture(FlatGreyTexture(), "NeutralGrey", alpha: false, repeat: true));
            floorMat.SetTexture("_DetailNormalMap", woodNormal);
            floorMat.SetFloat("_DetailNormalMapScale", 0.5f);
            floorMat.SetTextureScale("_DetailAlbedoMap", new Vector2((FloorMaxX - FloorMinX) / 2.5f, (FloorMaxZ - FloorMinZ) / 2.5f));
            floorMat.EnableKeyword("_DETAIL_MULX2");
        }
        var ballMat = MakeMaterial("Ball", Color.white, 0.3f);
        ballMat.mainTexture = SaveTexture(BallTexture(), "BallTex", alpha: false, repeat: true);
        var netMat = MakeCutoutMaterial("Net", SaveTexture(DiamondMeshTexture(64, 7, Color.white), "NetTex", alpha: true, repeat: true));
        var lineMat = MakeMaterial("CourtLine", new Color(1f, 0.82f, 0.15f), 0.2f);   // yellow: the 3-point line is a gameplay element
        var boardMat = MakeGlassMaterial("Backboard Glass", new Color(0.8f, 0.9f, 1f, 0.22f));
        var trimMat = MakeMaterial("BoardTrim", new Color(0.85f, 0.12f, 0.1f), 0.4f);
        var rimMat = MakeMaterial("Rim", new Color(0.95f, 0.3f, 0.05f), 0.7f, 0.8f);
        var metalMat = MakeMaterial("Pole", new Color(0.2f, 0.22f, 0.26f), 0.55f, 0.6f);
        var padMat = MakeMaterial("Padding", new Color(0.12f, 0.3f, 0.65f), 0.2f);
        var tableMat = MakeMaterial("Table", new Color(0.22f, 0.24f, 0.28f), 0.5f, 0.5f);

        // Lighting: one overhead "arena" light plus a bright three-colour ambient. No skybox (the arena is
        // enclosed) and no fog: cheap on Quest.
        var sun = new GameObject("Arena Light").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.97f, 0.92f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Hard;
        sun.transform.rotation = Quaternion.Euler(72f, 25f, 0f);
        RenderSettings.skybox = null;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.72f, 0.72f, 0.78f);
        RenderSettings.ambientEquatorColor = new Color(0.6f, 0.58f, 0.55f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.28f, 0.24f);
        RenderSettings.fog = false;

        BuildArena(floorMat, metalMat);
        BuildXRRig();

        var bounceClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Bounce.wav");
        var swishClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Swish.wav");
        var buzzerClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Buzzer.wav");

        var ballPrefab = BuildBallPrefab(ballMat, bounceClip);
        BuildBallRack(ballPrefab, tableMat);
        BuildHoop(boardMat, trimMat, rimMat, metalMat, padMat, lineMat, netMat, swishClip);
        BuildGameUI(buzzerClip);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[HoopRush] Court scene built at " + ScenePath);
    }

    // Arena floor (metres). The player starts at the origin facing +Z; the hoop is in front of them.
    const float FloorMinX = -8f, FloorMaxX = 8f, FloorMinZ = -7f, FloorMaxZ = 12f;
    static readonly Color TeamColor = new Color(0.62f, 0.1f, 0.14f);   // deep red: key, centre circle, LED boards

    static void BuildArena(Material floorMat, Material metalMat)
    {
        var arena = new GameObject("Arena").transform;
        float width = FloorMaxX - FloorMinX, length = FloorMaxZ - FloorMinZ;
        var centre = new Vector3((FloorMinX + FloorMaxX) / 2f, 0f, (FloorMinZ + FloorMaxZ) / 2f);

        // Hardwood court; the texture covers exactly the floor.
        var floor = MeshObject("Court Floor", arena, QuadMesh(width, length, 1f, 1f, false), floorMat);
        floor.transform.position = centre;
        var floorCollider = floor.AddComponent<BoxCollider>();
        floorCollider.center = new Vector3(0f, -0.05f, 0f);
        floorCollider.size = new Vector3(width, 0.1f, length);
        floor.tag = "Ground";
        // Teleport anywhere on the court: push the right thumbstick forward, aim and release.
        // The sample rig's teleport interactor uses interaction layer 31.
        var teleport = floor.AddComponent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationArea>();
        teleport.interactionLayers = 1 << 31;

        // Invisible walls and ceiling keep stray balls on the court.
        var walls = new GameObject("Ball Walls").transform;
        walls.SetParent(arena);
        void Wall(Vector3 c, Vector3 size) { var w = new GameObject("Wall").AddComponent<BoxCollider>(); w.transform.SetParent(walls); w.transform.position = c; w.size = size; }
        Wall(new Vector3(FloorMinX - 0.1f, 5f, centre.z), new Vector3(0.2f, 10f, length));
        Wall(new Vector3(FloorMaxX + 0.1f, 5f, centre.z), new Vector3(0.2f, 10f, length));
        Wall(new Vector3(centre.x, 5f, FloorMinZ - 0.1f), new Vector3(width, 10f, 0.2f));
        Wall(new Vector3(centre.x, 5f, FloorMaxZ + 0.1f), new Vector3(width, 10f, 0.2f));
        Wall(new Vector3(centre.x, 10f, centre.z), new Vector3(width, 0.2f, length));

        BuildStands(arena, metalMat);

        // Nothing here moves except the crowd, so let Unity batch the rest into fewer draw calls (important on Quest).
        foreach (var t in arena.GetComponentsInChildren<Transform>())
            if (t.GetComponentInParent<ArenaCrowd>() == null)
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
    }

    /// <summary>
    /// Tiered stands on all four sides behind LED advertising boards, a dark arena shell with lit ceiling panels,
    /// and a crowd of simple low-poly fans. The fans of each half-side are combined into one mesh (8 meshes,
    /// about 600 fans) so the crowd costs only a few draw calls; ArenaCrowd animates those meshes.
    /// </summary>
    static void BuildStands(Transform arena, Material metalMat)
    {
        const int rows = 7;
        const float walkway = 1.2f, rowDepth = 0.85f, rowRise = 0.42f;
        var standMat = MakeMaterial("Stands", new Color(0.18f, 0.19f, 0.23f), 0.3f);
        var shellMat = MakeMaterial("Arena Shell", new Color(0.07f, 0.075f, 0.09f), 0.1f);
        var ledMat = MakeMaterial("LED Board", TeamColor * 0.6f, 0.6f);
        ledMat.EnableKeyword("_EMISSION");
        ledMat.SetColor("_EmissionColor", TeamColor * 1.2f);
        var lampMat = MakeMaterial("Ceiling Light", Color.white, 0.5f);
        lampMat.EnableKeyword("_EMISSION");
        lampMat.SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * 1.6f);
        var crowdMat = MakeMaterial("Crowd", Color.white, 0.05f);
        crowdMat.mainTexture = SaveTexture(CrowdPalette(), "CrowdPalette", alpha: false, repeat: false);
        crowdMat.mainTexture.filterMode = FilterMode.Point;

        var stands = new GameObject("Stands").transform;
        stands.SetParent(arena);
        var crowdRoot = new GameObject("Crowd");
        crowdRoot.transform.SetParent(arena);
        var sections = new System.Collections.Generic.List<Transform>();
        var random = new System.Random(11);

        // Each side: the line along the floor edge, and the outward direction the stands rise towards.
        var sides = new[]
        {
            (a: new Vector3(FloorMinX, 0f, FloorMinZ), b: new Vector3(FloorMinX, 0f, FloorMaxZ), outward: Vector3.left),
            (a: new Vector3(FloorMaxX, 0f, FloorMaxZ), b: new Vector3(FloorMaxX, 0f, FloorMinZ), outward: Vector3.right),
            (a: new Vector3(FloorMinX, 0f, FloorMaxZ), b: new Vector3(FloorMaxX, 0f, FloorMaxZ), outward: Vector3.forward),
            (a: new Vector3(FloorMaxX, 0f, FloorMinZ), b: new Vector3(FloorMinX, 0f, FloorMinZ), outward: Vector3.back),
        };
        foreach (var (a, b, outward) in sides)
        {
            float length = Vector3.Distance(a, b);
            Vector3 along = (b - a).normalized;
            Quaternion facing = Quaternion.LookRotation(-outward);   // fans face the court

            // LED advertising board along the floor edge, with the game's name on it.
            var led = CreateBox("LED Board", stands, (a + b) / 2f + outward * 0.15f + Vector3.up * 0.45f, Vector3.one, ledMat);
            led.transform.rotation = facing;
            led.transform.localScale = new Vector3(length, 0.9f, 0.2f);
            Object.DestroyImmediate(led.GetComponent<Collider>());
            for (float d = 3f; d < length - 1f; d += 6f)
            {
                var label = new GameObject("LED Text").AddComponent<TextMeshPro>();
                label.transform.SetParent(stands);
                // TextMeshPro reads correctly when the camera looks along the text's forward axis (outwards here).
                label.transform.SetPositionAndRotation(a + along * d + outward * 0.04f + Vector3.up * 0.45f, Quaternion.LookRotation(outward));
                label.text = "HOOP RUSH";
                label.fontSize = 4.5f;
                label.fontStyle = FontStyles.Bold | FontStyles.Italic;
                label.alignment = TextAlignmentOptions.Center;
                label.rectTransform.sizeDelta = new Vector2(5f, 0.9f);
                label.color = Color.white;
            }

            // Tiers, and fans on them split into two sections per side (so they can cheer slightly out of step).
            var builders = new[] { new CrowdMeshBuilder(), new CrowdMeshBuilder() };
            for (int r = 0; r < rows; r++)
            {
                float outDist = 0.3f + walkway + r * rowDepth;
                float height = (r + 1) * rowRise;
                var tier = CreateBox($"Tier {r + 1}", stands, (a + b) / 2f + outward * (outDist + rowDepth / 2f) + Vector3.up * height / 2f, Vector3.one, standMat);
                tier.transform.rotation = facing;
                tier.transform.localScale = new Vector3(length + 2f * (outDist + rowDepth), height, rowDepth);
                for (float d = 0.5f; d < length; d += 0.62f)
                {
                    if (random.NextDouble() > 0.78)
                        continue;   // empty seat
                    Vector3 seat = a + along * (d + (float)(random.NextDouble() - 0.5) * 0.1f) + outward * (outDist + rowDepth * 0.55f) + Vector3.up * height;
                    builders[d < length / 2f ? 0 : 1].AddFan(seat, facing, random);
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var section = MeshObject($"Crowd Section {sections.Count + 1}", crowdRoot.transform, builders[i].Build(), crowdMat);
                section.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sections.Add(section.transform);
            }

            // Dark back wall behind the top tier.
            float backDist = 0.3f + walkway + rows * rowDepth + 0.3f;
            var back = CreateBox("Back Wall", stands, (a + b) / 2f + outward * backDist + Vector3.up * 6f, Vector3.one, shellMat);
            back.transform.rotation = facing;
            back.transform.localScale = new Vector3(length + 2f * backDist, 12f, 0.3f);
            Object.DestroyImmediate(back.GetComponent<Collider>());
        }

        // Ceiling with rows of light panels.
        var ceiling = CreateBox("Ceiling", stands, new Vector3(0f, 12f, (FloorMinZ + FloorMaxZ) / 2f), new Vector3(40f, 0.3f, 40f), shellMat);
        Object.DestroyImmediate(ceiling.GetComponent<Collider>());
        for (float x = -6f; x <= 6f; x += 4f)
        for (float z = -4f; z <= 10f; z += 3.5f)
            Object.DestroyImmediate(CreateBox("Ceiling Light", stands, new Vector3(x, 11.8f, z), new Vector3(1.6f, 0.08f, 0.6f), lampMat).GetComponent<Collider>());

        // Crowd behaviour and sound.
        var crowd = crowdRoot.AddComponent<ArenaCrowd>();
        var so = new SerializedObject(crowd);
        var list = so.FindProperty("sections");
        list.arraySize = sections.Count;
        for (int i = 0; i < sections.Count; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = sections[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        var murmur = crowdRoot.AddComponent<AudioSource>();
        murmur.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/CrowdMurmur.wav");
        murmur.loop = true;
        murmur.playOnAwake = false;
        murmur.spatialBlend = 0f;   // surrounds the player
        var cheer = crowdRoot.AddComponent<AudioSource>();
        cheer.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/CrowdCheer.wav");
        cheer.playOnAwake = false;
        cheer.spatialBlend = 0f;
        SetField(crowd, "murmur", murmur);
        SetField(crowd, "cheer", cheer);
    }

    /// <summary>Builds one combined mesh of simple fans: a shirt-coloured body and a skin-coloured head per fan.</summary>
    class CrowdMeshBuilder
    {
        readonly System.Collections.Generic.List<Vector3> verts = new();
        readonly System.Collections.Generic.List<Vector2> uvs = new();
        readonly System.Collections.Generic.List<int> tris = new();

        public void AddFan(Vector3 seat, Quaternion facing, System.Random random)
        {
            float scale = 0.9f + (float)random.NextDouble() * 0.2f;
            Vector2 shirt = new Vector2((random.Next(8) + 0.5f) / 8f, 0.75f);   // top row of the palette
            Vector2 skin = new Vector2((random.Next(4) + 0.5f) / 8f, 0.25f);    // bottom row
            AddBox(seat + Vector3.up * 0.33f * scale, new Vector3(0.42f, 0.62f, 0.28f) * scale, facing, shirt);
            AddBox(seat + Vector3.up * 0.78f * scale, new Vector3(0.22f, 0.24f, 0.22f) * scale, facing, skin);
        }

        void AddBox(Vector3 centre, Vector3 size, Quaternion rotation, Vector2 uv)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            int start = verts.Count;
            foreach (var v in cube.vertices)
            {
                verts.Add(centre + rotation * Vector3.Scale(v, size));
                uvs.Add(uv);
            }
            foreach (int i in cube.triangles)
                tris.Add(start + i);
        }

        public Mesh Build()
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>8 x 2 colour palette for the crowd: shirt colours on the top row, skin tones on the bottom row.</summary>
    static Texture2D CrowdPalette()
    {
        var shirts = new[] { TeamColor, new Color(0.95f, 0.95f, 0.95f), new Color(0.1f, 0.1f, 0.12f), new Color(0.15f, 0.3f, 0.65f),
                             new Color(0.95f, 0.7f, 0.1f), TeamColor * 1.2f, new Color(0.3f, 0.3f, 0.32f), new Color(0.2f, 0.55f, 0.3f) };
        var skins = new[] { new Color(0.96f, 0.8f, 0.69f), new Color(0.82f, 0.62f, 0.45f), new Color(0.55f, 0.38f, 0.26f), new Color(0.33f, 0.22f, 0.15f) };
        var tex = new Texture2D(8, 2, TextureFormat.RGB24, false);
        for (int x = 0; x < 8; x++)
        {
            tex.SetPixel(x, 1, shirts[x]);
            tex.SetPixel(x, 0, skins[x % 4]);
        }
        tex.Apply();
        return tex;
    }

    static void BuildXRRig()
    {
        var rig = InstantiatePrefab($"{XriSamples}/Hands Interaction Demo/Prefabs/XR Origin Hands (XR Rig).prefab");
        rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Aim-and-release shooting (see ShotAssist). Controllers: hold the trigger to carry a ball and
        // release it to shoot. Bare hands: pinch and release. Real throwing felt uncomfortable in headset testing.
        foreach (var interactor in rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true))
        {
            interactor.gameObject.AddComponent<ShotAssist>();
            if (!interactor.transform.parent.name.Contains("Controller"))
                continue;
            var trigger = interactor.activateInput;
            interactor.selectInput = new UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader("Select", "Select Value")
            {
                inputSourceMode = trigger.inputSourceMode,
                inputActionReferencePerformed = trigger.inputActionReferencePerformed,
                inputActionReferenceValue = trigger.inputActionReferenceValue,
            };
            PrefabUtility.RecordPrefabInstancePropertyModifications(interactor);
        }

        // A = jump (for dunks). The sample rig includes a Jump Provider but has it switched off, and gravity off.
        var jump = rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump.JumpProvider>(true).FirstOrDefault();
        if (jump != null)
        {
            jump.gameObject.SetActive(true);
            jump.jumpHeight = 0.9f;   // enough to reach the 2.6 m rim; lower is more comfortable
            PrefabUtility.RecordPrefabInstancePropertyModifications(jump);
            PrefabUtility.RecordPrefabInstancePropertyModifications(jump.gameObject);
        }
        var gravity = rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity.GravityProvider>(true).FirstOrDefault();
        if (gravity != null)
        {
            gravity.useGravity = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(gravity);
        }

        new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();

        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<XRUIInputModule>();

        // Switches off broken cosmetic hand effects from the sample rig at runtime.
        new GameObject("Affordance Error Guard").AddComponent<AffordanceErrorGuard>();

        // Lets the Mac stand in for a headset: mouse + keyboard drive the head and hands.
        var sim = InstantiatePrefab($"{XriSamples}/XR Device Simulator/XR Device Simulator.prefab");
        sim.AddComponent<EditorOnly>();
        sim.AddComponent<ShotTester>();
    }

    static GameObject BuildBallPrefab(Material ballMat, AudioClip bounceClip)
    {
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Basketball";
        ball.transform.localScale = Vector3.one * 0.24f;
        ball.GetComponent<Renderer>().sharedMaterial = ballMat;

        var bouncy = new PhysicsMaterial("BallBounce")
        {
            bounciness = 0.75f,
            bounceCombine = PhysicsMaterialCombine.Maximum,
            dynamicFriction = 0.5f,
            staticFriction = 0.6f,
        };
        AssetDatabase.CreateAsset(bouncy, $"{GeneratedDir}/BallBounce.physicMaterial");
        ball.GetComponent<SphereCollider>().sharedMaterial = bouncy;

        var rb = ball.AddComponent<Rigidbody>();
        rb.mass = 0.6f;
        // No air drag: even a small value makes long throws fall short of where the hand aimed them.
        rb.linearDamping = 0f;
        rb.angularDamping = 0.2f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        var grab = ball.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        grab.useDynamicAttach = true;
        grab.throwOnDetach = true;
        grab.throwSmoothingDuration = 0.25f;
        // Hand-tracked throws tend to come out weak; tune this on the headset.
        grab.throwVelocityScale = 1.5f;

        var audio = ball.AddComponent<AudioSource>();
        ConfigureSpatialAudio(audio, bounceClip, 8f);

        var basketball = ball.AddComponent<Basketball>();
        SetField(basketball, "bounceAudio", audio);

        // Fire trail while the player is On Fire (3+ baskets in a row).
        var trailGo = new GameObject("Fire Trail");
        trailGo.transform.SetParent(ball.transform, false);
        var trail = trailGo.AddComponent<TrailRenderer>();
        trail.time = 0.35f;
        trail.minVertexDistance = 0.05f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(1f, 0f));
        trail.colorGradient = MakeGradient(new Color(1f, 0.85f, 0.2f, 1f), new Color(1f, 0.25f, 0.05f, 0f));
        trail.sharedMaterial = MakeEffectMaterial("FireTrail");
        trail.emitting = false;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetField(basketball, "fireTrail", trail);

        // Flames around the ball while On Fire: visible on the rack, in the hand and in flight.
        SetField(basketball, "fireEffect", BuildFlames(ball.transform));

        // Practice-mode trajectory guide, drawn in world space from the held ball.
        var guideGo = new GameObject("Trajectory Guide");
        guideGo.transform.SetParent(ball.transform, false);
        var guide = guideGo.AddComponent<LineRenderer>();
        guide.useWorldSpace = true;
        guide.positionCount = 0;
        guide.widthMultiplier = 0.025f;
        guide.numCapVertices = 2;
        guide.sharedMaterial = MakeEffectMaterial("Guide");
        guide.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetField(basketball, "guide", guide);
        var so = new SerializedObject(basketball);
        so.FindProperty("guideOnTarget").gradientValue = MakeGradient(new Color(0.3f, 1f, 0.4f, 0.9f), new Color(0.3f, 1f, 0.4f, 0.2f));
        so.FindProperty("guideOffTarget").gradientValue = MakeGradient(new Color(1f, 1f, 1f, 0.8f), new Color(1f, 0.6f, 0.3f, 0.15f));
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(ball, $"{GeneratedDir}/Basketball.prefab");
        Object.DestroyImmediate(ball);
        return prefab;
    }

    static void BuildBallRack(GameObject ballPrefab, Material tableMat)
    {
        // Small table at the player's right hand, with a lip so balls don't roll off.
        var rack = new GameObject("Ball Rack").transform;
        rack.position = new Vector3(0.55f, 0f, 0.45f);
        CreateBox("Table Top", rack, new Vector3(0f, 0.8f, 0f), new Vector3(0.45f, 0.04f, 0.9f), tableMat);
        CreateBox("Table Leg", rack, new Vector3(0f, 0.39f, 0f), new Vector3(0.08f, 0.78f, 0.08f), tableMat);
        CreateBox("Lip L", rack, new Vector3(-0.21f, 0.84f, 0f), new Vector3(0.03f, 0.05f, 0.9f), tableMat);
        CreateBox("Lip R", rack, new Vector3(0.21f, 0.84f, 0f), new Vector3(0.03f, 0.05f, 0.9f), tableMat);
        CreateBox("Lip F", rack, new Vector3(0f, 0.84f, -0.44f), new Vector3(0.45f, 0.05f, 0.03f), tableMat);
        CreateBox("Lip B", rack, new Vector3(0f, 0.84f, 0.44f), new Vector3(0.45f, 0.05f, 0.03f), tableMat);

        for (int i = 0; i < 3; i++)
        {
            var ball = (GameObject)PrefabUtility.InstantiatePrefab(ballPrefab);
            ball.name = $"Basketball {i + 1}";
            ball.transform.SetParent(rack);
            ball.transform.localPosition = new Vector3(0f, 0.95f, -0.28f + i * 0.28f);
        }
    }

    static TextMeshPro hoopScoreText, hoopTimeText;   // created with the hoop, wired up with the scoreboard

    static void BuildHoop(Material boardMat, Material trimMat, Material rimMat, Material metalMat, Material padMat, Material lineMat, Material netMat, AudioClip swishClip)
    {
        var hoop = new GameObject("Hoop").transform;
        hoop.position = new Vector3(0f, 0f, HoopDistance);

        float boardZ = 0.05f;
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(hoop);
        pole.transform.localPosition = new Vector3(0f, (RimHeight + 0.3f) / 2f, boardZ + 0.4f);
        pole.transform.localScale = new Vector3(0.12f, (RimHeight + 0.3f) / 2f, 0.12f);
        pole.GetComponent<Renderer>().sharedMaterial = metalMat;
        CreateBox("Arm", hoop, new Vector3(0f, RimHeight + 0.2f, boardZ + 0.22f), new Vector3(0.08f, 0.08f, 0.4f), metalMat);
        CreateBox("Pole Padding", hoop, new Vector3(0f, 0.9f, boardZ + 0.4f), new Vector3(0.22f, 1.8f, 0.22f), padMat);
        CreateBox("Pole Base", hoop, new Vector3(0f, 0.08f, boardZ + 0.55f), new Vector3(0.6f, 0.16f, 0.8f), metalMat);

        CreateBox("Backboard", hoop, new Vector3(0f, RimHeight + 0.3f, boardZ), new Vector3(1.8f, 1.05f, 0.04f), boardMat);
        // Red border and target square on the backboard (decoration, no colliders).
        float boardY = RimHeight + 0.3f, front = boardZ - 0.021f;
        Outline("Board Border", hoop, new Vector3(0f, boardY, front), 1.8f, 1.05f, 0.05f, trimMat);
        Outline("Target Square", hoop, new Vector3(0f, RimHeight + 0.17f, front), 0.59f, 0.45f, 0.04f, trimMat);

        // Score and shot-clock display above the backboard (moves with the hoop), so the player can see
        // the score and time while shooting without turning to the scoreboard.
        var displayMat = MakeMaterial("Display", new Color(0.03f, 0.03f, 0.04f), 0.6f);
        var display = CreateBox("Hoop Display", hoop, new Vector3(0f, RimHeight + 1.02f, boardZ + 0.02f), new Vector3(1.1f, 0.34f, 0.1f), displayMat);
        Object.DestroyImmediate(display.GetComponent<Collider>());
        TextMeshPro DisplayText(string name, float x, Color color)
        {
            var t = new GameObject(name).AddComponent<TextMeshPro>();
            t.transform.SetParent(hoop, false);
            t.transform.localPosition = new Vector3(x, RimHeight + 1.02f, boardZ - 0.035f);
            t.rectTransform.sizeDelta = new Vector2(0.52f, 0.3f);
            t.fontSize = 2.6f;
            t.textWrappingMode = TextWrappingModes.NoWrap;   // "21.5" must stay on one line
            t.enableAutoSizing = true;                       // shrink long values to fit the display
            t.fontSizeMin = 1.2f;
            t.fontSizeMax = 2.6f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.color = color;
            t.text = "0";
            return t;
        }
        hoopScoreText = DisplayText("Hoop Score", -0.27f, Color.white);
        hoopTimeText = DisplayText("Shot Clock", 0.27f, new Color(1f, 0.25f, 0.15f));

        // Procedurally generated torus; a non-convex MeshCollider lets the ball drop through the middle.
        var rim = new GameObject("Rim");
        rim.transform.SetParent(hoop);
        rim.transform.localPosition = new Vector3(0f, RimHeight, boardZ - 0.02f - RimRadius - 0.06f);
        var rimMesh = SaveMesh(TorusMesh(RimRadius, 0.012f, 48, 12), "Rim");
        rim.AddComponent<MeshFilter>().sharedMesh = rimMesh;
        rim.AddComponent<MeshRenderer>().sharedMaterial = rimMat;
        rim.AddComponent<MeshCollider>().sharedMesh = rimMesh;
        // Net: a tapered tube with a see-through diamond texture. No collider, so it never blocks the ball.
        var net = MeshObject("Net", rim.transform, NetMesh(RimRadius, 0.15f, 0.42f, 16), netMat);
        net.transform.localPosition = Vector3.zero;

        CreateBox("Rim Bracket", hoop, new Vector3(0f, RimHeight, boardZ - 0.06f), new Vector3(0.12f, 0.02f, 0.1f), rimMat);

        var trigger = new GameObject("Score Trigger");
        trigger.transform.SetParent(rim.transform, false);
        trigger.transform.localPosition = new Vector3(0f, -0.12f, 0f);
        var box = trigger.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(RimRadius * 1.3f, 0.04f, RimRadius * 1.3f);

        var swish = trigger.AddComponent<AudioSource>();
        ConfigureSpatialAudio(swish, swishClip, 15f);
        var scorer = trigger.AddComponent<HoopScoreTrigger>();
        SetField(scorer, "swishAudio", swish);
        var slam = trigger.AddComponent<AudioSource>();
        ConfigureSpatialAudio(slam, AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/DunkSlam.wav"), 20f);
        SetField(scorer, "dunkAudio", slam);
        SetField(scorer, "scoreEffect", BuildConfetti(trigger.transform));

        // Three-point line, matching HoopScoreTrigger's default 3 m long-shot distance.
        // A child of the hoop so it follows the hoop when it moves.
        var arc = new GameObject("Three Point Line");
        arc.transform.SetParent(hoop, false);
        arc.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ArcMesh(3f, 0.05f, 64), "ThreePointLine");
        arc.AddComponent<MeshRenderer>().sharedMaterial = lineMat;
        arc.transform.localPosition = new Vector3(0f, 0.005f, rim.transform.localPosition.z);

        // Procedural difficulty moves the whole hoop, so it is a kinematic body.
        hoop.gameObject.AddComponent<Rigidbody>().isKinematic = true;
        hoop.gameObject.AddComponent<HoopDifficulty>();
    }

    static void BuildGameUI(AudioClip buzzerClip)
    {
        var manager = new GameObject("Game Manager");
        var score = manager.AddComponent<ScoreManager>();
        var buzzer = manager.AddComponent<AudioSource>();
        ConfigureSpatialAudio(buzzer, buzzerClip, 20f);
        manager.transform.position = new Vector3(0f, RimHeight + 1f, HoopDistance);

        // World-space scoreboard on the player's left, angled towards them. It sits well outside the area the
        // hoop moves in, so the moving hoop never passes behind it from the player's point of view.
        const float boardW = 960f, boardH = 620f, scale = 0.0017f;
        var canvasGo = new GameObject("Scoreboard", typeof(RectTransform));
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
        canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();
        var rt = (RectTransform)canvasGo.transform;
        rt.sizeDelta = new Vector2(boardW, boardH);
        rt.position = new Vector3(-3.3f, 1.6f, 0.5f);   // the "scorer's table": turn left to use it
        rt.rotation = Quaternion.LookRotation(ShotMath.Flat(rt.position - new Vector3(0f, 1.6f, 0f)));
        rt.localScale = Vector3.one * scale;

        var bg = canvasGo.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.06f, 0.1f, 0.97f);

        // Metal frame behind the board and two legs down to the floor.
        float worldW = boardW * scale, worldH = boardH * scale;
        var frameMat = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/Pole.mat");
        var stand = new GameObject("Scoreboard Stand").transform;
        var frame = CreateBox("Scoreboard Frame", stand, rt.position + rt.forward * 0.04f, new Vector3(worldW + 0.1f, worldH + 0.1f, 0.05f), frameMat);
        frame.transform.rotation = rt.rotation;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 top = rt.position + rt.forward * 0.06f + rt.right * side * (worldW / 2f - 0.12f) + Vector3.down * (worldH / 2f);
            var leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            leg.name = "Scoreboard Leg";
            leg.transform.position = new Vector3(top.x, top.y / 2f, top.z);
            leg.transform.localScale = new Vector3(0.06f, top.y / 2f, 0.06f);
            leg.GetComponent<Renderer>().sharedMaterial = frameMat;
            leg.transform.SetParent(stand, true);
        }

        // Layout (canvas units, centre = 0,0): title row, three stat panels, status banner, message, buttons.
        var orange = new Color(1f, 0.55f, 0.1f);
        var labelGrey = new Color(0.62f, 0.68f, 0.78f);
        var title = CreateText("Title", rt, new Vector2(-120f, 255f), new Vector2(600f, 70f), 62, FontStyles.Bold);
        title.text = "HOOP RUSH";
        title.color = orange;
        var bestText = CreateText("Best", rt, new Vector2(320f, 255f), new Vector2(260f, 60f), 34, FontStyles.Bold);
        bestText.color = labelGrey;

        TMP_Text StatPanel(string label, float x, Color valueColor)
        {
            var panel = new GameObject(label + " Panel", typeof(RectTransform));
            var prt = (RectTransform)panel.transform;
            prt.SetParent(rt, false);
            prt.anchoredPosition = new Vector2(x, 120f);
            prt.sizeDelta = new Vector2(285f, 170f);
            var image = panel.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.color = new Color(0.12f, 0.15f, 0.22f, 1f);
            image.raycastTarget = false;
            var l = CreateText(label + " Label", prt, new Vector2(0f, 52f), new Vector2(270f, 40f), 30, FontStyles.Bold);
            l.text = label;
            l.color = labelGrey;
            var v = CreateText(label + " Value", prt, new Vector2(0f, -18f), new Vector2(270f, 100f), 88, FontStyles.Bold);
            v.color = valueColor;
            return v;
        }
        var scoreText = StatPanel("SCORE", -315f, Color.white);
        var timerText = StatPanel("TIME", 0f, new Color(1f, 0.8f, 0.3f));
        var levelText = StatPanel("LEVEL", 315f, new Color(0.45f, 0.85f, 1f));

        var statusText = CreateText("Status", rt, new Vector2(0f, -22f), new Vector2(900f, 70f), 48, FontStyles.Bold);
        statusText.text = "";
        var messageText = CreateText("Message", rt, new Vector2(0f, -122f), new Vector2(900f, 105f), 30, FontStyles.Normal);
        messageText.color = new Color(0.85f, 0.9f, 1f);
        messageText.enableAutoSizing = true;
        messageText.fontSizeMin = 20f;
        messageText.fontSizeMax = 32f;

        var startButton = CreateButton("Start Button", rt, new Vector2(-305f, -245f), "60s GAME", new Color(0.18f, 0.72f, 0.36f));
        var practiceButton = CreateButton("Practice Button", rt, new Vector2(0f, -245f), "PRACTICE", new Color(0.2f, 0.45f, 0.85f));
        var tourButton = CreateButton("Around The World Button", rt, new Vector2(305f, -245f), "AROUND THE WORLD", new Color(0.92f, 0.45f, 0.1f));
        tourButton.GetComponentInChildren<TMP_Text>().fontSize = 30f;

        SetField(score, "scoreText", scoreText);
        SetField(score, "timerText", timerText);
        SetField(score, "messageText", messageText);
        SetField(score, "statusText", statusText);
        SetField(score, "bestText", bestText);
        SetField(Object.FindAnyObjectByType<HoopDifficulty>(), "levelText", levelText);
        UnityEventTools.AddPersistentListener(startButton.onClick, score.StartRound);
        UnityEventTools.AddPersistentListener(practiceButton.onClick, score.StartPractice);
        UnityEventTools.AddPersistentListener(tourButton.onClick, score.StartAroundTheWorld);
        SetField(score, "hoopScoreText", hoopScoreText);
        SetField(score, "hoopTimeText", hoopTimeText);
        SetField(score, "aroundTheWorld", BuildAroundTheWorldSpots());

        // Extra controller buttons: B/Y call a ball, X restarts, right stick click toggles the aiming guide.
        var shortcuts = manager.AddComponent<ControllerShortcuts>();
        foreach (var hand in Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (hand.transform.parent.name == "Right Controller")
                SetField(shortcuts, "rightHand", hand);
            else if (hand.transform.parent.name == "Left Controller")
                SetField(shortcuts, "leftHand", hand);
        }
        var whoosh = manager.AddComponent<AudioSource>();
        ConfigureSpatialAudio(whoosh, AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Whoosh.wav"), 5f);
        SetField(shortcuts, "recallSound", whoosh);

        // The moving hoop keeps clear of the scoreboard and the ball rack.
        var keepClear = GameObject.Find("Scoreboard Stand").GetComponentsInChildren<Renderer>()
            .Concat(GameObject.Find("Ball Rack").GetComponentsInChildren<Renderer>().Where(r => r.GetComponentInParent<Basketball>() == null))
            .ToArray();
        var hoopSo = new SerializedObject(Object.FindAnyObjectByType<HoopDifficulty>());
        var list = hoopSo.FindProperty("keepClearOf");
        list.arraySize = keepClear.Length;
        for (int i = 0; i < keepClear.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = keepClear[i];
        hoopSo.ApplyModifiedPropertiesWithoutUndo();
        UnityEventTools.AddPersistentListener(score.onRoundEnded, buzzer.Play);
    }

    /// <summary>Renders the court from the player's eye height to a PNG (for checking the layout in batch mode).</summary>
    public static void Snapshot()
    {
        EditorSceneManager.OpenScene(ScenePath);
        string outPath = System.Environment.GetEnvironmentVariable("HOOPRUSH_SNAPSHOT") ?? "Snapshot.png";
        var views = new[]
        {
            ("player", new Vector3(0f, 1.6f, -0.3f), new Vector3(0f, 1.9f, 4f)),
            ("side", new Vector3(4.5f, 3.2f, 0.5f), new Vector3(0f, 1.4f, 3f)),
            ("wide", new Vector3(-6.5f, 5.5f, -5.5f), new Vector3(0f, 1f, 4f)),
        };
        foreach (var (label, pos, target) in views)
        {
            var camGo = new GameObject("Snapshot Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 75f;
            camGo.transform.position = pos;
            camGo.transform.LookAt(target);
            var rtex = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rtex;
            cam.Render();
            RenderTexture.active = rtex;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            System.IO.File.WriteAllBytes(outPath.Replace(".png", $"_{label}.png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            Object.DestroyImmediate(camGo);
        }
        Debug.Log("[HoopRush] Snapshots written");
    }

    // ---------- helpers ----------

    static TextMeshProUGUI CreateText(string name, RectTransform parent, Vector2 pos, Vector2 size, float fontSize, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var text = go.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = name;
        return text;
    }

    static void ConfigureSpatialAudio(AudioSource source, AudioClip clip, float maxDistance)
    {
        source.clip = clip;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 0.5f;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
    }

    static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = scale;
        box.GetComponent<Renderer>().sharedMaterial = mat;
        return box;
    }

    /// <summary>Standard shader in Cutout mode: pixels with low alpha are not drawn (chain-link fence, net).</summary>
    static Material MakeCutoutMaterial(string name, Texture2D texture)
    {
        var mat = MakeMaterial(name, Color.white, 0.4f, 0.3f);
        mat.mainTexture = texture;
        mat.SetFloat("_Mode", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        return mat;
    }

    static Button CreateButton(string name, RectTransform parent, Vector2 pos, string label, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var brt = (RectTransform)go.transform;
        brt.SetParent(parent, false);
        brt.anchoredPosition = pos;
        brt.sizeDelta = new Vector2(285f, 90f);
        var image = go.AddComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced;
        image.color = color;
        var button = go.AddComponent<Button>();
        CreateText("Label", brt, Vector2.zero, brt.sizeDelta, 46, FontStyles.Bold).text = label;
        return button;
    }

    /// <summary>Around the World: five glowing, numbered spots in an arc 3 m from the hoop's start position.</summary>
    static AroundTheWorld BuildAroundTheWorldSpots()
    {
        var root = new GameObject("Around The World Spots");
        var tour = root.AddComponent<AroundTheWorld>();
        var rimHome = GameObject.Find("Rim").transform.position;
        var ringMat = MakeEffectMaterial("Spot Ring");
        var ringMesh = SaveMesh(RingMesh(0.42f, 0.08f, 40), "SpotRing");
        float[] angles = { -70f, -35f, 0f, 35f, 70f };
        var rings = new Renderer[angles.Length];
        var numbers = new TMP_Text[angles.Length];
        for (int i = 0; i < angles.Length; i++)
        {
            float a = angles[i] * Mathf.Deg2Rad;
            var pos = new Vector3(rimHome.x + 3f * Mathf.Sin(a), 0.012f, rimHome.z - 3f * Mathf.Cos(a));
            var ring = new GameObject($"Spot {i + 1}");
            ring.transform.SetParent(root.transform);
            ring.transform.position = pos;
            ring.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            var r = ring.AddComponent<MeshRenderer>();
            r.sharedMaterial = ringMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rings[i] = r;
            var label = new GameObject($"Spot {i + 1} Number").AddComponent<TextMeshPro>();
            label.transform.SetParent(root.transform);
            label.transform.SetPositionAndRotation(pos + Vector3.up * 0.01f, Quaternion.LookRotation(Vector3.down, ShotMath.Flat(rimHome - pos)));
            label.text = (i + 1).ToString();
            label.fontSize = 5f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(0.6f, 0.6f);
            numbers[i] = label;
        }
        var so = new SerializedObject(tour);
        var ringList = so.FindProperty("spotRings");
        var numberList = so.FindProperty("spotNumbers");
        ringList.arraySize = numberList.arraySize = angles.Length;
        for (int i = 0; i < angles.Length; i++)
        {
            ringList.GetArrayElementAtIndex(i).objectReferenceValue = rings[i];
            numberList.GetArrayElementAtIndex(i).objectReferenceValue = numbers[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return tour;
    }

    /// <summary>Flat ring on the floor (XZ plane), used for the shooting spots.</summary>
    static Mesh RingMesh(float radius, float width, int segments)
    {
        var verts = new Vector3[(segments + 1) * 2];
        var tris = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts[i * 2] = dir * (radius - width / 2f);
            verts[i * 2 + 1] = dir * (radius + width / 2f);
        }
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            tris[i * 6] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
            tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
        }
        var mesh = new Mesh { vertices = verts, triangles = tris };
        mesh.RecalculateNormals();
        return mesh;
    }

    /// <summary>Standard shader in Transparent mode, for the glass backboard.</summary>
    static Material MakeGlassMaterial(string name, Color color)
    {
        var mat = MakeMaterial(name, color, 0.95f);
        mat.SetFloat("_Mode", 3f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return mat;
    }

    /// <summary>Unlit, vertex-coloured material for trails and lines (always included in builds).</summary>
    static Material MakeEffectMaterial(string name)
    {
        string path = $"{GeneratedDir}/{name}.mat";
        var mat = new Material(Shader.Find("Sprites/Default"));
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Gradient MakeGradient(Color start, Color end)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                  new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(end.a, 1f) });
        return g;
    }

    static void AddTag(string tag)
    {
        var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tags = manager.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++)
            if (tags.GetArrayElementAtIndex(i).stringValue == tag)
                return;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        manager.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Import settings for the Poly Haven files: readable wood photo (painted over in code) and its normal map.</summary>
    static void PrepareThirdPartyTextures()
    {
        void Configure(string file, System.Action<TextureImporter> setup)
        {
            var importer = AssetImporter.GetAtPath($"{PolyHaven}/{file}") as TextureImporter;
            if (importer == null)
                return;
            setup(importer);
            importer.SaveAndReimport();
        }
        Configure("laminate_floor_02_diff_1k.jpg", i => i.isReadable = true);
        Configure("laminate_floor_02_nor_gl_1k.jpg", i => i.textureType = TextureImporterType.NormalMap);
    }

    static Texture2D FlatGreyTexture()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGB24, false);
        tex.SetPixels(Enumerable.Repeat(new Color(0.5f, 0.5f, 0.5f), 16).ToArray());
        tex.Apply();
        return tex;
    }

    static Material MakeMaterial(string name, Color color, float smoothness, float metallic = 0f)
    {
        string path = $"{GeneratedDir}/{name}.mat";
        var mat = new Material(Shader.Find("Standard")) { color = color };
        mat.SetFloat("_Glossiness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Texture2D SaveTexture(Texture2D tex, string name, bool alpha, bool repeat)
    {
        string path = $"{GeneratedDir}/{name}.png";
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 4;
        importer.alphaIsTransparency = alpha;
        if (alpha)
        {
            // Keeps thin wires visible in the distance instead of fading out in the smaller mip levels.
            importer.mipMapsPreserveCoverage = true;
            importer.alphaTestReferenceValue = 0.5f;
        }
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Mesh SaveMesh(Mesh mesh, string name)
    {
        string path = $"{GeneratedDir}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        mesh.name = name;
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, name.Replace(" ", ""));
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// <summary>Four thin strips forming a rectangle outline (on the backboard).</summary>
    static void Outline(string name, Transform parent, Vector3 centre, float width, float height, float thickness, Material mat)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent, false);
        group.localPosition = centre;
        var parts = new[]
        {
            (new Vector3(0f, (height - thickness) / 2f, 0f), new Vector3(width, thickness, 0.004f)),
            (new Vector3(0f, -(height - thickness) / 2f, 0f), new Vector3(width, thickness, 0.004f)),
            (new Vector3(-(width - thickness) / 2f, 0f, 0f), new Vector3(thickness, height, 0.004f)),
            (new Vector3((width - thickness) / 2f, 0f, 0f), new Vector3(thickness, height, 0.004f)),
        };
        foreach (var (pos, size) in parts)
            Object.DestroyImmediate(CreateBox("Strip", group, pos, size, mat).GetComponent<Collider>());
    }

    /// <summary>Looping flames that rise off the ball (world space, so they stream behind it in flight).</summary>
    static ParticleSystem BuildFlames(Transform ball)
    {
        var go = new GameObject("Fire Effect");
        go.transform.SetParent(ball, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);   // world size (the ball itself is 0.24 m)
        main.scalingMode = ParticleSystemScalingMode.Shape;   // sizes in metres; only the emit shape follows the ball's scale
        main.gravityModifier = -0.4f;   // flames rise
        main.maxParticles = 90;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.4f, 0.05f));
        var emission = ps.emission;
        emission.rateOverTime = 80f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.5f;   // in the ball's local units (scaled by 0.24): just around its surface
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        colour.color = new ParticleSystem.MinMaxGradient(MakeGradient(new Color(1f, 0.85f, 0.3f, 1f), new Color(0.9f, 0.15f, 0.02f, 0f)));
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.2f)));
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    /// <summary>Burst of confetti at the rim when a basket is scored.</summary>
    static ParticleSystem BuildConfetti(Transform parent)
    {
        var go = new GameObject("Score Confetti");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.15f, 0f);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // cone points up
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = 1.3f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
        main.gravityModifier = 0.7f;
        main.maxParticles = 80;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.1f), new Color(1f, 0.9f, 0.3f));
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 50) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 30f;
        shape.radius = 0.15f;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
        return ps;
    }

    static GameObject InstantiatePrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
            throw new System.Exception("[HoopRush] Missing prefab: " + path);
        return (GameObject)PrefabUtility.InstantiatePrefab(prefab);
    }

    static void SetField(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    /// <summary>Ring in the XZ plane, centred on the origin.</summary>
    static Mesh TorusMesh(float radius, float tube, int segments, int sides)
    {
        var verts = new Vector3[(segments + 1) * (sides + 1)];
        var normals = new Vector3[verts.Length];
        var tris = new int[segments * sides * 6];
        for (int i = 0; i <= segments; i++)
        {
            float u = i / (float)segments * Mathf.PI * 2f;
            var centre = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u)) * radius;
            for (int j = 0; j <= sides; j++)
            {
                float v = j / (float)sides * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Cos(u) * Mathf.Cos(v), Mathf.Sin(v), Mathf.Sin(u) * Mathf.Cos(v));
                int k = i * (sides + 1) + j;
                verts[k] = centre + n * tube;
                normals[k] = n;
            }
        }
        int t = 0;
        for (int i = 0; i < segments; i++)
        for (int j = 0; j < sides; j++)
        {
            int a = i * (sides + 1) + j, b = a + sides + 1;
            tris[t++] = a; tris[t++] = a + 1; tris[t++] = b;
            tris[t++] = b; tris[t++] = a + 1; tris[t++] = b + 1;
        }
        return new Mesh { vertices = verts, normals = normals, triangles = tris };
    }

    /// <summary>Flat semicircular line on the floor, opening towards -Z (towards the player).</summary>
    static Mesh ArcMesh(float radius, float width, int segments)
    {
        var verts = new Vector3[(segments + 1) * 2];
        var tris = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.PI + i / (float)segments * Mathf.PI; // 180..360 degrees
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts[i * 2] = dir * (radius - width / 2f);
            verts[i * 2 + 1] = dir * (radius + width / 2f);
        }
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            tris[i * 6] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
            tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
        }
        var mesh = new Mesh { vertices = verts, triangles = tris };
        mesh.RecalculateNormals();
        return mesh;
    }

    /// <summary>
    /// Flat rectangle centred on the origin: in the XZ plane (floor) or, with vertical, the XY plane (fence).
    /// UVs repeat uTiles x vTiles times. Double-sided adds back faces so it shows from both sides.
    /// </summary>
    static Mesh QuadMesh(float width, float height, float uTiles, float vTiles, bool doubleSided, bool vertical = false)
    {
        float w = width / 2f, h = height / 2f;
        Vector3 P(float x, float y) => vertical ? new Vector3(x, y, 0f) : new Vector3(x, 0f, y);
        var verts = new[] { P(-w, -h), P(w, -h), P(-w, h), P(w, h) };
        var uvs = new[] { new Vector2(0f, 0f), new Vector2(uTiles, 0f), new Vector2(0f, vTiles), new Vector2(uTiles, vTiles) };
        int[] front = vertical ? new[] { 0, 2, 1, 1, 2, 3 } : new[] { 0, 2, 1, 1, 2, 3 };
        var mesh = new Mesh();
        if (doubleSided)
        {
            mesh.vertices = verts.Concat(verts).ToArray();
            mesh.uv = uvs.Concat(uvs).ToArray();
            mesh.triangles = front.Concat(new[] { 4, 5, 6, 5, 7, 6 }).ToArray();
            var n = vertical ? Vector3.back : Vector3.up;
            mesh.normals = Enumerable.Repeat(n, 4).Concat(Enumerable.Repeat(-n, 4)).ToArray();
        }
        else
        {
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = front;
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Open tapered tube hanging below the rim (double-sided), for the net.</summary>
    static Mesh NetMesh(float topRadius, float bottomRadius, float height, int segments)
    {
        var verts = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var normals = new System.Collections.Generic.List<Vector3>();
        // Two copies of the vertices (outside and inside), so each side gets its own normals.
        for (int side = 0; side < 2; side++)
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts.Add(dir * topRadius);
            verts.Add(dir * bottomRadius + Vector3.down * height);
            uvs.Add(new Vector2(i / (float)segments * 8f, 3f));
            uvs.Add(new Vector2(i / (float)segments * 8f, 0f));
            normals.Add(side == 0 ? dir : -dir);
            normals.Add(side == 0 ? dir : -dir);
        }
        int inside = (segments + 1) * 2;
        var tris = new System.Collections.Generic.List<int>();
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });   // outside
            int b = a + inside;
            tris.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });   // inside
        }
        return new Mesh { vertices = verts.ToArray(), uv = uvs.ToArray(), normals = normals.ToArray(), triangles = tris.ToArray() };
    }

    /// <summary>One repeating tile of diamond wire mesh: two diagonal wires on a transparent background.</summary>
    static Texture2D DiamondMeshTexture(int size, int wire, Color color)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int d1 = Mathf.Abs(x - y), d2 = Mathf.Abs(x + y - size);
            d1 = Mathf.Min(d1, size - d1);
            d2 = Mathf.Min(d2, size - d2);
            float edge = Mathf.Min(d1, d2) / 1.414f;
            float alpha = Mathf.Clamp01((wire / 2f - edge) + 0.5f);
            float shade = 0.8f + 0.2f * (1f - edge / (wire / 2f + 0.01f));   // brighter along the middle of the wire
            tex.SetPixel(x, y, new Color(color.r * shade, color.g * shade, color.b * shade, alpha));
        }
        tex.Apply();
        return tex;
    }

    /// <summary>
    /// The arena floor: a hardwood photo (tiled every 2.5 m) with NBA-style markings painted on it: boundary,
    /// half-court line and centre circle, and a painted key with free-throw circle in the team colour.
    /// The markings are proportioned to this smaller court. The yellow 3-point line is not painted here,
    /// because it is a gameplay line that moves with the hoop.
    /// </summary>
    static Texture2D CourtTexture(Texture2D woodPhoto)
    {
        const int size = 2048;
        const float tileMetres = 2.5f, line = 0.06f;
        float width = FloorMaxX - FloorMinX, length = FloorMaxZ - FloorMinZ;
        var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        Color[] photo = woodPhoto != null ? woodPhoto.GetPixels() : null;
        int pw = woodPhoto != null ? woodPhoto.width : 1, ph = woodPhoto != null ? woodPhoto.height : 1;
        var maple = new Color(0.86f, 0.66f, 0.43f);
        var pixels = new Color[size * size];
        const float side = 6.5f, baseline = 9f, halfCourt = -4f, keyHalfWidth = 2f, freeThrow = 4.8f, circle = 1.5f;
        for (int py = 0; py < size; py++)
        for (int px = 0; px < size; px++)
        {
            float x = FloorMinX + (px + 0.5f) / size * width;
            float z = FloorMinZ + (py + 0.5f) / size * length;
            Color wood = maple;
            if (photo != null)
            {
                int sx = (int)(Mathf.Repeat(x, tileMetres) / tileMetres * pw) % pw;
                int sy = (int)(Mathf.Repeat(z, tileMetres) / tileMetres * ph) % ph;
                wood = photo[sy * pw + sx] * new Color(1.25f, 1.12f, 0.95f);   // warmer, lighter, like a maple court
            }
            bool inCourt = Mathf.Abs(x) < side && z > halfCourt - 3f && z < baseline;
            bool inKey = Mathf.Abs(x) < keyHalfWidth && z > freeThrow && z < baseline;
            float toFreeThrow = Vector2.Distance(new Vector2(x, z), new Vector2(0f, freeThrow));
            float toCentre = Vector2.Distance(new Vector2(x, z), new Vector2(0f, halfCourt));
            bool white = inCourt && (Mathf.Abs(Mathf.Abs(x) - side) < line || Mathf.Abs(z - baseline) < line || Mathf.Abs(z - halfCourt) < line / 2f
                         || Mathf.Abs(toCentre - circle) < line / 2f
                         || (Mathf.Abs(Mathf.Abs(x) - keyHalfWidth) < line / 2f && z > freeThrow && z < baseline)
                         || (Mathf.Abs(z - freeThrow) < line / 2f && Mathf.Abs(x) < keyHalfWidth)
                         || Mathf.Abs(toFreeThrow - circle) < line / 2f);
            Color c;
            if (white)
                c = new Color(0.95f, 0.95f, 0.93f);
            else if (inKey || toCentre < circle - line)
                c = Color.Lerp(wood, TeamColor, 0.78f);        // paint lets a little grain show through
            else if (!inCourt)
                c = wood * new Color(0.62f, 0.5f, 0.42f);      // darker stained apron outside the lines
            else
                c = wood;
            pixels[py * size + px] = c;
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>Orange pebbled ball with black seams, wrapped on Unity's sphere (u = around, v = up).</summary>
    static Texture2D BallTexture()
    {
        const int w = 512, h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
        var random = new System.Random(9);
        var orange = new Color(0.9f, 0.4f, 0.1f);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x / (float)w, v = y / (float)h;
            float seam = 0.006f;
            bool line = Mathf.Abs(v - 0.5f) < seam * 2f                                   // equator
                        || Mathf.Abs(Mathf.Repeat(u, 0.5f)) < seam || Mathf.Abs(Mathf.Repeat(u, 0.5f) - 0.5f) < seam   // one great circle
                        || Mathf.Abs(Mathf.Repeat(u + 0.25f + seam, 0.5f)) < seam * 2f              // the other
                        || Mathf.Abs(v - (0.5f + 0.3f * Mathf.Cos(u * Mathf.PI * 4f))) < seam * 2f;  // curved panel seams
            float pebble = 1f + ((float)random.NextDouble() - 0.5f) * 0.12f;
            tex.SetPixel(x, y, line ? new Color(0.08f, 0.06f, 0.05f) : orange * pebble);
        }
        tex.Apply();
        return tex;
    }
}
