// ITK Apocalypse - Weathered Triplanar Lit (URP)
// Memetakan tekstur berdasarkan posisi dunia (world-space triplanar), sehingga
// kepadatan retakan/karat konsisten di semua dinding gedung tanpa tergantung UV model.
Shader "ITK/WeatheredTriplanarLit"
{
    Properties
    {
        _BaseMap("Albedo (Triplanar)", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap("Normal Map (Triplanar)", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 1
        _TileSize("World Tile Size (meter)", Float) = 3
        _Smoothness("Smoothness", Range(0, 1)) = 0.12
        _Metallic("Metallic", Range(0, 1)) = 0
        _BlendSharpness("Triplanar Blend Sharpness", Range(1, 16)) = 6
        _VariationStrength("Large Scale Variation", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                float _TileSize;
                half _Smoothness;
                half _Metallic;
                half _BlendSharpness;
                half _VariationStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 geomNormal = normalize(input.normalWS);
                float tile = max(_TileSize, 0.01);

                float2 uvX = input.positionWS.zy / tile;
                float2 uvY = input.positionWS.xz / tile;
                float2 uvZ = input.positionWS.xy / tile;

                half3 weights = pow(abs(geomNormal), _BlendSharpness);
                weights /= max(weights.x + weights.y + weights.z, 1e-4);

                // Albedo triplanar
                half3 albedoX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 albedoY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 albedoZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 albedo = albedoX * weights.x + albedoY * weights.y + albedoZ * weights.z;

                // Variasi skala besar untuk memecah pola berulang
                float largeScale = 0.27;
                half3 varX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX * largeScale + 0.37).rgb;
                half3 varY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY * largeScale + 0.61).rgb;
                half3 varZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ * largeScale + 0.13).rgb;
                half3 variation = varX * weights.x + varY * weights.y + varZ * weights.z;
                half varLum = dot(variation, half3(0.299, 0.587, 0.114));
                albedo *= lerp(1.0, saturate(0.55 + varLum), _VariationStrength);
                albedo *= _BaseColor.rgb;

                // Normal triplanar (whiteout blend)
                half3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                half3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                half3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                tnX = half3(tnX.xy + geomNormal.zy, abs(tnX.z) * geomNormal.x);
                tnY = half3(tnY.xy + geomNormal.xz, abs(tnY.z) * geomNormal.y);
                tnZ = half3(tnZ.xy + geomNormal.xy, abs(tnZ.z) * geomNormal.z);

                float3 normalWS = normalize(
                    tnX.zyx * weights.x +
                    tnY.xzy * weights.y +
                    tnZ.xyz * weights.z);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0, 0, 0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1;
                surfaceData.emission = half3(0, 0, 0);
                surfaceData.alpha = 1;
                surfaceData.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1;
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
    }

    FallBack "Universal Render Pipeline/Lit"
}
