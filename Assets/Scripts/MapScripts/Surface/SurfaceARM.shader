Shader "Custom/SurfaceARM"
{
    // Lit PBR surface that reads Poly Haven style packed maps directly:
    //   _ARMMap   R ambient occlusion, G roughness, B metallic
    //   _AlphaMap separate opacity mask (optional, otherwise _BaseMap alpha)
    // Used for bark, leaves, rocks, props and procedural buildings. Supports GPU instancing,
    // alpha cut-out, double-sided foliage with back-face normals and translucency, and wind.
    // Vertex colour RGB multiplies albedo (tint and occlusion baked by procedural trees);
    // vertex colour A is the wind weight when _WindSource is 1.
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Colour", Color) = (1, 1, 1, 1)
        [Normal] _NormalMap ("Normal Map (OpenGL)", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1
        _ARMMap ("AO Roughness Metallic", 2D) = "white" {}
        [Toggle(_ARMMAP)] _UseARM ("Use ARM Map", Float) = 0
        _Roughness ("Roughness (no ARM map)", Range(0, 1)) = 0.8
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        _AlphaMap ("Alpha Map", 2D) = "white" {}
        [Toggle(_ALPHAMAP)] _UseAlphaMap ("Use Alpha Map", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _Translucency ("Translucency", Range(0, 1)) = 0
        _VertexColourStrength ("Vertex Colour Strength", Range(0, 1)) = 1
        [Toggle(_WIND)] _Wind ("Wind", Float) = 0
        [Enum(Height,0,VertexAlpha,1)] _WindSource ("Wind Weight Source", Float) = 1
        _WindHeight ("Wind Full Height (m)", Float) = 2
        _WindAmount ("Wind Amount", Range(0, 2)) = 1
        _Grime ("Weathering (world-space dirt and streaks)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #pragma shader_feature_local _ARMMAP
        #pragma shader_feature_local _ALPHAMAP
        #pragma shader_feature_local _ALPHATEST_ON
        #pragma shader_feature_local _WIND

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float _NormalStrength;
            float _Roughness;
            float _OcclusionStrength;
            float _Cutoff;
            float _Translucency;
            float _VertexColourStrength;
            float _WindSource;
            float _WindHeight;
            float _WindAmount;
            float _Grime;
        CBUFFER_END

        // Set once per match by ClimateAtmosphere: x strength, y speed.
        float4 _ClimateWind;

        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);
        TEXTURE2D(_ARMMap);     SAMPLER(sampler_ARMMap);
        TEXTURE2D(_AlphaMap);   SAMPLER(sampler_AlphaMap);

        float3 ApplyWind(float3 positionOS, float4 colour)
        {
        #if defined(_WIND)
            float3 rootWS = TransformObjectToWorld(float3(0, 0, 0));
            float weight = _WindSource > 0.5 ? colour.a : saturate(positionOS.y / max(_WindHeight, 0.01));
            float strength = (_ClimateWind.x > 0 ? _ClimateWind.x : 0.5) * _WindAmount;
            float speed = _ClimateWind.y > 0 ? _ClimateWind.y : 1.2;
            float t = _Time.y * speed;
            float phase = rootWS.x * 0.13 + rootWS.z * 0.17;
            float sway = sin(t + phase) * 0.6 + sin(t * 2.3 + phase * 1.7) * 0.25;
            float flutter = sin(t * 7.0 + dot(positionOS, float3(3.1, 2.3, 4.7))) * 0.08;
            float3 offset = float3(sway, 0, sway * 0.6) * 0.18 + float3(flutter, flutter * 0.5, -flutter);
            positionOS += offset * weight * weight * strength;
        #endif
            return positionOS;
        }

        float GrimeHash(float2 p)
        {
            p = frac(p * float2(127.1, 311.7));
            p += dot(p, p + 19.19);
            return frac(p.x * p.y);
        }

        float GrimeNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(GrimeHash(i), GrimeHash(i + float2(1, 0)), u.x),
                        lerp(GrimeHash(i + float2(0, 1)), GrimeHash(i + float2(1, 1)), u.x), u.y);
        }

        // How dirty a point on a building is (0..1): rain streaks running down walls, blotches, a splash zone near the
        // ground and dirt collecting on upward faces. World-space, so it never repeats with the texture tiling.
        float Weathering(float3 positionWS, float3 normalWS, float pivotY)
        {
            float above = positionWS.y - pivotY;
            float2 wallDir = normalize(float2(-normalWS.z, normalWS.x) + 1e-5);
            float along = dot(positionWS.xz, wallDir);
            float streaks = GrimeNoise(float2(along * 1.4, positionWS.y * 0.11)) * 0.7 + GrimeNoise(float2(along * 4.1, positionWS.y * 0.35)) * 0.3;
            float blotch = GrimeNoise(positionWS.xz * 0.19 + positionWS.y * 0.23) * 0.6 + GrimeNoise(positionWS.xz * 0.83 + positionWS.y * 0.71) * 0.4;
            float vertical = 1.0 - abs(normalWS.y);
            float ground = 1.0 - saturate(above / 1.3);
            float dirt = smoothstep(0.5, 0.85, streaks) * 0.75 * vertical
                       + smoothstep(0.45, 0.9, blotch) * 0.55
                       + ground * ground * 0.6 * vertical
                       + saturate(normalWS.y) * 0.3 * blotch;
            return saturate(dirt) * _Grime;
        }

        float SampleAlpha(float2 uv)
        {
        #if defined(_ALPHAMAP)
            return SAMPLE_TEXTURE2D(_AlphaMap, sampler_AlphaMap, uv).r;
        #else
            return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float4 colour     : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float4 colour     : TEXCOORD4;
                float  fogCoord   : TEXCOORD5;
                float  pivotY     : TEXCOORD6;
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                float3 positionOS = ApplyWind(IN.positionOS.xyz, IN.colour);
                VertexPositionInputs pos = GetVertexPositionInputs(positionOS);
                VertexNormalInputs nrm = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = nrm.normalWS;
                OUT.tangentWS = float4(nrm.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.colour = IN.colour;
                OUT.fogCoord = ComputeFogFactor(pos.positionCS.z);
                OUT.pivotY = TransformObjectToWorld(float3(0, 0, 0)).y;
                return OUT;
            }

            half4 frag(Varyings IN, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                float4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
            #if defined(_ALPHATEST_ON)
                clip(SampleAlpha(IN.uv) - _Cutoff);
            #endif

                float3 albedo = baseSample.rgb * _BaseColor.rgb * lerp(1.0, IN.colour.rgb, _VertexColourStrength);

                float occlusion = 1;
                float roughness = _Roughness;
                float metallic = 0;
            #if defined(_ARMMAP)
                float3 arm = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, IN.uv).rgb;
                occlusion = lerp(1.0, arm.r, _OcclusionStrength);
                roughness = arm.g;
                metallic = arm.b;
            #endif

                float3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv), _NormalStrength);
                float sign = frontFace ? 1.0 : -1.0;
                float3 normalWS = normalize(IN.normalWS) * sign;
                float3 tangentWS = normalize(IN.tangentWS.xyz);
                float3 bitangentWS = cross(normalWS, tangentWS) * IN.tangentWS.w * sign;
                normalWS = normalize(TransformTangentToWorld(normalTS, float3x3(tangentWS, bitangentWS, normalWS)));

                [branch]
                if (_Grime > 0)
                {
                    float dirt = Weathering(IN.positionWS, normalize(IN.normalWS) * sign, IN.pivotY);
                    albedo = lerp(albedo, albedo * float3(0.5, 0.46, 0.4), dirt);
                    roughness = saturate(roughness + dirt * 0.2);
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogCoord;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.smoothness = 1.0 - roughness;
                surfaceData.occlusion = occlusion;
                surfaceData.alpha = 1;
                surfaceData.normalTS = normalTS;

                half4 colour = UniversalFragmentPBR(inputData, surfaceData);

                // Light passing through thin leaves when the sun is behind them.
                [branch]
                if (_Translucency > 0)
                {
                    Light mainLight = GetMainLight(inputData.shadowCoord);
                    float through = saturate(dot(-inputData.viewDirectionWS, mainLight.direction));
                    through = pow(through, 3.0) * _Translucency;
                    colour.rgb += albedo * mainLight.color * through * mainLight.shadowAttenuation;
                }

                colour.rgb = MixFog(colour.rgb, IN.fogCoord);
                colour.a = 1;
                return colour;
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 colour     : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(ApplyWind(IN.positionOS.xyz, IN.colour));
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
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
                OUT.positionCS = positionCS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SampleAlpha(IN.uv) - _Cutoff);
            #endif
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 colour     : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(ApplyWind(IN.positionOS.xyz, IN.colour));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SampleAlpha(IN.uv) - _Cutoff);
            #endif
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 colour     : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float2 uv         : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(ApplyWind(IN.positionOS.xyz, IN.colour));
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN, bool frontFace : SV_IsFrontFace) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SampleAlpha(IN.uv) - _Cutoff);
            #endif
                float3 normalWS = normalize(IN.normalWS) * (frontFace ? 1 : -1);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normalWS);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
            #else
                return half4(normalWS, 0);
            #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
