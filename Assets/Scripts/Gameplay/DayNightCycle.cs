using UnityEngine;

namespace Gameplay
{
    [DisallowMultipleComponent, RequireComponent(typeof(Light))]
    public sealed class DayNightCycle : MonoBehaviour
    {
        [System.Serializable]
        private struct Lighting
        {
            public Color lightColor;
            [Min(0)] public float intensity;
            public Color sky, horizon, ground, fog;
            [Min(0)] public float fogDensity;
        }

        private const int PhaseCount = 3;
        public static float Darkness { get; private set; }
        private static readonly int ForestDarkness = Shader.PropertyToID("_ForestDarkness");
        [SerializeField] private Camera sceneCamera;
        [SerializeField, Min(1f)] private float secondsPerPhase = 120f;
        [SerializeField, Min(0f)] private float transitionSeconds = 12f;
        [SerializeField] private bool paused;

        [Tooltip("Scrub in Play mode. Day starts at 0, evening at 1/3, night at 2/3.")] [SerializeField, Range(0f, 1f)]
        private float cyclePosition;

        [SerializeField] private Lighting evening = new()
        {
            lightColor = new(.55f, .69f, 1f),
            intensity = .24f,
            sky = new(.20f, .275f, .42f),
            horizon = new(.14f, .18f, .26f),
            ground = new(.085f, .08f, .105f),
            fog = new(.145f, .205f, .305f),
            fogDensity = .042f
        };

        [SerializeField] private Lighting night = new()
        {
            lightColor = new(.46f, .60f, 1f),
            intensity = .115f,
            sky = new(.137f, .193f, .325f),
            horizon = new(.086f, .118f, .19f),
            ground = new(.051f, .05f, .08f),
            fog = new(.075f, .116f, .205f),
            fogDensity = .047f
        };

        private Light sun;
        private Lighting day;
        private Color background;
        private int lastPhase;
        private float lastFade;

        private void OnEnable()
        {
            // The authored scene is Stage 1. Never derive daylight from a previous frame.
            sun = GetComponent<Light>();
            day = new Lighting
            {
                lightColor = sun.color,
                intensity = sun.intensity,
                sky = RenderSettings.ambientSkyColor,
                horizon = RenderSettings.ambientEquatorColor,
                ground = RenderSettings.ambientGroundColor,
                fog = RenderSettings.fogColor,
                fogDensity = RenderSettings.fogDensity
            };
            if (sceneCamera) 
                background = sceneCamera.backgroundColor;
            
            lastPhase = -1;
            UpdateLighting();
        }

        private void Update()
        {
            if (!paused)
                cyclePosition = Mathf.Repeat(cyclePosition + Time.deltaTime / (PhaseCount * secondsPerPhase), 1f);
            UpdateLighting();
        }

        private void UpdateLighting()
        {
            float time = Mathf.Repeat(cyclePosition, 1f) * PhaseCount;
            int phase = Mathf.FloorToInt(time);
            float remaining = (1 - (time - phase)) * secondsPerPhase;
            float duration = Mathf.Min(transitionSeconds, secondsPerPhase);
            float fade = duration > 0 ? Mathf.SmoothStep(1, 0, remaining / duration) : 0;
            if (phase == lastPhase && fade == lastFade) 
                return;
            
            lastPhase = phase;
            lastFade = fade;
            Darkness = Mathf.Lerp(phase * .5f, (phase + 1) % PhaseCount * .5f, fade);
            Shader.SetGlobalFloat(ForestDarkness, Darkness);
            switch (phase)
            {
                case 0: Apply(day, evening, fade, background, evening.fog); break;
                case 1: Apply(evening, night, fade, evening.fog, night.fog); break;
                case 2: Apply(night, day, fade, night.fog, background); break;
            }
        }

        private void OnValidate() => lastPhase = -1;

        private void OnDisable()
        {
            Darkness = 0;
            Shader.SetGlobalFloat(ForestDarkness, 0);
            if (sun) 
                Apply(day, day, 0, background, background);
        }

        private void Apply(in Lighting from, in Lighting to, float fade, Color fromSky, Color toSky)
        {
            sun.color = Color.Lerp(from.lightColor, to.lightColor, fade);
            sun.intensity = Mathf.Lerp(from.intensity, to.intensity, fade);
            RenderSettings.ambientSkyColor = Color.Lerp(from.sky, to.sky, fade);
            RenderSettings.ambientEquatorColor = Color.Lerp(from.horizon, to.horizon, fade);
            RenderSettings.ambientGroundColor = Color.Lerp(from.ground, to.ground, fade);
            RenderSettings.fogColor = Color.Lerp(from.fog, to.fog, fade);
            RenderSettings.fogDensity = Mathf.Lerp(from.fogDensity, to.fogDensity, fade);
            
            if (sceneCamera) 
                sceneCamera.backgroundColor = Color.Lerp(fromSky, toSky, fade);
        }
    }
}