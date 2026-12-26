using Generators.MeshGenerator;
using UnityEditor;
using UnityEngine;

namespace Editor.Preview.Geology
{
    public sealed class RockFormationPreviewWindow : EditorWindow
    {
        [SerializeField] private RockFormationSettings settings = new();
        [SerializeField] private float yaw = 32, pitch = 18, zoom = 1, lightAngle = -48;
        [SerializeField] private int mode = 1;
        private Vector2 scroll;
        private PreviewRenderUtility preview;
        private Material material;
        private Mesh mesh;
        private int triangles;

        [MenuItem("World/Rock Formation Preview")]
        public static void Open() => GetWindow<RockFormationPreviewWindow>("Rock Formation");

        private void OnEnable() => minSize = new Vector2(690, 470);

        private void OnDisable()
        {
            preview?.Cleanup();
            preview = null;
            if (mesh) DestroyImmediate(mesh);
            if (material) DestroyImmediate(material);
        }

        private void Rebuild()
        {
            var geometry = RockFormationGenerator.Generate(settings);
            var next = geometry.CreateMesh();
            next.hideFlags = HideFlags.HideAndDontSave;
            if (mesh) DestroyImmediate(mesh);
            mesh = next;
            triangles = geometry.triangles.Length/3;
        }

        private void Preset(string name, Vector3 size, float taper, float lean, float bevel)
        {
            if (!GUILayout.Button(name)) return;
            settings = new RockFormationSettings
            {
                seed = settings.seed, size = size, taper = taper, lean = lean, bevel = bevel
            };
            GUI.changed = true;
        }

        private void Controls()
        {
            using var panel = new EditorGUILayout.VerticalScope(GUILayout.Width(298));
            scroll = EditorGUILayout.BeginScrollView(scroll,GUILayout.Width(298));
            float previous = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 108;
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Formation",EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                Preset("Pillar",new Vector3(6,12,5),0.28f,0.12f,0.48f);
                Preset("Slab",new Vector3(11,4,6),0.08f,-0.16f,0.22f);
                Preset("Boulder",new Vector3(6,5,5),0.16f,0.07f,0.82f);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                settings.seed = EditorGUILayout.IntField("Seed",settings.seed);
                if (GUILayout.Button("−",GUILayout.Width(26))) { settings.seed--; GUI.changed = true; }
                if (GUILayout.Button("+",GUILayout.Width(26))) { settings.seed++; GUI.changed = true; }
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Dimensions in metres",EditorStyles.boldLabel);
            settings.size.x = EditorGUILayout.Slider("Width",settings.size.x,0.5f,40);
            settings.size.y = EditorGUILayout.Slider("Height",settings.size.y,0.5f,60);
            settings.size.z = EditorGUILayout.Slider("Depth",settings.size.z,0.5f,40);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Shape",EditorStyles.boldLabel);
            settings.sides = EditorGUILayout.IntSlider("Side planes",settings.sides,4,14);
            settings.taper = EditorGUILayout.Slider("Taper",settings.taper,-0.4f,0.7f);
            settings.lean = EditorGUILayout.Slider("Lean",settings.lean,-0.65f,0.65f);
            settings.bevel = EditorGUILayout.Slider("Bevel",settings.bevel,0,1);
            settings.fractures = EditorGUILayout.IntSlider("Fractures",settings.fractures,0,12);
            settings.fractureDepth = EditorGUILayout.Slider("Cut depth",settings.fractureDepth,0,0.45f);
            settings.weathering = EditorGUILayout.Slider("Weathering",settings.weathering,0,0.15f);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Mesh",EditorStyles.boldLabel);
            settings.resolution = EditorGUILayout.IntSlider("Resolution",settings.resolution,4,64);
            settings.creaseAngle = EditorGUILayout.Slider("Crease angle",settings.creaseAngle,0,180);
            if (EditorGUI.EndChangeCheck() || !mesh) Rebuild();
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Preview lighting",EditorStyles.boldLabel);
            lightAngle = EditorGUILayout.Slider("Light azimuth",lightAngle,-180,180);
            EditorGUIUtility.labelWidth = previous;
            EditorGUILayout.EndScrollView();
            if (GUILayout.Button("Save mesh asset…",GUILayout.Height(26)))
            {
                string path = EditorUtility.SaveFilePanelInProject("Save rock mesh","Rock "+settings.seed,
                    "asset","Save a mesh for triplanar materials. Preview shading is excluded.");
                if (path.Length == 0) return;
                Mesh copy = Instantiate(mesh);
                copy.hideFlags = HideFlags.None;
                copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(copy,path);
                EditorGUIUtility.PingObject(copy);
            }
        }

        private void OnGUI()
        {
            using var layout = new EditorGUILayout.HorizontalScope();
            Controls();
            using var canvas = new EditorGUILayout.VerticalScope();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                mode = GUILayout.Toolbar(mode,new[] {"Clay","Weathered","Normals"},EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Frame",EditorStyles.toolbarButton)) { yaw = 32; pitch = 18; zoom = 1; }
            }
            Rect rect = GUILayoutUtility.GetRect(1,1,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
            if (mesh)
                EditorGUILayout.LabelField($"{mesh.vertexCount:N0} vertices    {triangles:N0} triangles     •     Drag to orbit    Scroll to zoom",EditorStyles.centeredGreyMiniLabel);
            if (rect.width < 2 || rect.height < 2) return;
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive,rect);
            if (rect.Contains(e.mousePosition) && e.type == EventType.MouseDown && e.button == 0)
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
            if (GUIUtility.hotControl == id && e.type == EventType.MouseDrag)
            {
                yaw -= e.delta.x*0.55f;
                pitch = Mathf.Clamp(pitch+e.delta.y*0.55f,-89,89);
                e.Use();
                Repaint();
            }
            if (GUIUtility.hotControl == id && e.type == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
            if (rect.Contains(e.mousePosition) && e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom*Mathf.Exp(-e.delta.y*0.06f),0.4f,5);
                e.Use();
                Repaint();
            }
            if (e.type == EventType.Repaint && mesh) DrawRock(rect);
        }

        private void DrawRock(Rect rect)
        {
            if (!material)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/Preview/Geology/RockFormationPreview.shader");
                if (!shader || !shader.isSupported) { GUI.Label(rect,"Rock preview shader unavailable."); return; }
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            preview ??= new PreviewRenderUtility();
            var camera = preview.camera;
            float radius = mesh.bounds.extents.magnitude;
            camera.orthographic = true;
            camera.orthographicSize = radius*1.04f*Mathf.Max(1,rect.height/rect.width)/zoom;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = radius*6;
            camera.clearFlags = CameraClearFlags.Color;
            camera.backgroundColor = new Color(0.12f,0.145f,0.17f);
            var rotation = Quaternion.Euler(pitch,yaw,0);
            camera.transform.SetPositionAndRotation(mesh.bounds.center - rotation*Vector3.forward*(radius*3),rotation);
            material.SetFloat("_Mode",mode);
            material.SetVector("_Sun",Quaternion.Euler(0,yaw+lightAngle,0)*new Vector3(0,0.85f,-1).normalized);
            material.SetFloat("_Phase",settings.seed & 1023);
            preview.BeginPreview(rect,GUIStyle.none);
            Texture texture;
            try
            {
                preview.DrawMesh(mesh,Matrix4x4.identity,material,0);
                preview.Render(true);
            }
            finally { texture = preview.EndPreview(); }
            GUI.DrawTexture(rect,texture,ScaleMode.StretchToFill,false);
        }
    }
}
