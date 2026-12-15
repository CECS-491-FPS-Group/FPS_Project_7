Shader "Custom/Water"
{
    // Transparent water for the procedural map. Needs the URP asset's Depth Texture and Opaque Texture,
    // which the project's PC renderer already enables.
    Properties
    {
        _ShallowColour ("Shallow Colour", Color) = (0.18, 0.42, 0.45, 1)
        _DeepColour ("Deep Colour", Color) = (0.03, 0.12, 0.18, 1)
        _DepthFade ("Depth To Deep (m)", Float) = 4
        _Clarity ("Clarity", Range(0, 1)) = 0.6
        _Refraction ("Refraction Strength", Range(0, 0.2)) = 0.04
        _WaveScale ("Wave Scale (m)", Float) = 9
        _WaveSpeed ("Wave Speed", Float) = 0.6
        _WaveStrength ("Wave Normal Strength", Range(0, 1)) = 0.35
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _FoamColour ("Foam Colour", Color) = (0.9, 0.93, 0.95, 1)
        _FoamDistance ("Foam Distance (m)", Float) = 0.7
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColour;
                float4 _DeepColour;
                float _DepthFade;
                float _Clarity;
                float _Refraction;
                float _WaveScale;
                float _WaveSpeed;
                float _WaveStrength;
                float _Smoothness;
                float4 _FoamColour;
                float _FoamDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogCoord   : TEXCOORD2;
            };

            float WaterHash(float2 p)
            {
                p = frac(p * float2(443.897, 441.423));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float WaterNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(WaterHash(i), WaterHash(i + float2(1, 0)), u.x),
                            lerp(WaterHash(i + float2(0, 1)), WaterHash(i + float2(1, 1)), u.x), u.y);
            }

            // A wave band fades out once it is smaller than a few pixels, so distant water goes calm instead of sparkling.
            float Band(float2 p, float wavelength, float2 drift, float amplitude, float footprint)
            {
                float visible = saturate(1.0 - footprint * 3.0 / wavelength);
                return (WaterNoise(p / wavelength + drift) - 0.5) * amplitude * visible;
            }

            // Wave height in metres from drifting noise bands, warped so no pattern repeats. Used only for its slope.
            float WaveHeight(float2 p, float t, float footprint)
            {
                p += float2(WaterNoise(p * 0.011 + 3.1), WaterNoise(p * 0.011 + 17.7)) * 34.0;
                float h = 0;
                h += Band(p, 41.0, t * float2(0.05, 0.03), 1.5, footprint);
                h += Band(p, 15.0, t * float2(-0.09, 0.07), 0.62, footprint);
                h += Band(p, 5.3, t * float2(0.16, -0.12), 0.26, footprint);
                h += Band(p, 1.9, t * float2(-0.3, -0.22), 0.1, footprint);
                h += Band(p, 0.7, t * float2(0.45, 0.4), 0.036, footprint);
                return h;
            }

            float3 WaveNormal(float3 positionWS, float footprint)
            {
                float2 p = positionWS.xz * (9.0 / max(_WaveScale, 0.1));
                float t = _Time.y * _WaveSpeed;
                float e = max(0.1, footprint);
                float h = WaveHeight(p, t, footprint);
                float hx = WaveHeight(p + float2(e, 0), t, footprint);
                float hz = WaveHeight(p + float2(0, e), t, footprint);
                float slope = _WaveStrength * 2.4;
                return normalize(float3(-(hx - h) / e * slope, 1.0, -(hz - h) / e * slope));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.screenPos = ComputeScreenPos(pos.positionCS);
                OUT.fogCoord = ComputeFogFactor(pos.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float footprint = max(length(ddx(IN.positionWS.xz)), length(ddy(IN.positionWS.xz)));
                float3 normalWS = WaveNormal(IN.positionWS, footprint);
                float smoothness = lerp(_Smoothness, 0.74, saturate(footprint / 1.2));
                float3 viewWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;

                // Water depth along the view ray from the scene depth behind the surface.
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfaceDepth = IN.screenPos.w;
                float depth = max(0, sceneDepth - surfaceDepth);

                float2 offset = normalWS.xz * _Refraction * saturate(depth * 0.5);
                float2 refractedUV = screenUV + offset;
                float refractedDepth = LinearEyeDepth(SampleSceneDepth(refractedUV), _ZBufferParams);
                if (refractedDepth < surfaceDepth)
                {
                    refractedUV = screenUV;
                }
                float3 behind = SampleSceneColor(refractedUV);

                float deepness = saturate(depth / max(_DepthFade, 0.01));
                float3 waterColour = lerp(_ShallowColour.rgb, _DeepColour.rgb, deepness);
                float transmittance = saturate((1.0 - deepness) * _Clarity);
                float3 body = lerp(waterColour, behind * _ShallowColour.rgb * 1.6, transmittance);

                float fresnel = pow(1.0 - saturate(dot(normalWS, viewWS)), 5.0) * 0.96 + 0.04;
                float3 reflectDir = reflect(-viewWS, normalWS);
                float3 reflection = GlossyEnvironmentReflection(reflectDir, PerceptualSmoothnessToPerceptualRoughness(smoothness), 1.0);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                float3 halfDir = normalize(mainLight.direction + viewWS);
                float specPower = exp2(10.0 * smoothness + 1.0);
                float specular = min(pow(saturate(dot(normalWS, halfDir)), specPower) * (specPower + 2.0) / 8.0, 24.0);
                float3 sunGlint = mainLight.color * specular * mainLight.shadowAttenuation;

                float3 lit = body * (mainLight.color * saturate(mainLight.direction.y) * 0.35 + SampleSH(float3(0, 1, 0)) * 0.65);
                float3 colour = lerp(lit, reflection, fresnel) + sunGlint;

                float foamNoise = WaterNoise(IN.positionWS.xz * 0.9 + _Time.y * 0.3);
                float foam = (1.0 - smoothstep(0.0, max(_FoamDistance, 0.01), depth)) * smoothstep(0.35, 0.7, foamNoise + 0.25);
                colour = lerp(colour, _FoamColour.rgb * (mainLight.color * 0.6 + 0.4), foam * 0.8);

                colour = MixFog(colour, IN.fogCoord);
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
