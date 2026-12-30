using UnityEngine;

namespace Gameplay
{
    public sealed class Moonstar : MonoBehaviour
    {
        private static readonly int Glow = Shader.PropertyToID("_Glow");
        private Renderer petals;
        private Light spill;
        private MaterialPropertyBlock properties;
        private float last;

        public Moonstar(MaterialPropertyBlock properties)
        {
            this.properties = properties;
        }

        private void Awake()
        {
            petals = GetComponent<Renderer>();
            spill = GetComponentInChildren<Light>();
            properties = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            last = -1;
            LateUpdate();
        }

        private void LateUpdate()
        {
            float glow = DayNightCycle.Darkness;
            if (last == glow) 
                return;
            
            last = glow;
            properties.SetFloat(Glow, glow);
            petals.SetPropertyBlock(properties);
            spill.intensity = .85f * glow;
            spill.enabled = glow > 0;
        }
    }
}
