using Generators.HeightMap.HeightMapModifiers.StructuralModifiers;
using Settings;
using WorldGeneration.WorldStructuralModifiers.LakeConnectionsModifier;
using WorldGeneration.WorldStructuralModifiers.MountainModifier;

namespace WorldGeneration.WorldStructuralModifiers
{
    public class WorldStructureGenerator
    {
        public WorldStructure Generate(WorldSettings worldSettings, HeightMapSettings heightMapSettings, MeshSettings meshSettings,
            int resolution, bool planCliffs = true)
        {
            WorldStructure worldStructure = new ();

            LakeStructuralModifierContext lakeStructuralModifierContext = null;
            
            if (worldSettings.canyonSettings.canyonsBetweenLakesEnabled)
            {
                LakeConnectionGenerator lakeConnectionGenerator = new(worldSettings, heightMapSettings, meshSettings);
                lakeStructuralModifierContext = lakeConnectionGenerator.GenerateContext(resolution);
    
                foreach (LakeConnectionGenerator.CanyonPath canyonPath in lakeStructuralModifierContext.canyonPaths)
                {
                    IStructuralHeightModifier canyonHeightModifier = new CanyonHeightModifier(
                        canyonPath, 
                        waterLevel: worldSettings.waterLevel
                    );
                    
                    worldStructure.structuralModifiers.Add(canyonHeightModifier);
                }
            }

            if (worldSettings.mountainSettings.mountainsEnabled)
            {
                MountainGenerator mountainGenerator = new(worldSettings, heightMapSettings, meshSettings);
                MountainStructuralContext mountainContext = mountainGenerator.GenerateContext(resolution, lakeStructuralModifierContext);
                
                foreach (MountainGenerator.PeakCluster cluster in mountainContext.clusters)
                {
                    worldStructure.structuralModifiers.Add(
                        new MountainHeightModifier(
                            cluster,
                            worldSettings.mountainSettings.mountainPeakRadius,
                            worldSettings.mountainSettings.mountainRidgeWidth,
                            worldSettings.mountainSettings.amplificationStrength
                        )
                    );
                }
            }

            var settings = worldSettings.cliffSettings;
            if (planCliffs && settings?.enabled == true && !settings.useTestShelf)
                worldStructure.cliffs = Geology.CliffPlan.Build(worldStructure, worldSettings, heightMapSettings, meshSettings);
            return worldStructure;
        }
    }
}
