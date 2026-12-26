Shader "Custom/URP/BiomeTerrain"
{
    Properties
    {
        _BiomeAlbedoArray ("Biome Albedo Array", 2DArray) = "" {}
        _SplatMap0 ("Splat Map 0", 2D) = "white" {}
        _SplatMap1 ("Splat Map 1", 2D) = "white" {}
        _TextureScale ("Texture Scale (world)", Float) = 1
        _MossByBiome ("Moss (Water, Swamp, Light Forest, Forest)", Vector) = (0, 1, 0.45, 0.75)
        _MountainMoss ("Mountain Moss", Range(0, 1)) = 0
        [HideInInspector] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "RenderType"="Opaque"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
            #include "GeologicalSurface.hlsl"

            TEXTURE2D_ARRAY(_BiomeAlbedoArray);
            SAMPLER(sampler_BiomeAlbedoArray);

            TEXTURE2D(_SplatMap0);
            SAMPLER(sampler_SplatMap0);

            TEXTURE2D(_SplatMap1);
            SAMPLER(sampler_SplatMap1);

            float _TextureScale;
            float4 _MossByBiome;
            float _MountainMoss;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 biomeAndWall : TEXCOORD1;
                float2 cliffWeights : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos    : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                float fogCoord     : TEXCOORD4;
                float wall         : TEXCOORD5;
                float2 cliffWeights : TEXCOORD6;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;

                float3 worldPos = TransformObjectToWorld(v.positionOS);

                o.positionHCS = TransformWorldToHClip(worldPos);
                o.worldPos = worldPos;
                o.worldNormal = TransformObjectToWorldNormal(v.normalOS);
                o.fogCoord = ComputeFogFactor(o.positionHCS.z);
                o.uv = v.uv;
                o.wall = v.biomeAndWall.y;
                o.cliffWeights = v.cliffWeights;

                return o;
            }

            float groundHash(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(0.1031,0.1030,0.0973));
                p += dot(p,p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float groundNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = smoothstep(0.0,1.0,frac(p));
                return lerp(lerp(groundHash(cell),groundHash(cell+float2(1,0)),f.x),
                            lerp(groundHash(cell+float2(0,1)),groundHash(cell+1),f.x),f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float4 weights0 = SAMPLE_TEXTURE2D_LOD(_SplatMap0, sampler_SplatMap0, i.uv, 0);
                float4 weights1 = SAMPLE_TEXTURE2D_LOD(_SplatMap1, sampler_SplatMap1, i.uv, 0);

                float3 n = normalize(i.worldNormal);
                GeologicalSurface geology = GetGeologicalSurface(i.worldPos, n, _TextureScale);
                float upness = saturate(dot(n, float3(0,1,0)));
                float slope = 1.0 - upness;

                float soilWeight = smoothstep(0.1, 0.3, slope);
                float rockWeight = smoothstep(0.15, 0.35, slope);
                // Broken soil at the lip and a wider apron of stone at the foot.
                float rim = i.cliffWeights.x, foot = i.cliffWeights.y;
                if (rim + foot > 0)
                {
                    float noise = 0.7 * groundNoise(i.worldPos.xz * 0.65)
                                + 0.3 * groundNoise(i.worldPos.xz * 3.7);
                    float exposure = saturate((rim + foot) * (0.55 + noise));
                    soilWeight = max(soilWeight, smoothstep(0.08,0.74,exposure));
                    rockWeight = max(rockWeight, smoothstep(0.36,0.93,exposure + 0.18*foot));
                }
                // Both the supporting cliff and embedded pillars expose bedrock.
                // The mesh tag determines coverage only, never the rock appearance.
                if (i.wall > 0.5) rockWeight = 1;
                float soil = (1 - rockWeight) * soilWeight;
                float stone = rockWeight * (1 - geology.cover);
                float grass = saturate(1 - soil - stone);

                // Match WorldSettings biome order and normalize across both splat maps.
                float total = max(dot(weights0, float4(1,1,1,1)) + weights1.r, 1e-5);
                float mossSuitability = saturate((dot(weights0, _MossByBiome) + weights1.r * _MountainMoss) / total);

                // One continuous volume across chunks, independent of biome count.
                float pixelSize = GeologicalPixelSize(geology.dx, geology.dy);
                half3 weathering = 0;
                float relief = 0;
                [branch] if (stone > 0)
                {
                    weathering = WeatheredStone(geology.position, n.y, pixelSize, mossSuitability, relief);
                    #ifndef UNITY_COLORSPACE_GAMMA
                        weathering = SRGBToLinear(weathering);
                    #endif
                }

                float biomeWeights[5];

                biomeWeights[0] = weights0.r;
                biomeWeights[1] = weights0.g;
                biomeWeights[2] = weights0.b;
                biomeWeights[3] = weights0.a;
                biomeWeights[4] = weights1.r;

                [unroll]
                for (int normIndex = 0; normIndex < 5; normIndex++)
                    biomeWeights[normIndex] /= total;
                                
                half3 biomeColor = 0;
                [unroll]
                for (int b = 0; b < 5; b++)
                {
                    float weight = biomeWeights[b];
                    if (weight <= 1e-4) continue;

                    int baseIndex = b * 3;
                    half3 localColor = 0;
                    if (soil > 0)
                        localColor += soil * SAMPLE_TEXTURE2D_ARRAY_GRAD(_BiomeAlbedoArray, sampler_BiomeAlbedoArray,
                            geology.position.xz, baseIndex, geology.dx.xz, geology.dy.xz).rgb;
                    if (grass > 0)
                        localColor += grass * SAMPLE_TEXTURE2D_ARRAY_GRAD(_BiomeAlbedoArray, sampler_BiomeAlbedoArray,
                            geology.position.xz, baseIndex + 1, geology.dx.xz, geology.dy.xz).rgb;
                    if (stone > 0)
                    {
                        half3 detail = SampleGeologicalRock(
                            TEXTURE2D_ARRAY_ARGS(_BiomeAlbedoArray, sampler_BiomeAlbedoArray), baseIndex + 2, geology);
                        localColor += stone * lerp(weathering, detail, 0.18h);
                    }
                    biomeColor += localColor * weight;
                }
                
                InputData inputData = (InputData)0;
                inputData.positionWS = i.worldPos;
                inputData.normalWS = GeologicalNormal(n, geology.dx, geology.dy, relief, stone);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.worldPos);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionHCS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.worldPos);
                inputData.fogCoord = 0;
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.shadowMask = 1;

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = biomeColor.rgb;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.smoothness = 0.2;
                surfaceData.normalTS = float3(0,0,1);
                surfaceData.occlusion = 1.0;
                surfaceData.emission = 0.0;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, i.fogCoord);

                return color;
            }
            ENDHLSL
        }

        // Opaque terrain has no vertex displacement or cutouts. Use the mesh
        // normals for SSAO so fine mineral relief does not create contact halos.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
