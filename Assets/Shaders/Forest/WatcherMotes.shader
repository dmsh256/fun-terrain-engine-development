Shader "Stolen Sun/Watcher Motes"
{
    Properties
    {
        _Tint ("Glow", Color) = (1,.68,.21,1)
        _Radius ("Halo radius in metres", Range(.05,.4)) = .19
    }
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
            float _ForestDarkness;
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Radius;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float glow : TEXCOORD1;
            };
            Varyings Vert(float3 anchor : POSITION, float2 corner : TEXCOORD0, float2 seed : TEXCOORD1)
            {
                Varyings o = (Varyings)0;
                float night = smoothstep(.5,1.,_ForestDarkness);
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                float distance = length(origin - _WorldSpaceCameraPos);
                if (night <= 0 || distance > 43)
                {
                    o.pos = float4(2,2,2,1);
                    return o;
                }
                // Different rhythms per tree and particle, with no looping trajectory reset.
                float phase = seed.x + dot(origin.xz,float2(.71,.37));
                float t = _Time.y * lerp(.4,.86,seed.y) + phase;
                float3 drift = float3(.36*sin(t)+.13*sin(2.37*t),
                                      .43*sin(.78*t+phase)+.09*cos(t*1.83),
                                      .31*cos(.92*t)+.16*sin(1.74*t));
                float3 eye = TransformWorldToView(TransformObjectToWorld(anchor + drift));
                float pulse = smoothstep(-.88,.77,sin(1.53*t+phase) + .22*cos(3.6*t));
                o.glow = night * (.08 + .92*pulse) * smoothstep(.25,1.1,-eye.z)
                       * (1 - smoothstep(14.,43.,distance));
                eye.xy += corner * _Radius * lerp(.68,1.16,seed.y);
                o.pos = TransformWViewToHClip(eye);
                o.uv = corner;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = length(i.uv);
                float edge = max(.015,.48*fwidth(r));
                float core = 1 - smoothstep(.075-edge,.075+edge,r);
                float halo = saturate(1-r);
                half3 light = lerp(_Tint.rgb,half3(1,1,.72),.68)*core*1.7
                            + _Tint.rgb * (halo*halo*halo*.55 + exp2(-12*r)*.55);
                return half4(light*i.glow,0);
            }
            ENDHLSL
        }
    }
}
