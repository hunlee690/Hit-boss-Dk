Shader "Hit Boss/Clean Blue Sky"
{
    Properties
    {
        _ZenithColor ("Upper Sky", Color) = (0.15, 0.43, 0.81, 1)
        _HorizonColor ("Horizon", Color) = (0.58, 0.76, 0.94, 1)
        _LowerColor ("Below Horizon", Color) = (0.55, 0.69, 0.85, 1)
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _LowerColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float elevation = normalize(input.direction).y;
                half3 atHorizon = lerp(_LowerColor.rgb, _HorizonColor.rgb, smoothstep(-0.45, 0.0, elevation));
                half3 sky = lerp(atHorizon, _ZenithColor.rgb, smoothstep(0.0, 0.85, elevation));
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
