Shader "Hidden/StolenSun/RockFormationPreview"
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Assets/Shaders/Terrain/GeologicalSurface.hlsl"

            float _Mode, _Phase;
            float3 _Sun;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 rock : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Varyings vert(float4 vertex : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.rock = vertex.xyz;
                o.normal = normal;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 color = float3(0.48,0.445,0.4);
                if (_Mode > 1.5) return half4(n*0.5+0.5,1);
                if (_Mode > 0.5)
                {
                    float3 p = i.rock + float3(_Phase,0,0);
                    float3 dx = ddx(i.rock), dy = ddy(i.rock);
                    float relief;
                    color = WeatheredStone(p, n.y, GeologicalPixelSize(dx, dy), 1.0, relief);
                    n = GeologicalNormal(n, dx, dy, relief, 1.0);
                }
                float3 sky = float3(0.33,0.4,0.5)*(0.8 + 0.42*n.y);
                color *= sky + float3(1.08,1.01,0.88)*saturate(dot(n,_Sun));
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
