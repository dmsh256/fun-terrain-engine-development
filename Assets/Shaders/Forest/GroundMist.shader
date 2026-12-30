Shader "Stolen Sun/Ground Mist"
{
    Properties { _Density ("Mist density", Range(0,2)) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "ForestMoss.hlsl"
            float _ForestDarkness;
            float _Density;
            struct Varyings { float4 pos:SV_POSITION; float3 world:TEXCOORD0; };
            Varyings Vert(float3 p:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(p);
                o.pos=TransformWorldToHClip(o.world);
                if (distance(TransformObjectToWorld(float3(0,0,0)),_WorldSpaceCameraPos)>88)
                    o.pos=float4(2,2,2,1);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                // Intersect the camera ray with an ellipsoid inside the cube. Clip the
                // interval to opaque depth so mist wraps around trunks and the player.
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float3 start=TransformWorldToObject(_WorldSpaceCameraPos)*2;
                float3 dir=TransformWorldToObjectDir(ray,false)*2;
                float a=dot(dir,dir);
                float mid=-dot(start,dir)/a;
                float3 nearest=start+dir*mid;
                float chord=1-dot(nearest,nearest);
                clip(chord);
                float span=sqrt(max(0,chord)/a);
                float depth=SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos));
                float scene=LinearEyeDepth(depth,_ZBufferParams)/max(.001,-TransformWorldToViewDir(ray).z);
                float lo=max(0,mid-span), hi=min(scene,mid+span);
                clip(hi-lo);
                float t=(lo+hi)*.5;
                float3 p=_WorldSpaceCameraPos+ray*t;
                float2 wind=float2(.095,.034)*_Time.y;
                float2 uv=p.xz-wind;
                float billow=MossNoise(uv*.23);
                float wisp=MossNoise(uv*.61+wind*.24+billow);
                float shape=chord-a*(t-mid)*(t-mid);
                float density=shape*lerp(.35,1.38,smoothstep(.18,.78,.68*billow+.32*wisp));
                float alpha=(1-exp2(-density*(hi-lo)*_Density*lerp(.125,.21,_ForestDarkness)))
                    *(1-smoothstep(36,70,t))*.72;
                half3 color=lerp(half3(.54,.64,.67),half3(.19,.29,.39),_ForestDarkness);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color=SRGBToLinear(color);
                #endif
                return half4(color,alpha);
            }
            ENDHLSL
        }
    }
}
