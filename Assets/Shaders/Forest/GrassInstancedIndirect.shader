Shader "Custom/GrassInstancedIndirectLit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _BaseMap ("Albedo", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _AlphaClip ("Alpha Clip", Float) = 1
        [Toggle(_FOREST_BLADES)] _ForestBlades ("Vertex-painted blades", Float) = 0
        [Toggle(_FERN_VEINS)] _FernVeins ("Pixelated fern veins", Float) = 0
        [Toggle(_BUSH_VEINS)] _BushVeins ("Pixelated shrub veins", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        
        _WindDirection ("Wind Direction", Vector) = (1,0,0,0)
        _WindStrength ("Wind Strength", Float) = 0.2
        _WindFrequency ("Wind Frequency", Float) = 1.0
        _WindBendHeight ("Bend Height Influence", Float) = 1.0
    }

    SubShader
    {
        Tags { 
            "RenderPipeline"="UniversalPipeline"
            "RenderType"="TransparentCutout"
            "Queue"="AlphaTest"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _FOREST_BLADES
            #pragma shader_feature_local_fragment _ _FERN_VEINS _BUSH_VEINS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            float4 _BaseMap_ST;
            float4 _BaseColor;
            float _Cutoff;
            float _AlphaClip;

            float4 _WindDirection;
            float _WindStrength;
            float _WindFrequency;
            float _WindBendHeight;
            
            StructuredBuffer<float4x4> _InstanceMatrices;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                uint instanceID   : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                float fogFactor   : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;

                float4x4 instanceMatrix = _InstanceMatrices[input.instanceID];
                #if defined(_FOREST_BLADES)
                    float3 root = instanceMatrix._m03_m13_m23;
                    float dist = distance(root, _WorldSpaceCameraPos);
                    if (dist >= 45)
                    {
                        output = (Varyings)0;
                        output.positionCS = float4(2, 2, 2, 1);
                        return output;
                    }
                    input.positionOS *= 1 - smoothstep(27, 45, dist);
                #endif
                float4 worldPosition = mul(instanceMatrix, float4(input.positionOS, 1.0));
                
                 // wind stage
                float3 windDir = normalize(_WindDirection.xyz);
                
                float heightFactor = saturate(input.positionOS.y * _WindBendHeight);
                float randomOffset = frac(sin(input.instanceID * 12.9898) * 43758.5453);
                float wave = sin(_Time.y * _WindFrequency + randomOffset * 6.28 + worldPosition.x * 0.5 + worldPosition.z * 0.5);
                float bendAmount = wave * _WindStrength * heightFactor;
                // a little gust
                float gust = sin(_Time.y * 0.2) * 0.5 + 0.1;
                bendAmount *= gust;
                
                worldPosition.xyz += windDir * bendAmount;
                //
                
                float3 worldNormal   = normalize(mul((float3x3)instanceMatrix, input.normalOS));

                output.positionWS = worldPosition.xyz;
                output.normalWS   = worldNormal;

                output.positionCS = TransformWorldToHClip(worldPosition.xyz);

                output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                output.color = input.color;
                #if defined(_FOREST_BLADES)
                    // ForestGrass.fbx stores linear vertex colors, even in gamma projects.
                    output.color.rgb *= lerp(0.74, 1.03, randomOffset);
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        output.color.rgb = LinearToSRGB(output.color.rgb);
                    #endif
                #endif

                output.fogFactor = ComputeFogFactor(output.positionCS.z);

                return output;
            }

            #if defined(_FERN_VEINS)
            float FernShade(float2 uv)
            {
                // One dark midrib with stepped diagonal veins. Stems map to (0,0).
                float2 grid = uv * float2(24,11);
                float2 cell = floor(grid);
                float row = abs(cell.y - 5);
                float column = cell.x - row + step(5.5,cell.y);
                float branch = 1 - step(1, frac(column * .2) * 5 + .001);
                float shade = row == 0 ? .48 : (row == 1 ? .24 : .07);
                shade += branch * .20 * step(1,row) * step(row,3);
                shade *= 1 - smoothstep(14,22,cell.x);
                float2 footprint = fwidth(grid);
                float fade = smoothstep(.55,1.8,max(footprint.x,footprint.y));
                return 1 - lerp(shade,.12,fade) * step(.5, cell.x);
            }
            #endif

            #if defined(_BUSH_VEINS)
            float BushShade(float2 uv)
            {
                float2 grid = uv * float2(32,19);
                float2 pixel = floor(grid);
                float row = abs(pixel.y - 9);
                // Offset the secondary veins on opposite sides of the centre fold.
                float rib = pixel.x - floor(row * .85) + step(10,pixel.y);
                float veins = 1 - step(.5,abs(rib - 6 * round(rib/6)));
                float grain = frac(dot(pixel,float2(.38197,.61803)));
                float shade = row == 0 ? .43 : .14*saturate(1-row/6) + veins*.18;
                shade *= (1-smoothstep(4,9,row))*(1-smoothstep(21,31,pixel.x));
                float2 footprint = fwidth(grid);
                float fade = smoothstep(.55,1.65,max(footprint.x,footprint.y));
                return lerp(1-shade+(grain-.5)*.11,.91,fade);
            }
            #endif

            float4 frag(Varyings input) : SV_Target
            {
                #if defined(_FOREST_BLADES)
                // Both sides of a blade transmit light. Bias ambient toward the sky.
                float3 n = normalize(input.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float wrapped = 0.45 + 0.55 * abs(dot(n, sun.direction));
                float3 light = SampleSH(normalize(float3(n.x, 1.5, n.z)))
                             + sun.color * sun.shadowAttenuation * wrapped;
                #if defined(_FERN_VEINS)
                    light *= FernShade(input.uv);
                #elif defined(_BUSH_VEINS)
                    // Negative U wraps around the stem. Only the wood samples bark.
                    float2 dx = ddx(input.uv), dy = ddy(input.uv);
                    float leafShade = BushShade(input.uv);
                    UNITY_BRANCH if (input.uv.x < 0)
                    {
                        float3 bark = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, input.uv, dx, dy).rgb;
                        input.color.rgb = lerp(input.color.rgb, bark, .76);
                    }
                    else light *= leafShade;
                #endif
                return float4(MixFog(input.color.rgb * _BaseColor.rgb * light, input.fogFactor), 1);
                #else
                float4 albedoSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float4 baseColor = albedoSample * _BaseColor;

                if (_AlphaClip > 0.5)
                    clip(baseColor.a - _Cutoff);

                float3 normalWS = normalize(input.normalWS);

                Light mainLight = GetMainLight();

                float NdotL = saturate(dot(normalWS, mainLight.direction));
                float3 diffuse = baseColor.rgb * mainLight.color * NdotL;
                float3 ambient = SampleSH(normalWS) * baseColor.rgb;

                float3 finalColor = diffuse + ambient;

                finalColor = MixFog(finalColor, input.fogFactor);

                return float4(finalColor, baseColor.a);
                #endif
            }
            ENDHLSL
        }
    }
}
