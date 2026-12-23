using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UniGLTF;
using UniVRM10;

namespace ChappyStudio
{
    // Phase 0: one room slot, one character slot, and an independent photo camera.
    [DefaultExecutionOrder(10000)]
    public sealed partial class StudioRuntime : MonoBehaviour
    {
        private GameObject roomSlot, characterSlot, loadedRoom, loadedCharacter;
        private Camera photoCamera;
        private Light keyLight;
        private Material demoMaterial;
        private readonly List<Material> demoMaterials = new List<Material>();
        private readonly List<Transform> bones = new List<Transform>();
        private readonly List<Quaternion> restRotations = new List<Quaternion>();
        private readonly List<Vector3> poseAngles = new List<Vector3>();
        private int boneIndex;
        private int selectedSlot = 1;
        private bool importing;
        private bool smokeRunning, orbitDragging, panDragging;
        private int workflowTab;
        private string boneFilter = "";
        private Vector2 boneScroll;
        private string roomPath = "", characterPath = "", status = "Demo ready. Load your own local GLB / VRM files.";
        // These committed references are deliberately separate from editable path text fields.
        private string roomSourcePath = "", characterSourcePath = "";
        private string lastCapture = "";
        private Vector2 scroll;
        private float yaw = 22f, pitch = 14f, distance = 7f, targetHeight = 1.15f, fov = 42f;
        private float targetX, targetZ;
        private const float MinCameraDistance = 0.25f, MaxCameraDistance = 120f;
        private float lightIntensity = 1.15f, lightYaw = -35f;
        private bool orthographic, transparent;
        private int outputPreset = 0;
        private readonly string[] outputLabels = { "1280 x 720", "1920 x 1080", "1080 x 1080", "1080 x 1920" };
        private readonly int[] outputWidths = { 1280, 1920, 1080, 1080 };
        private readonly int[] outputHeights = { 720, 1080, 1080, 1920 };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartStudio()
        {
            if (FindObjectOfType<StudioRuntime>() != null) return;
            new GameObject("Chappy Studio").AddComponent<StudioRuntime>();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            // The scene created by the editor helper is empty; disable a template camera
            // if Play was pressed in Unity's default scene.
            foreach (Camera existing in FindObjectsOfType<Camera>()) existing.enabled = false;
            foreach (Light existing in FindObjectsOfType<Light>()) existing.enabled = false;
            roomSlot = new GameObject("Room slot");
            characterSlot = new GameObject("Character slot");
            photoCamera = new GameObject("Photo camera").AddComponent<Camera>();
            photoCamera.clearFlags = CameraClearFlags.SolidColor;
            photoCamera.backgroundColor = new Color(0.15f, 0.19f, 0.24f);
            photoCamera.nearClipPlane = 0.05f;
            photoCamera.farClipPlane = 150f;
            keyLight = new GameObject("Key light").AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.shadows = LightShadows.Soft;
            RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.46f);

            demoMaterial = Resources.Load<Material>("StudioDemoMaterial");
            if (demoMaterial == null)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null) throw new InvalidOperationException("Standard shader is missing.");
                demoMaterial = new Material(shader);
                demoMaterials.Add(demoMaterial);
            }
            CreateDemo();
            UpdateCamera();
        }

        private Material Tint(Color color)
        {
            if (demoTintCache.TryGetValue(color, out Material existing) && existing != null) return existing;
            Material material = new Material(demoMaterial);
            material.color = color;
            demoMaterials.Add(material);
            demoTintCache[color] = material;
            return material;
        }

        private readonly Dictionary<Color, Material> demoTintCache = new Dictionary<Color, Material>();

        private GameObject Part(string name, Transform parent, PrimitiveType type, Vector3 at,
            Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            return part;
        }

        private Transform Joint(string name, Transform parent, Vector3 at)
        {
            Transform joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = at;
            return joint;
        }

        // Original synthetic geometry; no external character or room assets.
        private void CreateDemo()
        {
            loadedRoom = CreateDemoRoom();
            loadedRoom.transform.SetParent(roomSlot.transform, false);
            loadedRoom.SetActive(true);
            loadedCharacter = CreateDemoCharacter(out var list);
            loadedCharacter.transform.SetParent(characterSlot.transform, false);
            loadedCharacter.SetActive(true);
            SetBones(list);
        }

        private GameObject CreateDemoRoom()
        {
            var root = new GameObject("Studio room (demo)");
            root.SetActive(false);
            Transform room = root.transform;
            Material floor = Tint(new Color(0.60f, 0.46f, 0.34f));
            Material wall = Tint(new Color(0.85f, 0.83f, 0.77f));
            Material teal = Tint(new Color(0.18f, 0.47f, 0.48f));
            Part("Floor", room, PrimitiveType.Cube, new Vector3(0, -0.1f, 0), new Vector3(8, 0.2f, 6), floor);
            Part("Back wall", room, PrimitiveType.Cube, new Vector3(0, 1.6f, 2.9f), new Vector3(8, 3.2f, 0.2f), wall);
            Part("Side wall", room, PrimitiveType.Cube, new Vector3(-3.9f, 1.6f, 0), new Vector3(0.2f, 3.2f, 6), wall);
            // Low bench set behind the subject.
            Part("Bench seat", room, PrimitiveType.Cube, new Vector3(1.8f, 0.45f, 1.75f), new Vector3(2.2f, 0.3f, 0.85f), teal);
            Part("Bench back", room, PrimitiveType.Cube, new Vector3(1.8f, 0.85f, 2.12f), new Vector3(2.2f, 0.7f, 0.2f), teal);
            for (int x = -1; x <= 1; x += 2)
                Part("Bench leg", room, PrimitiveType.Cube, new Vector3(1.8f + 0.85f * x, 0.15f, 1.75f), new Vector3(0.15f, 0.3f, 0.6f), floor);
            return root;
        }

        private GameObject CreateDemoCharacter(out List<Transform> list)
        {
            var root = new GameObject("Geometric mannequin (demo)");
            root.SetActive(false);
            Material body = Tint(new Color(0.80f, 0.43f, 0.23f));
            Material joints = Tint(new Color(0.21f, 0.27f, 0.34f));
            Transform torso = Joint("Torso", root.transform, new Vector3(0, 1.05f, 0));
            Part("Body", torso, PrimitiveType.Capsule, new Vector3(0, 0.18f, 0), new Vector3(0.68f, 0.53f, 0.48f), body);
            Transform head = Joint("Head", torso, new Vector3(0, 0.85f, 0));
            Part("Head mesh", head, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.58f, body);
            list = new List<Transform> { torso, head };
            for (int side = -1; side <= 1; side += 2)
            {
                string prefix = side < 0 ? "Left " : "Right ";
                Transform shoulder = Joint(prefix + "Shoulder", torso, new Vector3(side * 0.4f, 0.4f, 0));
                Transform elbow = Joint(prefix + "Elbow", shoulder, new Vector3(0, -0.38f, 0));
                Part("Upper arm", shoulder, PrimitiveType.Cube, new Vector3(0, -0.19f, 0), new Vector3(0.18f, 0.37f, 0.19f), body);
                Part("Elbow", elbow, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.2f, joints);
                Part("Forearm", elbow, PrimitiveType.Cube, new Vector3(0, -0.19f, 0), new Vector3(0.16f, 0.38f, 0.17f), body);
                Transform hip = Joint(prefix + "Hip", torso, new Vector3(side * 0.19f, -0.2f, 0));
                Transform knee = Joint(prefix + "Knee", hip, new Vector3(0, -0.35f, 0));
                Part("Thigh", hip, PrimitiveType.Cube, new Vector3(0, -0.175f, 0), new Vector3(0.25f, 0.35f, 0.25f), body);
                Part("Shin", knee, PrimitiveType.Cube, new Vector3(0, -0.175f, 0), new Vector3(0.22f, 0.35f, 0.22f), body);
                Part("Foot", knee, PrimitiveType.Cube, new Vector3(0, -0.42f, -0.08f), new Vector3(0.25f, 0.15f, 0.38f), joints);
                list.AddRange(new[] { shoulder, elbow, hip, knee });
            }
            return root;
        }

        private void SetBones(IEnumerable<Transform> source)
        {
            bones.Clear();
            restRotations.Clear();
            poseAngles.Clear();
            bones.AddRange(source.Where(t => t != null).Distinct());
            foreach (Transform bone in bones)
            {
                restRotations.Add(bone.localRotation);
                poseAngles.Add(Vector3.zero);
            }
            ClearNumericEdits();
            boneIndex = 0;
            boneFilter = "";
            boneScroll = Vector2.zero;
        }

        private static List<Transform> FindSkinBones(GameObject root)
        {
            return root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(renderer => renderer.bones ?? Array.Empty<Transform>())
                .Where(b => b != null && (b == root.transform || b.IsChildOf(root.transform)))
                .Distinct().ToList();
        }

        private sealed class ModelCandidate
        {
            public GameObject root;
            public List<Transform> rig;
            public string sourcePath;
        }

        private static string NormalizeModelPath(string input, bool character)
        {
            string path = Path.GetFullPath((input ?? "").Trim().Trim('"'));
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".glb" && !(character && extension == ".vrm"))
                throw new InvalidOperationException(character ? "Choose a local .vrm or rigged .glb." : "Choose a local .glb.");
            if (!File.Exists(path)) throw new FileNotFoundException("Model file not found: " + Path.GetFileName(path));
            return path;
        }

        private static void DiscardModel(GameObject root)
        {
            if (root == null) return;
            root.SetActive(false);
            Destroy(root);
        }

        // Stage an inactive candidate. Validation does not touch either current slot.
        private async Task<ModelCandidate> StageModel(string input, bool character)
        {
            GameObject candidate = null;
            try
            {
                string path = NormalizeModelPath(input, character);
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".vrm")
                {
                    // Raw skeleton editing for this pilot; no normalized control rig
                    // or animation is attached. Retargeting and IK are later work.
                    Vrm10Instance vrm = await Vrm10.LoadPathAsync(path,
                        canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                        showMeshes: true);
                    if (vrm == null) throw new InvalidOperationException("VRM importer returned no instance.");
                    candidate = vrm.gameObject;
                }
                else
                {
                    RuntimeGltfInstance gltf = await GltfUtility.LoadAsync(path);
                    if (gltf == null) throw new InvalidOperationException("GLB importer returned no instance.");
                    candidate = gltf.gameObject;
                    gltf.ShowMeshes();
                }
                if (candidate == null || candidate.GetComponentsInChildren<Renderer>(true).Length == 0)
                    throw new InvalidOperationException("The imported model contains no renderer.");
                candidate.SetActive(false);

                // Imported cameras/lights must not replace the studio camera or lighting.
                foreach (Camera camera in candidate.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                foreach (Light light in candidate.GetComponentsInChildren<Light>(true)) light.enabled = false;
                foreach (Animation animation in candidate.GetComponentsInChildren<Animation>(true)) animation.Stop();
                var newBones = character ? FindSkinBones(candidate) : null;
                // Reject a character with no poseable skin instead of destroying the current subject.
                if (character && newBones.Count == 0)
                    throw new InvalidOperationException("No supported skin bones were found; the current character is retained.");
                candidate.name = Path.GetFileName(path);
                var result = new ModelCandidate { root = candidate, rig = newBones, sourcePath = path };
                candidate = null; // Caller owns the staged candidate.
                return result;
            }
            catch { DiscardModel(candidate); throw; }
        }

        private async Task LoadModel(string input, bool character)
        {
            if (importing) return;
            importing = true;
            ModelCandidate candidate = null;
            try
            {
                status = "Loading model...";
                candidate = await StageModel(input, character);
                GameObject slot = character ? characterSlot : roomSlot;
                candidate.root.transform.SetParent(slot.transform, false);
                if (character)
                {
                    var previous = loadedCharacter;
                    loadedCharacter = candidate.root;
                    SetBones(candidate.rig);
                    characterPath = characterSourcePath = candidate.sourcePath;
                    selectedSlot = 1;
                    loadedCharacter.SetActive(true);
                    DiscardModel(previous);
                }
                else
                {
                    var previous = loadedRoom;
                    loadedRoom = candidate.root;
                    roomPath = roomSourcePath = candidate.sourcePath;
                    selectedSlot = 0;
                    loadedRoom.SetActive(true);
                    DiscardModel(previous);
                }
                candidate = null;
                status = character ? "Character loaded: " + bones.Count + " skin bones." : "Room loaded independently.";
            }
            catch (Exception ex)
            {
                if (candidate != null) DiscardModel(candidate.root);
                status = "Import failed: " + ex.Message;
                Debug.LogWarning(ex.Message);
            }
            finally { importing = false; }
        }

        private void UpdateCamera()
        {
            // Photo camera is the visual preview in phase 0; a separate editing camera is future work.
            float panel = CurrentSidebarWidth;
            photoCamera.rect = new Rect(panel / Mathf.Max(1, Screen.width), 0, 1 - panel / Mathf.Max(1, Screen.width), 1);
            photoCamera.ResetAspect();
            float aspect = (float)outputWidths[outputPreset] / outputHeights[outputPreset];
            // Letterbox the viewport to the selected output ratio.
            float viewW = Mathf.Max(1, Screen.width - panel), viewH = Mathf.Max(1, Screen.height);
            float width = Mathf.Min(viewW, viewH * aspect), height = width / aspect;
            photoCamera.rect = new Rect((panel + (viewW - width) * 0.5f) / Screen.width,
                (viewH - height) * 0.5f / Screen.height, width / Screen.width, height / Screen.height);
            photoCamera.aspect = aspect;
            Vector3 center = new Vector3(targetX, targetHeight, targetZ);
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            photoCamera.transform.position = center + rotation * new Vector3(0, 0, -distance);
            photoCamera.transform.LookAt(center);
            photoCamera.orthographic = orthographic;
            photoCamera.orthographicSize = Mathf.Max(0.4f, distance * 0.32f);
            photoCamera.fieldOfView = fov;
            photoCamera.farClipPlane = Mathf.Max(150f, distance * 4f);
            keyLight.transform.rotation = Quaternion.Euler(47f, lightYaw, 0);
            keyLight.intensity = lightIntensity;
        }

        private void LateUpdate()
        {
            ApplyPose();
            UpdateCamera();
        }

        private void ApplyPose()
        {
            // Apply local deltas once per frame, preserving each model's actual bind/rest rotations.
            for (int i = 0; i < bones.Count; i++)
                if (bones[i] != null) bones[i].localRotation = restRotations[i] * Quaternion.Euler(poseAngles[i]);
        }

        private void Capture(string outputFolder = null)
        {
            RenderTexture target = null;
            Texture2D image = null;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = photoCamera.targetTexture;
            Rect oldRect = photoCamera.rect;
            float oldAspect = photoCamera.aspect;
            Color oldBackground = photoCamera.backgroundColor;
            try
            {
                ApplyPose();
                int width = outputWidths[outputPreset], height = outputHeights[outputPreset];
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                photoCamera.targetTexture = target;
                photoCamera.rect = new Rect(0, 0, 1, 1);
                photoCamera.aspect = (float)width / height;
                if (transparent) photoCamera.backgroundColor = Color.clear;
                photoCamera.Render();
                RenderTexture.active = target;
                image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                string folder = outputFolder ?? Path.Combine(Application.persistentDataPath, "captures");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "Studio_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                lastCapture = path;
                status = "PNG saved.";
            }
            catch (Exception ex) { status = "Capture failed: " + ex.Message; }
            finally
            {
                photoCamera.targetTexture = previousTarget;
                photoCamera.rect = oldRect;
                photoCamera.aspect = oldAspect;
                photoCamera.backgroundColor = oldBackground;
                RenderTexture.active = previousActive;
                if (image != null) Destroy(image);
                if (target != null) RenderTexture.ReleaseTemporary(target);
            }
        }

        private static bool TryVisibleBounds(GameObject root, out Bounds result)
        {
            result = default;
            if (root == null || !root.activeInHierarchy) return false;
            bool found = false;
            foreach (Renderer visual in root.GetComponentsInChildren<Renderer>())
            {
                if (!visual.enabled || !visual.gameObject.activeInHierarchy) continue;
                if (!found) { result = visual.bounds; found = true; }
                else result.Encapsulate(visual.bounds);
            }
            return found;
        }

        private static IEnumerable<Vector3> BoundsCorners(Bounds bounds)
        {
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        yield return bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
        }

        private bool FrameObject(GameObject root)
        {
            // Fit all world-space bounds corners at the current camera orientation and output aspect.
            if (!TryVisibleBounds(root, out Bounds bounds))
            { status = "No visible geometry to frame."; return false; }
            float aspect = (float)outputWidths[outputPreset] / outputHeights[outputPreset];
            float tanV = Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f), tanH = tanV * aspect;
            const float usable = 0.82f; // Keep a border around the framed object.
            Quaternion inverse = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0));
            float required = MinCameraDistance;
            foreach (Vector3 corner in BoundsCorners(bounds))
            {
                Vector3 local = inverse * (corner - bounds.center);
                required = Mathf.Max(required, photoCamera.nearClipPlane + 0.1f - local.z);
                if (orthographic)
                    required = Mathf.Max(required, Mathf.Max(Mathf.Abs(local.y), Mathf.Abs(local.x) / aspect) / (usable * 0.32f));
                else
                    required = Mathf.Max(required, Mathf.Abs(local.y) / (usable * tanV) - local.z,
                        Mathf.Abs(local.x) / (usable * tanH) - local.z);
            }
            if (float.IsNaN(required) || float.IsInfinity(required) || required > MaxCameraDistance)
            { status = "Object is too large to frame at this scale. Reduce its scale or change camera angle."; return false; }
            targetX = bounds.center.x; targetHeight = bounds.center.y; targetZ = bounds.center.z;
            distance = Mathf.Clamp(required, MinCameraDistance, MaxCameraDistance);
            UpdateCamera();
            status = "Framed " + root.name + ".";
            return true;
        }

        private void PanCamera(Vector2 delta, float viewportHeight)
        {
            float unitsPerPixel = (orthographic ? photoCamera.orthographicSize * 2f : 2f * distance *
                Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f)) / Mathf.Max(1f, viewportHeight);
            Vector3 shift = (-photoCamera.transform.right * delta.x + photoCamera.transform.up * delta.y) * unitsPerPixel;
            targetX += shift.x; targetHeight += shift.y; targetZ += shift.z;
        }

        private void HandlePreviewInput()
        {
            var e = Event.current;
            Rect pixels = photoCamera.pixelRect;
            Rect preview = new Rect(pixels.x, Screen.height - pixels.yMax, pixels.width, pixels.height);
            if (smokeRunning || importing) { orbitDragging = panDragging = false; return; }
            if (e.type == EventType.MouseDown && (e.button == 1 || e.button == 2) && preview.Contains(e.mousePosition))
            {
                orbitDragging = e.button == 1;
                panDragging = e.button == 2;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 1 && orbitDragging)
            {
                yaw = Mathf.Repeat(yaw + e.delta.x * 0.35f + 180f, 360f) - 180f;
                pitch = Mathf.Clamp(pitch + e.delta.y * 0.35f, -20f, 75f);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 2 && panDragging)
            {
                PanCamera(e.delta, preview.height);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && ((e.button == 1 && orbitDragging) || (e.button == 2 && panDragging)))
            {
                orbitDragging = panDragging = false;
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && preview.Contains(e.mousePosition))
            {
                distance = Mathf.Clamp(distance * Mathf.Exp(e.delta.y * 0.08f), MinCameraDistance, MaxCameraDistance);
                e.Use();
            }
            else if (e.type == EventType.Ignore || e.type == EventType.MouseLeaveWindow) orbitDragging = panDragging = false;
        }

        private void OnGUI()
        {
            if (photoCamera == null) return;
            // A camera rendering to a partial viewport does not clear the rest of the
            // backbuffer. Explicitly paint the panel and letterbox after every frame
            // so resizing, aspect changes and Hide/Show never leave stale pixels.
            if (Event.current.type == EventType.Repaint)
            {
                Rect view = PreviewGuiRect();
                Color saved = GUI.color;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, view.xMin, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(view.xMax, 0, Mathf.Max(0, Screen.width - view.xMax), Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(view.xMin, 0, view.width, view.yMin), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(view.xMin, view.yMax, view.width, Mathf.Max(0, Screen.height - view.yMax)), Texture2D.whiteTexture);
                GUI.color = saved;
            }
            HandleSidebarResize();
            HandleBoneOverlay();
            HandlePreviewInput();
            float width = CurrentSidebarWidth;
            GUILayout.BeginArea(new Rect(0, 0, width, Screen.height), GUI.skin.box);
            GUI.enabled = !smokeRunning && !importing;
            if (sidebarCollapsed)
            {
                if (GUILayout.Button("Show", GUILayout.Height(32)))
                { sidebarCollapsed = false; UpdateCamera(); }
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("CHAPPY 3D STUDIO", GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Hide", GUILayout.Width(46)))
                { sidebarCollapsed = true; ClearNumericEdits(); UpdateCamera(); }
                GUILayout.EndHorizontal();
                int nextTab = GUILayout.Toolbar(workflowTab, new[] { "Scene", "Pose", "Camera", "Photo" }, GUILayout.Width(ContentWidth));
                if (nextTab != workflowTab) { workflowTab = nextTab; scroll = Vector2.zero; ClearNumericEdits(); }
                scroll = GUILayout.BeginScrollView(scroll, false, true);
                GUILayout.BeginVertical(GUILayout.Width(ContentWidth), GUILayout.MaxWidth(ContentWidth));
                if (workflowTab == 0) DrawSceneControls();
                else if (workflowTab == 1) DrawPoseControls();
                else if (workflowTab == 2) DrawCameraControls();
                else DrawPhotoControls();
                GUILayout.EndVertical();
                GUILayout.EndScrollView();
                GUI.enabled = true;
                GUILayout.Label(status, new GUIStyle(GUI.skin.label) { wordWrap = true, clipping = TextClipping.Clip },
                    GUILayout.Width(Mathf.Max(1f, width - 12f)), GUILayout.MaxHeight(64f));
            }
            GUI.enabled = true;
            GUILayout.EndArea();
            if (!sidebarCollapsed)
                GUI.Box(new Rect(width - SidebarDivider, 0, SidebarDivider, Screen.height), GUIContent.none);
        }

        private void DrawSceneControls()
        {
            GUILayout.Label("ROOM  /  GLB");
            BoundedLabel(loadedRoom != null ? loadedRoom.name : "No room");
            roomPath = BoundedField(roomPath);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Choose GLB...", GUILayout.Width(HalfContentWidth))) BrowseAndLoad(false);
            if (GUILayout.Button("Load path", GUILayout.Width(HalfContentWidth))) _ = LoadModel(roomPath, false);
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(roomSourcePath) && GUILayout.Button("Reload loaded room")) _ = LoadModel(roomSourcePath, false);
            GUILayout.Label("CHARACTER  /  VRM or rigged GLB");
            BoundedLabel(loadedCharacter != null ? loadedCharacter.name : "No character");
            characterPath = BoundedField(characterPath);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Choose model...", GUILayout.Width(HalfContentWidth))) BrowseAndLoad(true);
            if (GUILayout.Button("Load path", GUILayout.Width(HalfContentWidth))) _ = LoadModel(characterPath, true);
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            int nextSlot = GUILayout.Toolbar(selectedSlot, new[] { "Room", "Character" }, GUILayout.Width(ContentWidth));
            if (nextSlot != selectedSlot) { selectedSlot = nextSlot; ClearNumericEdits(); }
            Transform slot = selectedSlot == 0 ? roomSlot.transform : characterSlot.transform;
            bool visible = GUILayout.Toggle(slot.gameObject.activeSelf, "Visible");
            slot.gameObject.SetActive(visible);
            if (TryVisibleBounds(slot.gameObject, out Bounds bounds))
                BoundedLabel($"Bounds (m): {bounds.size.x:0.###} x {bounds.size.y:0.###} x {bounds.size.z:0.###}");
            string scope = selectedSlot == 0 ? "room" : "character";
            slot.localPosition = VectorSliders("Position (m)", scope + ".position", slot.localPosition, -SlotTranslationLimit, SlotTranslationLimit, -5f, 5f);
            float angle = Mathf.DeltaAngle(0f, slot.localEulerAngles.y);
            angle = Slider("Turn", scope + ".turn", angle, -180, 180);
            slot.localRotation = Quaternion.Euler(0, angle, 0);
            float scale = Slider("Scale", scope + ".scale", slot.localScale.x, MinSlotScale, MaxSlotScale, logarithmic: true);
            slot.localScale = Vector3.one * scale;
            if (GUILayout.Button("Reset placement")) { ClearNumericEdits(); slot.localPosition = Vector3.zero; slot.localRotation = Quaternion.identity; slot.localScale = Vector3.one; }
            DrawSavedSceneControls();
        }

        private void DrawPoseControls()
        {
            GUILayout.Label("CHARACTER POSE");
            if (bones.Count == 0) { GUILayout.Label("Load a rigged character to edit its pose."); return; }
            showBoneOverlay = GUILayout.Toggle(showBoneOverlay, "Show joints in preview (X-ray)");
            BoundedLabel("Click a joint in the preview or choose it below.");
            GUILayout.Label("Find joint by name");
            boneFilter = BoundedField(boneFilter);
            boneScroll = GUILayout.BeginScrollView(boneScroll, false, true, GUILayout.Height(172), GUILayout.Width(ContentWidth));
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i] == null || bones[i].name.IndexOf(boneFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (BoundedListToggle(i == boneIndex, bones[i].name) && i != boneIndex) { boneIndex = i; ClearNumericEdits(); }
            }
            GUILayout.EndScrollView();
            BoundedLabel("Selected: " + (bones[boneIndex] != null ? bones[boneIndex].name : "(missing)"));
            poseAngles[boneIndex] = VectorSliders("Rest-relative angle", "bone." + boneIndex, poseAngles[boneIndex], -120, 120);
            if (GUILayout.Button("Reset joint")) { ClearNumericEdits(); poseAngles[boneIndex] = Vector3.zero; }
            if (GUILayout.Button("Reset pose")) { ClearNumericEdits(); for (int i = 0; i < poseAngles.Count; i++) poseAngles[i] = Vector3.zero; }
            DrawPosePresetControls();
        }

        private void DrawCameraControls()
        {
            GUILayout.Label("CAMERA");
            BoundedLabel("Right: orbit | Middle: pan | Wheel: zoom");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Frame room", GUILayout.Width(HalfContentWidth))) { ClearNumericEdits(); FrameObject(roomSlot); }
            if (GUILayout.Button("Frame character", GUILayout.Width(HalfContentWidth))) { ClearNumericEdits(); FrameObject(characterSlot); }
            GUILayout.EndHorizontal();
            yaw = Slider("Orbit", "camera.yaw", yaw, -180, 180);
            pitch = Slider("Elevation", "camera.pitch", pitch, -20, 75);
            distance = Slider("Distance", "camera.distance", distance, MinCameraDistance, MaxCameraDistance, logarithmic: true);
            targetX = Slider("Target X", "camera.x", targetX, -10000f, 10000f, -15f, 15f);
            targetHeight = Slider("Target height", "camera.height", targetHeight, -10000f, 10000f, -5f, 15f);
            targetZ = Slider("Target Z", "camera.z", targetZ, -10000f, 10000f, -15f, 15f);
            orthographic = GUILayout.Toggle(orthographic, "Orthographic");
            if (!orthographic) fov = Slider("Field of view", "camera.fov", fov, 15, 90);
            if (GUILayout.Button("Reset camera"))
            { ClearNumericEdits(); yaw = 22f; pitch = 14f; distance = 7f; targetX = targetZ = 0f; targetHeight = 1.15f; fov = 42f; orthographic = false; }
            GUILayout.Label("LIGHT");
            lightIntensity = Slider("Intensity", "light.intensity", lightIntensity, 0, 3);
            lightYaw = Slider("Direction", "light.yaw", lightYaw, -180, 180);
        }

        private void DrawPhotoControls()
        {
            GUILayout.Label("PHOTO");
            outputPreset = GUILayout.SelectionGrid(outputPreset, outputLabels, 2);
            transparent = GUILayout.Toggle(transparent, "Transparent sky");
            BoundedLabel("Hide room for a character-only PNG.");
            if (GUILayout.Button("Capture PNG", GUILayout.Height(36))) { UpdateCamera(); Capture(); }
            if (!string.IsNullOrEmpty(lastCapture)) BoundedField(lastCapture);
        }

        private void BrowseAndLoad(bool character)
        {
            try
            {
                string path = StudioFilePicker.ChooseModel(character);
                if (string.IsNullOrEmpty(path)) return;
                if (character) characterPath = path; else roomPath = path;
                _ = LoadModel(path, character);
            }
            catch (Exception ex) { status = "Could not open file picker: " + ex.Message; }
        }

        private void OnDestroy()
        {
            foreach (Material mat in demoMaterials) if (mat != null) Destroy(mat);
        }
    }
}
