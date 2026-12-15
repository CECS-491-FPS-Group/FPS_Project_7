Shader "Custom/Grass"
{
    // Instanced grass clumps from GrassField. UV.y runs from blade base (0) to tip (1); UV.x is a per-blade random value.
    Properties
    {
        _BaseMap ("Blade Card (greyscale + alpha)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.4
        _BaseColour ("Base Colour", Color) = (0.16, 0.24, 0.07, 1)
        _TipColour ("Tip Colour", Color) = (0.52, 0.62, 0.25, 1)
        _DryColour ("Dry Colour", Color) = (0.62, 0.56, 0.3, 1)
        _GrassParams ("Fade Start, Fade End, Patch Scale, Dry Amount", Vector) = (50, 70, 22, 0.3)
        _Wind ("Wind Strength, Speed, Sway", Vector) = (0.6, 1.3, 0.12, 0)
        _Translucency ("Translucency", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColour;
            float4 _TipColour;
            float4 _DryColour;
            float4 _GrassParams;
            float4 _Wind;
            float _Translucency;
            float _Cutoff;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        // Average colour of the ground the grass grows from (rgb) and how strongly blades take it (a). Set by TerrainSurfaceSet.
        float4 _GrassGround;

        float GrassHash(float2 p)
        {
            p = frac(p * float2(233.34, 851.73));
            p += dot(p, p + 23.45);
            return frac(p.x * p.y);
        }

        float GrassNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(GrassHash(i), GrassHash(i + float2(1, 0)), u.x),
                        lerp(GrassHash(i + float2(0, 1)), GrassHash(i + float2(1, 1)), u.x), u.y);
        }

        // Shared by every pass so depth and colour agree on where each blade is.
        float3 GrassWorldPosition(float3 positionOS, float2 uv, out float3 rootWS, out float fade)
        {
            rootWS = TransformObjectToWorld(float3(0, 0, 0));
            float distanceToCamera = distance(rootWS, GetCameraPositionWS());
            fade = 1.0 - saturate((distanceToCamera - _GrassParams.x) / max(_GrassParams.y - _GrassParams.x, 0.01));

            float3 shrunk = positionOS;
            shrunk.y *= fade;
            float3 positionWS = TransformObjectToWorld(shrunk);

            float height = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
            float phase = _Time.y * _Wind.y + rootWS.x * 0.21 + rootWS.z * 0.17;
            float gust = sin(_Time.y * 0.6 + rootWS.x * 0.018 + rootWS.z * 0.011) * 0.5 + 0.5;
            float sway = (sin(phase) * 0.65 + sin(phase * 2.31 + 1.7) * 0.35) * _Wind.x * (0.35 + gust);
            float bend = uv.y * uv.y * height * _Wind.z * 4.0;
            positionWS.xz += float2(sway, sway * 0.55) * bend;
            positionWS.y -= abs(sway) * bend * 0.25;
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 colour     : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float  fogCoord   : TEXCOORD4;
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;

                float3 rootWS;
                float fade;
                float3 positionWS = GrassWorldPosition(IN.positionOS.xyz, IN.uv, rootWS, fade);

                float variation = GrassHash(rootWS.xz + IN.uv.x * 13.7);
                float patch = GrassNoise(rootWS.xz / max(_GrassParams.z, 0.1));
                float dry = smoothstep(0.5, 0.82, patch) * _GrassParams.w;

                float3 rootColour = lerp(_BaseColour.rgb, _GrassGround.rgb * 0.8, _GrassGround.a);
                float3 tipColour = lerp(_TipColour.rgb, lerp(_GrassGround.rgb * 1.35, _TipColour.rgb, 0.3), _GrassGround.a);
                float3 colour = lerp(rootColour, tipColour, saturate(IN.uv.y * 1.15));
                colour = lerp(colour, _DryColour.rgb * lerp(0.75, 1.05, IN.uv.y), dry);
                colour *= 0.82 + 0.36 * variation;

                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                normalWS = normalize(lerp(normalWS, float3(0, 1, 0), 0.45));

                OUT.positionWS = positionWS;
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS = normalWS;
                OUT.colour = colour;
                OUT.uv = IN.uv;
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                half4 card = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                clip(card.a - _Cutoff);
                float3 normalWS = normalize(frontFace ? IN.normalWS : -IN.normalWS);
                normalWS = normalize(lerp(normalWS, float3(0, 1, 0), 0.35));

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                float3 viewWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                float wrap = saturate(dot(normalWS, mainLight.direction) * 0.6 + 0.4);
                float back = saturate(dot(-viewWS, mainLight.direction)) * _Translucency * IN.uv.y;
                float shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
            #if defined(_LIGHT_COOKIES)
                mainLight.color *= SampleMainLightCookie(IN.positionWS);
            #endif
                float occlusion = lerp(0.72, 1.0, saturate(IN.uv.y * 1.3));

                float3 direct = mainLight.color * (wrap + back) * shadow;
                float3 ambient = SampleSH(normalWS);
                float3 colour = IN.colour * card.r * 2.1 * (direct + ambient) * occlusion;

                colour = MixFog(colour, IN.fogCoord);
                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex depthVert
            #pragma fragment depthFrag
            #pragma target 3.5
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            DepthVaryings depthVert(DepthAttributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                DepthVaryings OUT;
                float3 rootWS;
                float fade;
                OUT.positionCS = TransformWorldToHClip(GrassWorldPosition(IN.positionOS.xyz, IN.uv, rootWS, fade));
                OUT.uv = IN.uv;
                return OUT;
            }

            half depthFrag(DepthVaryings IN) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a - _Cutoff);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }
}
