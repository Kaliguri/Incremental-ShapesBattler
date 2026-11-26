// Плоская фигура в духе We March as One: чистый цвет, мягкий перелив света по граням и тени, которые
// тонируют поверхность, а не гасят её в чёрный. Поддерживает GPU-инстансинг (Graphics.RenderMeshInstanced):
// у экземпляра свой оттенок _InstanceColor поверх цвета материала. Без инстансинга (пол арены) оттенок
// берётся из материала, где он по умолчанию белый.
//
// Деформация фигуры без Animator'ов (ГД-решение 2026-11-26/2): _Deform экземпляра — x присед (сжатие и раздув),
// y бросок (вытяжка вверх), z наклон шага, w пружинка шага. Сетка — куб 1×1×1 с центром в начале: низ стоит на
// месте, сдвигается верх. Та же функция во всех проходах, иначе тень и глубина разошлись бы с фигурой. Нули —
// фигура как есть. Формулу верха повторяет метка верха в CrowdRenderer.
//
// Альфа _InstanceColor ниже единицы — фигура в тенях (ГД-решение 2026-11-26/4): тело почти прозрачное (решётка
// дизеринга, без сортировки прозрачного), контур светится по краю силуэта, тени и глубины нет.
Shader "ShapesBattler/FlatShape"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.86, 0.22, 0.2, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.56, 0.52, 0.64, 1)
        _Wrap ("Light Wrap", Range(0, 1)) = 0.45
        [HideInInspector] _InstanceColor ("Instance Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _Deform ("Instance Deform", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadowTint;
            half _Wrap;
        CBUFFER_END

        UNITY_INSTANCING_BUFFER_START(PerInstance)
            UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Deform)
        UNITY_INSTANCING_BUFFER_END(PerInstance)

        float3 DeformObject(float3 p)
        {
            float4 d = UNITY_ACCESS_INSTANCED_PROP(PerInstance, _Deform);
            float h = p.y + 0.5;
            float stretchY = (1.0 - 0.4 * d.x) * (1.0 + 0.35 * d.y) * (1.0 - 0.06 * d.w);
            float widen = (1.0 + 0.25 * d.x) * (1.0 - 0.15 * d.y * h);
            return float3(p.x * widen, h * stretchY - 0.5, p.z * widen + d.z * 0.1 * h);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs position = GetVertexPositionInputs(DeformObject(input.positionOS.xyz));
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 tint = UNITY_ACCESS_INSTANCED_PROP(PerInstance, _InstanceColor);
                half3 albedo = _BaseColor.rgb * tint.rgb;
                if (tint.a < 0.999h)
                {
                    // Тени: грани под скользящим углом — контур — светятся, лицевые гаснут в редкую решётку.
                    half3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                    half rim = 1.0h - saturate(abs(dot(normalize(input.normalWS), view)));
                    half2 cell = floor(input.positionCS.xy) % 4.0;
                    half dither = (cell.x * 4.0h + cell.y + 0.5h) / 16.0h;
                    clip(max(tint.a, rim * rim) - dither);
                    return half4(lerp(albedo, half3(1.0h, 1.0h, 1.0h), 0.5h) * (0.6h + rim), 1.0h);
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 normal = normalize(input.normalWS);

                // Обёрнутый Ламберт: теневая сторона фигуры не проваливается в ноль, грани читаются ступенями.
                half facing = saturate((dot(normal, light.direction) + _Wrap) / (1.0h + _Wrap));
                half lit = facing * light.shadowAttenuation;

                half3 lighting = lerp(_ShadowTint.rgb, light.color, lit);
                return half4(albedo * lighting, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // Фигура в тенях тени не отбрасывает: вершины уходят за клип.
                if (UNITY_ACCESS_INSTANCED_PROP(PerInstance, _InstanceColor).a < 0.999) return float4(0, 0, -2, 1);

                float3 positionWS = TransformObjectToWorld(DeformObject(input.positionOS.xyz));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            half4 ShadowFrag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 DepthVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                if (UNITY_ACCESS_INSTANCED_PROP(PerInstance, _InstanceColor).a < 0.999) return float4(0, 0, -2, 1);
                return TransformObjectToHClip(DeformObject(input.positionOS.xyz));
            }

            half DepthFrag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
