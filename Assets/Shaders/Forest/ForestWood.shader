Shader "Stolen Sun/Forest Wood"
{
    Properties
    {
        _Bark ("Spruce bark", 2D) = "white" {}
        _Wood ("Split heartwood", 2D) = "white" {}
        _EndGrain ("Growth rings", 2D) = "white" {}
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Bark);
            SAMPLER(sampler_Bark);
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
                d.bakedGI = SampleSH(d.normalWS);
                d.shadowMask = 1;
                SurfaceData wood = (SurfaceData)0;
                // Vertex alpha selects bark, split wood, end grain or botanical details.
                half3 bark = SAMPLE_TEXTURE2D(_Bark, sampler_Bark, i.grain.xy).rgb;
                half3 split = SAMPLE_TEXTURE2D(_Wood, sampler_Wood, i.grain.xy).rgb;
                half3 grain = lerp(bark, split, step(0.25, i.grain.z));
                half3 rings = SAMPLE_TEXTURE2D(_EndGrain, sampler_EndGrain, i.grain.xy).rgb;
                grain = lerp(grain, rings, step(0.575, i.grain.z));
                wood.albedo = i.color * lerp(grain, half3(1,1,1), step(0.75, i.grain.z));
                // Moss uses alpha .875, separate from mushrooms, foliage and end grain.
                float pixel = max(fwidth(i.grain.x), fwidth(i.grain.y));
                UNITY_BRANCH if (abs(i.grain.z - .875) < .03)
                    wood.albedo *= ForestMoss(i.grain.xy, pixel);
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

