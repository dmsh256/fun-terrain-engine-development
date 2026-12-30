Shader "Stolen Sun/Moonstar Halo"
{
    Properties { _Glow ("Night glow", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Glow;
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float intensity:TEXCOORD1; };
            Varyings Vert(float3 center:POSITION, float2 uv:TEXCOORD0, half4 tint:COLOR)
            {
                Varyings o;
                float3 eye = TransformWorldToView(TransformObjectToWorld(center));
                float radius = tint.a * length(TransformObjectToWorldDir(float3(1,0,0),false));
                eye.xy += uv * radius;
                eye.z += radius * .23;
                o.pos = TransformWViewToHClip(eye);
                o.uv = uv;
                o.intensity = _Glow * smoothstep(.15,.65,-eye.z) * saturate(1 + eye.z / 42);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float r = saturate(1-length(i.uv));
                return half4(half3(.16,.88,1) * (r*r*r*.32 + pow(r,12)*.16) * i.intensity,0);
            }
            ENDHLSL
        }
    }
}
