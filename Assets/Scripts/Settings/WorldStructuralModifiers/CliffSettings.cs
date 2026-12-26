using UnityEngine;

namespace Settings.WorldStructuralModifiers
{
    [System.Serializable]
    public class CliffSettings
    {
        public bool enabled;
        public bool useTestShelf;
        public GeologySettings geology = new();
        [Range(0.1f, 0.9f)] public float reliefFraction = 0.55f;
        [Min(2f)] public float shoulderWidth = 24;
        [Tooltip("Maximum implicit drop, or exact test shelf height.")]
        [Min(1f)] public float height = 25f;
        [Min(0f)] public float displacement = 1.5f;
        [Header("Implicit cliff geometry")]
        [Tooltip("Maximum shift along each horizontal axis for broad buttresses and recesses, in metres.")]
        [Min(0)] public float formationDepth = 6f;
        [Tooltip("Typical horizontal size of a rock formation in metres.")]
        [Min(8)] public float formationScale = 26f;
        [Tooltip("Amount of weak rock that erodes back to the original hillside. Zero keeps the whole contour.")]
        [Range(0,1)] public float outcropBreaks = 0.42f;
        [Tooltip("Horizontal variation of the planned rim in world units.")]
        [Min(0f)] public float rimVariation = 3f;
        [Tooltip("Average vertical spacing between rock ledges in world units.")]
        [Min(1f)] public float bedThickness = 4f;
        [Tooltip("Width of exposed ground above the cliff edge, in metres.")]
        [Min(0.1f)] public float rimExposureWidth = 3f;
        [Tooltip("Maximum fraction of the drop lost in sheltered recesses.")]
        [Range(0, 1)] public float recessErosion = 0.48f;
        [Header("Exposed rock formations")]
        public bool generateRockFormations = true;
        [Tooltip("Mean distance between candidate pillars along the cliff, in metres.")]
        [Range(3f,15f)] public float rockSpacing = 4.8f;
        [Range(0,1)] public float rockCoverage = 0.94f;
        [Tooltip("Minimum cliff drop in metres required for embedded pillars.")]
        [Min(0)] public float minimumPillarDrop = 3f;
        [Tooltip("Chance of a secondary spur on pillars with at least five metres of drop.")]
        [Range(0, 1)] public float spurChance = 0.55f;
        [Tooltip("Subdivisions per side of each runtime rock. Triangle count grows quadratically.")]
        [Range(4,16)] public int rockResolution = 8;
        [Header("Talus")]
        [Tooltip("Maximum depth of fallen material at the foot in metres. Zero disables deposits and debris.")]
        [Min(0)] public float talusHeight = 2.4f;
        [Tooltip("Density of extra fallen rocks in debris pockets.")]
        [Range(0,1)] public float talusDensity = 0.55f;
        [Tooltip("Typical distance between debris pockets along the cliff, in metres.")]
        [Min(1)] public float talusPocketScale = 9f;
        [Tooltip("Additional horizontal spread per metre of accumulated debris.")]
        [Min(0)] public float talusSpread = 2.7f;
        [Tooltip("Target spacing of candidate rocks in metres, rounded to subdivisions of a terrain cell.")]
        [Min(0.5f)] public float talusSpacing = 1.3f;
        [Header("Test shelf only")]
        public Vector2Int chunk;
        [Min(2f)] public float length = 60f;
    }

    [System.Serializable]
    public class GeologySettings
    {
        [Range(128,512)] public int resolution = 256;
        [Range(15,500)] public float radius = 150;
        [Range(2,150)] public float fullRelief = 24;
        [Range(20,1500)] public float rockScale = 180;
        [Range(0.01f,1)] public float threshold = 0.2f;
        [Range(2,80)] public float interval = 10;
        [Range(2,300)] public float minLength = 30;
        [Range(0,150)] public float separation = 24;
    }
}
