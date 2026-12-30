Shader "Stolen Sun/Forest Wood"
{
    Properties
    {
        _Bark ("Spruce bark", 2D) = "white" {}
        _Wood ("Split heartwood", 2D) = "white" {}
        _EndGrain ("Growth rings", 2D) = "white" {}
        [Toggle(_ROOT_MOSS)] _RootMoss ("Moss on living roots", Float) = 0
        [Toggle(_LIVING_SPRUCE)] _LivingSpruce ("Living spruce", Float) = 0
        [Toggle(_DYING_SPRUCE)] _DyingSpruce ("Use aging colors per branch", Float) = 0
        [MainTexture] _BaseMap ("Branch atlas", 2D) = "white" {}
        _Needles ("Needle tint", Color) = (.56,.68,.61,1)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Cutout", Float) = 0
        _Cutoff ("Alpha cutoff", Range(0,1)) = .5
        [HideInInspector] _BaseColor ("Base color", Color) = (1,1,1,1)
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _ROOT_MOSS
            #pragma shader_feature_local _LIVING_SPRUCE
            #pragma shader_feature_local_fragment _DYING_SPRUCE
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Bark);
            SAMPLER(sampler_Bark);
            #if defined(_LIVING_SPRUCE)
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            half4 _Needles;
            half _Cutoff;
            #endif
            TEXTURE2D(_Wood);
            SAMPLER(sampler_Wood);
            TEXTURE2D(_EndGrain);
            SAMPLER(sampler_EndGrain);

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
                half3 color : COLOR;
                float3 grain : TEXCOORD3;
            };
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.worldPos = TransformObjectToWorld(v.position);
                o.clipPos = TransformWorldToHClip(o.worldPos);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.fog = ComputeFogFactor(o.clipPos.z);
                o.color = v.color.rgb;
                o.grain = float3(v.uv, v.color.a);
                #if defined(_LIVING_SPRUCE)
                    // Pine_tree.FBX packs the trunk above the three sprays and left of the tip.
                    // Classify at vertices: the tapered trunk and tip UV bounds overlap.
                    float lowerEdge = v.uv.x < .12 ? .65 : (v.uv.x < .70 ? .70 : .82);
                    o.grain.z = v.uv.x < .79 && v.uv.y > lowerEdge ? 1 : 0;
                #endif
                #ifdef UNITY_COLORSPACE_GAMMA
                    o.color = LinearToSRGB(o.color);
                #endif
                return o;
            }
            #include "ForestMoss.hlsl"
            half4 frag(Varyings i) : SV_Target
            {
                InputData d = (InputData)0;
                d.positionWS = i.worldPos;
                d.normalWS = normalize(i.normal);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.worldPos);
                d.shadowCoord = TransformWorldToShadowCoord(i.worldPos);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clipPos);
                d.shadowMask = 1;
                SurfaceData wood = (SurfaceData)0;
                #if defined(_LIVING_SPRUCE) || defined(_ROOT_MOSS)
                // The spruce atlas runs up the trunk along U. Taiga bark runs along V.
                half3 bark = SAMPLE_TEXTURE2D(_Bark, sampler_Bark, i.grain.yx * float2(11, 17)).rgb;
                half3 ash = half3(.64, .76, .89) * .91;
                #ifdef UNITY_COLORSPACE_GAMMA
                    ash = LinearToSRGB(ash);
                #endif
                bark *= ash;
                #if defined(_LIVING_SPRUCE)
                    half4 spray = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.grain.xy);
                    clip(spray.a - _Cutoff);
                    // Preserve painted light and shade. Brown twigs stay distinct from green needles.
                    half value = dot(spray.rgb, half3(.25, .65, .10));
                    half green = smoothstep(-.035, .085, (spray.g - spray.r) / max(value, .01));
                    half3 foliage = lerp(value.xxx, spray.rgb, .57) * _Needles.rgb;
                    #if defined(_DYING_SPRUCE)
                        foliage = value * i.color;
                    #endif
                    half3 twig = value * half3(.85, .75, .69);
                    wood.albedo = lerp(lerp(twig, foliage, green), bark, i.grain.z);
                #else
                    wood.albedo = RootMoss(i.worldPos, d.normalWS, bark);
                #endif
                #else
                half3 bark = SAMPLE_TEXTURE2D(_Bark, sampler_Bark, i.grain.xy).rgb;
                // Vertex alpha selects bark, split wood, end grain or botanical details.
                half3 split = SAMPLE_TEXTURE2D(_Wood, sampler_Wood, i.grain.xy).rgb;
                half3 grain = lerp(bark, split, step(0.25, i.grain.z));
                half3 rings = SAMPLE_TEXTURE2D(_EndGrain, sampler_EndGrain, i.grain.xy).rgb;
                grain = lerp(grain, rings, step(0.575, i.grain.z));
                wood.albedo = i.color * lerp(grain, half3(1,1,1), step(0.75, i.grain.z));
                // Moss uses alpha .875, separate from mushrooms, foliage and end grain.
                float pixel = max(fwidth(i.grain.x), fwidth(i.grain.y));
                UNITY_BRANCH if (abs(i.grain.z - .875) < .03)
                    wood.albedo *= ForestMoss(i.grain.xy, pixel);
                #endif
                d.bakedGI = SampleSH(d.normalWS);
                wood.alpha = 1;
                wood.occlusion = 1;
                wood.normalTS = half3(0,0,1);
                wood.smoothness = 0.12h;
                half4 color = UniversalFragmentPBR(d, wood);
                color.rgb = MixFog(color.rgb, i.fog);
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

