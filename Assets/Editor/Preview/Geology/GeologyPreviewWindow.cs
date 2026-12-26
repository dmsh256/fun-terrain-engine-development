using System.Collections.Generic;
using Settings;
using UnityEditor;
using UnityEngine;
using WorldGeneration;
using WorldGeneration.Geology;
using WorldGeneration.WorldStructuralModifiers;

namespace Editor.Preview.Geology
{
    public sealed class GeologyPreviewWindow : EditorWindow
    {
        private enum Layer { StructuralHeight, RockHardness, LocalRelief, DownhillDirection, CliffPotential, SelectedPaths }
        [SerializeField] private WorldSettings world;
        [SerializeField] private HeightMapSettings heights;
        [SerializeField] private MeshSettings mesh;
        [SerializeField] private Layer layer = Layer.SelectedPaths;
        [SerializeField] private int seed, resolution = 256;
        [SerializeField] private float radius = 150, fullRelief = 24, rockScale = 180;
        [SerializeField] private float interval = 10, threshold = 0.2f, minLength = 30, separation = 24;
        [SerializeField] private Vector2 center;
        [SerializeField] private int zoom = 1;
        private GeologyMap map;
        private List<List<Vector2>> paths;
        private Texture2D texture;
        private Vector2 scroll;
        private string error;
        private bool stale;
        private float pathLength;
        private static readonly Color Line = new(1, 0.68f, 0.16f);

        [MenuItem("World/Geology Preview")]
        public static void Open() => GetWindow<GeologyPreviewWindow>("Geology Preview");

        private void OnEnable()
        {
            minSize = new Vector2(720, 490);
            wantsMouseMove = true;
            if (!world)
            {
                world = AssetDatabase.LoadAssetAtPath<WorldSettings>("Assets/Terrain Assets/World Settings.asset");
                if (world) seed = world.seed;
                LoadSettings();
            }
            if (!heights) heights = AssetDatabase.LoadAssetAtPath<HeightMapSettings>("Assets/Terrain Assets/HeightSettings/Global Height Settings.asset");
            if (!mesh) mesh = AssetDatabase.LoadAssetAtPath<MeshSettings>("Assets/Terrain Assets/Mesh Settings.asset");
        }

        private void OnDisable()
        {
            if (texture) DestroyImmediate(texture);
        }

        private void LoadSettings()
        {
            var g = world ? world.cliffSettings?.geology : null;
            if (g == null) return;
            resolution = g.resolution;
            radius = g.radius;
            fullRelief = g.fullRelief;
            rockScale = g.rockScale;
            interval = g.interval;
            threshold = g.threshold;
            minLength = g.minLength;
            separation = g.separation;
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(276)))
                {
                    scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Width(276), GUILayout.ExpandHeight(true));
                    float previous = EditorGUIUtility.labelWidth;
                    EditorGUIUtility.labelWidth = 110;
                    Controls();
                    EditorGUIUtility.labelWidth = previous;
                    EditorGUILayout.EndScrollView();
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    layer = (Layer)EditorGUILayout.EnumPopup("Map layer",layer);
                    if (EditorGUI.EndChangeCheck() && map != null) Paint();
                    if (error != null) EditorGUILayout.HelpBox(error,MessageType.Error);
                    if (map == null)
                        EditorGUILayout.HelpBox("Generate a structural map to inspect potential cliff paths. This preview makes no changes to your world.",MessageType.Info);
                    else DrawMap();
                }
            }
        }

        private void Controls()
        {
            GUILayout.Label("Terrain source",EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var next = (WorldSettings)EditorGUILayout.ObjectField("World",world,typeof(WorldSettings),false);
            if (next != world)
            {
                world = next;
                if (world) seed = world.seed;
                LoadSettings();
                zoom = 1;
            }
            heights = (HeightMapSettings)EditorGUILayout.ObjectField("Heights",heights,typeof(HeightMapSettings),false);
            mesh = (MeshSettings)EditorGUILayout.ObjectField("Mesh",mesh,typeof(MeshSettings),false);
            seed = EditorGUILayout.IntField("Preview seed",seed);
            if (world && GUILayout.Button("Use world seed")) { seed = world.seed; stale = true; }
            resolution = EditorGUILayout.IntSlider("Intervals",resolution,128,512);
            GUILayout.Space(6);
            GUILayout.Label("Geology  ·  world units",EditorStyles.boldLabel);
            radius = EditorGUILayout.Slider("Probe radius",radius,15,500);
            fullRelief = EditorGUILayout.Slider("Full relief",fullRelief,2,150);
            rockScale = EditorGUILayout.Slider("Rock scale",rockScale,20,1500);
            if (EditorGUI.EndChangeCheck()) stale = true;
            using (new EditorGUI.DisabledScope(!world || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Load world settings"))
                {
                    seed = world.seed;
                    LoadSettings();
                    Generate(Vector2.zero,1);
                }
            }

            using (new EditorGUI.DisabledScope(!world || !mesh || !heights || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Generate preview",GUILayout.Height(28))) Generate(center,zoom);
                if (zoom > 1 && GUILayout.Button("Return to whole world")) Generate(Vector2.zero,1);
            }
            if (stale && map != null) EditorGUILayout.HelpBox("Source changed. Generate to update the map.",MessageType.Warning);
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorGUILayout.HelpBox("Generation is available in Edit Mode.",MessageType.Info);
            GUILayout.Space(6);
            GUILayout.Label("Path selection  ·  live",EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            threshold = EditorGUILayout.Slider("Min potential",threshold,0.01f,1);
            interval = EditorGUILayout.Slider("Contour step",interval,2,80);
            minLength = EditorGUILayout.Slider("Min length",minLength,2,300);
            separation = EditorGUILayout.Slider("Spacing",separation,0,150);
            if (EditorGUI.EndChangeCheck() && map != null) SelectPaths();
            if (map == null) return;
            GUILayout.Label($"{paths.Count} paths   ·   {pathLength:N0} units total");
            GUILayout.Label($"Peak potential {map.maxPotential:F2}   ·   relief {map.maxRelief:F1}");
            if (paths.Count == 0)
                EditorGUILayout.HelpBox("No paths qualify. Inspect Cliff Potential, lower Min potential or reduce Contour step and Min length.",MessageType.Info);
            if (map.radius < radius)
                GUILayout.Label($"Local probe radius capped at {map.radius:F1} units.",EditorStyles.wordWrappedMiniLabel);
            if (map.step > map.radius / 7.5f)
                EditorGUILayout.HelpBox("Coarse sampling. Click a region to resample at finer spacing.",MessageType.Info);
            using (new EditorGUI.DisabledScope(stale || zoom != 1 || !world || world.cliffSettings == null ||
                       EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Apply path settings to world"))
                {
                    Undo.RecordObject(world,"Apply geology settings");
                    world.cliffSettings.geology = new Settings.WorldStructuralModifiers.GeologySettings
                    {
                        resolution = resolution, radius = radius, fullRelief = fullRelief, rockScale = rockScale,
                        interval = interval, threshold = threshold, minLength = minLength, separation = separation
                    };
                    EditorUtility.SetDirty(world);
                }
            }
            GUILayout.Label("Apply copies the whole-world analysis and path controls only. Seed and zoom stay local.",EditorStyles.wordWrappedMiniLabel);
        }

        private void Generate(Vector2 focus, int magnification)
        {
            try
            {
                float width = (world.worldSizeInChunksX / 2) * 2 * mesh.meshWorldSize;
                if (width <= 0 || mesh.meshScale <= 0) throw new System.ArgumentException("Check world size and mesh scale.");
                float span = width / magnification;
                float limit = (width-span)*0.5f;
                focus.x = Mathf.Clamp(focus.x,-limit,limit);
                focus.y = Mathf.Clamp(focus.y,-limit,limit);
                map = WorldContextSettings.PreviewWithSeed(seed, () =>
                {
                    var structure = new WorldStructureGenerator().Generate(world, heights, mesh, 100, false);
                    return GeologyMap.Generate(structure,world,heights,mesh,seed,resolution+1,focus,span,radius,fullRelief,rockScale);
                });
                center = focus;
                zoom = magnification;
                error = null;
                stale = false;
                SelectPaths();
                Paint();
            }
            catch (System.Exception ex)
            {
                map = null;
                error = ex.Message;
            }
            Repaint();
        }

        private void SelectPaths()
        {
            paths = GeologyContours.Select(map,interval,threshold,minLength,separation);
            pathLength = 0;
            foreach (var line in paths)
            for (int i = 1; i < line.Count; i++)
                pathLength += Vector2.Distance(line[i-1],line[i]) * map.step;
        }

        private void Paint()
        {
            int n = map.size;
            if (texture && texture.width != n) DestroyImmediate(texture);
            if (!texture)
                texture = new Texture2D(n,n,TextureFormat.RGBA32,false)
                {
                    hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            Color32[] pixels = new Color32[n*n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var s = map.samples[x,y];
                float elevation = Mathf.InverseLerp(map.minHeight,map.maxHeight,s.height);
                Color color;
                switch (layer)
                {
                    case Layer.RockHardness: color = Ramp(s.hardness); break;
                    case Layer.LocalRelief: color = Ramp(s.relief / Mathf.Max(0.001f,map.maxRelief)); break;
                    case Layer.DownhillDirection:
                        color = s.downhill == Vector2.zero ? Color.gray :
                            Color.HSVToRGB(Mathf.Repeat(Mathf.Atan2(s.downhill.y,s.downhill.x)/(2*Mathf.PI),1),0.74f,0.95f);
                        break;
                    case Layer.CliffPotential: color = Ramp(s.potential); break;
                    default:
                        color = Color.Lerp(new Color(0.11f,0.23f,0.21f), new Color(0.87f,0.87f,0.8f),elevation);
                        color *= 0.85f + 0.15f * Vector2.Dot(s.downhill,new Vector2(-0.7f,0.7f));
                        break;
                }
                if (s.height <= map.water && layer != Layer.RockHardness)
                    color = new Color(0.07f,0.21f,0.35f);
                pixels[y*n+x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private static Color Ramp(float value)
        {
            Color mid = new(0.09f,0.67f,0.63f);
            return value < 0.5f ? Color.Lerp(new Color(0.07f,0.08f,0.17f),mid,value*2)
                : Color.Lerp(mid,new Color(1,0.86f,0.35f),value*2-1);
        }

        private void DrawMap()
        {
            GUILayout.Label($"Seed {map.seed}    ·    {zoom}×    ·    {map.step:F2} units/sample    ·    +Z up, +X right");
            string legend = layer switch
            {
                Layer.SelectedPaths => "Gold lines mark selected paths over structural elevation",
                Layer.StructuralHeight => $"Low {map.minHeight:F1}   →   high {map.maxHeight:F1}    ·    water {map.water:F1}",
                Layer.DownhillDirection => "Red +X    ·    lime +Z    ·    cyan −X    ·    violet −Z    ·    gray flat",
                Layer.LocalRelief => $"Dark 0   →   gold {map.maxRelief:F1} units",
                Layer.RockHardness => "Dark soft rock   →   gold hard rock",
                _ => "Dark 0   →   gold 1    ·    blue water"
            };
            GUILayout.Label(legend,EditorStyles.miniLabel);
            Rect area = GUILayoutUtility.GetRect(100,100,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
            float side = Mathf.Min(area.width,area.height);
            Rect rect = new(area.center.x-side/2,area.center.y-side/2,side,side);
            float scale = side / (map.size-1);
            float inset = 0.5f / map.size;
            GUI.DrawTextureWithTexCoords(rect,texture,new Rect(inset,inset,1-2*inset,1-2*inset));
            if (layer == Layer.SelectedPaths && Event.current.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                Color previous = Handles.color;
                Handles.color = Line;
                foreach (var line in paths)
                {
                    Vector3[] points = new Vector3[line.Count];
                    for (int i = 0; i < line.Count; i++)
                        points[i] = new Vector3(rect.x+line[i].x*scale,rect.yMax-line[i].y*scale);
                    Handles.DrawAAPolyLine(2.5f,points);
                }
                Handles.color = previous;
                Handles.EndGUI();
            }
            Event e = Event.current;
            if (e.type == EventType.MouseMove) Repaint();
            string info = "Hover to inspect    ·    click to resample 2×    ·    right-click to zoom out";
            if (side > 0 && rect.Contains(e.mousePosition))
            {
                int x = Mathf.RoundToInt((e.mousePosition.x-rect.x)/scale);
                int y = Mathf.RoundToInt((rect.yMax-e.mousePosition.y)/scale);
                var s = map.samples[x,y];
                Vector2 pos = map.origin + new Vector2(x,y)*map.step;
                info = $"X {pos.x:F1}   Z {pos.y:F1}   Height {s.height:F1}   Hardness {s.hardness:F2}\n" +
                       $"Relief {s.relief:F1}   Potential {s.potential:F2}   Downhill {s.downhill.ToString("F2")}";
                if (e.type == EventType.MouseDown && e.button <= 1 && !stale && !EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    int next = Mathf.Clamp(e.button == 0 ? zoom*2 : zoom/2,1,128);
                    e.Use();
                    if (next != zoom) Generate(pos,next);
                }
            }
            GUILayout.Label(info,EditorStyles.wordWrappedMiniLabel,GUILayout.Height(34));
        }
    }
}
