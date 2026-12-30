Shader "Stolen Sun/Moonstar"
{
    Properties { _Glow ("Night glow", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float _Glow;
            struct Varyings { float4 pos:SV_POSITION; half3 color:COLOR; float fog:TEXCOORD0; };
            Varyings Vert(float3 p:POSITION, float3 n:NORMAL, half4 pigment:COLOR)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(p);
                o.fog = ComputeFogFactor(o.pos.z);
                half3 normal = TransformObjectToWorldNormal(n);
                Light sun = GetMainLight();
                half3 lit = SampleSH(normal) + sun.color * (.18 + .65 * abs(dot(sun.direction,normal)));
                half3 tint = pigment.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint = SRGBToLinear(tint);
                #endif
                o.color = tint * (lit + pigment.a * _Glow * .89);
                return o;
            }
            half4 Frag(Varyings i):SV_Target { return half4(MixFog(i.color,i.fog),1); }
            ENDHLSL
        }
    }
}
