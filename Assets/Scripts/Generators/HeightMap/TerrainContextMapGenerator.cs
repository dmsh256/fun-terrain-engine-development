using System.Collections.Generic;
using Generators.BiomeMap;
using Settings;
using Settings.Biome;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.WorldStructuralModifiers;

namespace Generators.HeightMap
{
    /**
     * Sampling chain: structural height map -> structural map modifiers -> biomes (because they are height dependent)
     *     -> biome shaping -> terrain modifiers (low res) -> erosion (in the future)
     *
     * Introduce interfaces if you want to make structuralHeightMapGenerator & heightMapProcessor interchangeable.
     *
     * Low res sampling usually don't require worldStructure, it is supposed to make the worldStructure
     */
    public class TerrainContextMapGenerator
    {
        private readonly IBiomeMapGenerator biomeGenerator;
        private readonly StructuralHeightMapGenerator structuralHeightMapGenerator = new();
        private readonly HeightMapProcessor heightMapProcessor = new();
        private readonly WorldSettings worldSettings;
        private readonly MeshSettings meshSettings;
        private List<IStructuralHeightModifier> structuralHeightModifiersList;
        private List<IHeightMapModifier> heightModifiersList;
        
        public TerrainContextMapGenerator(WorldSettings worldSettings, MeshSettings meshSettings)
        {
            this.worldSettings = worldSettings;
            this.meshSettings = meshSettings;
            
            biomeGenerator = BiomeGeneratorFactory.GetBiomeMapGenerator(worldSettings);
        }

        public void SetStructuralModifiers(List<IStructuralHeightModifier> structuralHeightModifiers)
        {
            structuralHeightModifiersList = structuralHeightModifiers;
        }

        public void SetHeightModifiers(List<IHeightMapModifier> heightModifiers)
        {
            heightModifiersList = heightModifiers;
        }
        
        public TerrainContextMap GenerateTerrainContextMap(int width, int length, HeightMapSettings heightMapSettings, Vector2 sampleCentre, float sampleStep = 1f)
        {
            float[,] structuralHeight = 
                structuralHeightMapGenerator.GenerateStructuralHeightMap(width, 
                    length, heightMapSettings, sampleCentre, 
                    structuralHeightModifiersList, sampleStep, worldSettings.worldStructureScale);

            BiomeDensityMap biomeDensityMap =
                biomeGenerator.GenerateBiomeMap(width, length, structuralHeight, sampleCentre, worldSettings, 
                    sampleStep);
            
            heightMapProcessor.SetHeightModifiers(heightModifiersList);

            TerrainContextMap terrainContextMap 
                = heightMapProcessor.ProcessHeight(structuralHeight, heightMapSettings, 
                    sampleCentre, sampleStep, biomeDensityMap, worldSettings.biomes);
            
            return terrainContextMap;
        }
    }
}
