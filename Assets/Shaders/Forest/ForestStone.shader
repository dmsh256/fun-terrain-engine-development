Shader "Stolen Sun/Forest Stone"
{
    Properties
    {
        _MossThreshold ("Moss threshold", Range(0,1)) = 0.405
        _Faceting ("Faceting", Range(0,1)) = 0.65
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
            #include "Assets/Shaders/Terrain/GeologicalSurface.hlsl"
            #include "ForestMoss.hlsl"

            float _MossThreshold;
            float _Faceting;
            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half4 paint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 paint : TEXCOORD2;
                half fog : TEXCOORD3;
            };
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.worldPos = TransformObjectToWorld(v.position);
                o.clipPos = TransformWorldToHClip(o.worldPos);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.paint = v.paint;
                o.fog = ComputeFogFactor(o.clipPos.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 dx = ddx(i.worldPos), dy = ddy(i.worldPos);
                float pixel = GeologicalPixelSize(dx, dy);
                // Blend only the lighting normals. Sky exposure and moss stay continuous.
                float3 smoothNormal = normalize(i.normal);
                float3 face = cross(dx, dy);
                face *= rsqrt(max(dot(face, face), 1e-30));
                if (dot(face, smoothNormal) < 0) face = -face;
                half grain = GeologicalNoise(i.worldPos * 8, pixel * 8);
                half damp = i.paint.a + (grain - 0.5h) * 0.14h;
                half edge = max(0.012h, fwidth(damp) * 0.5h);
                half moss = smoothstep(_MossThreshold - edge, _MossThreshold + edge, damp);
                // Vertex channels: visible sky, height on this stone, upward slope, moss.
                half sky = i.paint.r;
                half contact = smoothstep(0.28h, 0.62h, i.paint.g);
                half tone = saturate(0.72h * sky + 0.20h * contact + 0.08h * i.paint.b);
                half3 slate = lerp(half3(0.17,0.185,0.215), half3(0.395,0.405,0.415), tone);
                slate += (grain - 0.5h) * 0.035h;
                #ifndef UNITY_COLORSPACE_GAMMA
                    slate = SRGBToLinear(slate);
                #endif
                half3 albedo = slate;
                UNITY_BRANCH if (moss > 0)
                {
                    half3 olive = lerp(half3(.054,.071,.022), half3(.164,.178,.046),
                                       saturate(tone * .65 + grain * .35));
                    #ifdef UNITY_COLORSPACE_GAMMA
                        olive = LinearToSRGB(olive);
                    #endif
                    // Blend projections so detail wraps around steep boulder faces.
                    float3 w = smoothNormal * smoothNormal;
                    w *= w;
                    w /= dot(w, float3(1,1,1));
                    half3 detail = .88h;
                    UNITY_BRANCH if (pixel < 1.0 / 19)
                        detail = w.x * ForestMoss(i.worldPos.zy, pixel)
                               + w.y * ForestMoss(i.worldPos.xz, pixel)
                               + w.z * ForestMoss(i.worldPos.xy, pixel);
                    albedo = lerp(slate, olive * detail, moss);
                }
                InputData data = (InputData)0;
                data.positionWS = i.worldPos;
                data.normalWS = normalize(lerp(smoothNormal, face, _Faceting));
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.worldPos);
                data.shadowCoord = TransformWorldToShadowCoord(i.worldPos);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clipPos);
                data.bakedGI = SampleSH(data.normalWS);
                data.shadowMask = 1;
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.alpha = 1;
                surface.occlusion = lerp(0.52h, 1.0h, sky) * lerp(0.72h, 1.0h, contact);
                surface.normalTS = half3(0,0,1);
                surface.smoothness = lerp(0.19h, 0.05h, moss);
                half4 color = UniversalFragmentPBR(data, surface);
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
