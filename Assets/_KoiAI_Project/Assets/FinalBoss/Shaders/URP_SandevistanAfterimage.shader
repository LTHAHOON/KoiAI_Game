Shader "KoiAI/URP/SandevistanAfterimage"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        [HDR] _BaseColor ("Base Color", Color) = (0.10, 0.78, 1.0, 0.58)
        [HDR] _RimColor ("Rim Color", Color) = (0.82, 0.22, 1.0, 1.0)
        _TextureBlend ("Texture Blend", Range(0.0, 1.0)) = 0.76
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.6
        _RimIntensity ("Rim Intensity", Range(0.0, 8.0)) = 2.1
        _CoreOpacity ("Core Opacity", Range(0.0, 1.0)) = 0.62
        _ScanlineDensity ("Scanline Density", Range(0.0, 80.0)) = 32.0
        _ScanlineStrength ("Scanline Strength", Range(0.0, 1.0)) = 0.16
        _Alpha ("Alpha", Range(0.0, 1.0)) = 1.0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _RimColor;
                half _TextureBlend;
                half _FresnelPower;
                half _RimIntensity;
                half _CoreOpacity;
                half _ScanlineDensity;
                half _ScanlineStrength;
                half _Alpha;
                half _Cull;
            CBUFFER_END

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half3 normalWS = normalize(IN.normalWS);
                half3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                half fresnel = pow(1.0h - ndotv, _FresnelPower);

                half scan = 0.5h + 0.5h * sin(IN.positionWS.y * _ScanlineDensity - _Time.y * 18.0h);
                half scanMask = lerp(1.0h, 0.78h + 0.22h * scan, _ScanlineStrength);

                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 ghostTint = lerp(half3(1.0h, 1.0h, 1.0h), _BaseColor.rgb * 1.35h, 0.45h);
                half3 shadedAlbedo = baseTex.rgb * ghostTint * (0.68h + 0.32h * ndotv);
                half3 coreRgb = lerp(_BaseColor.rgb, shadedAlbedo, _TextureBlend) * scanMask;
                half3 rimRgb = _RimColor.rgb * (_RimIntensity * fresnel);
                half3 finalRgb = coreRgb + rimRgb;

                half opacity = saturate(_CoreOpacity * max(_BaseColor.a, 0.72h) + fresnel * _RimColor.a * 0.72h);
                half finalAlpha = saturate(opacity * _Alpha * scanMask);

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
