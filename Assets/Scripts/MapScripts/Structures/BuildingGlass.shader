Shader "Custom/BuildingGlass"
{
    // Window glass for procedural buildings: a dark, slightly tinted pane that turns reflective at grazing angles,
    // mirrors the sky and shows a sun glint. Drawn double-sided after opaque geometry, so rooms are visible through
    // it from outside and the world is visible from inside. It casts no shadow, so sunlight falls into rooms.
    Properties
    {
        _BaseColor ("Tint (alpha = opacity facing the pane)", Color) = (0.16, 0.22, 0.24, 0.3)
        _Reflectivity ("Reflectivity", Range(0, 1)) = 0.85
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _Dirt ("Dirt", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardGlass"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Reflectivity;
                float _Smoothness;
                float _Dirt;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 colour     : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 colour     : TEXCOORD2;
                float  fogCoord   : TEXCOORD3;
            };

            float GlassHash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float GlassNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(GlassHash(i), GlassHash(i + float2(1, 0)), u.x),
                            lerp(GlassHash(i + float2(0, 1)), GlassHash(i + float2(1, 1)), u.x), u.y);
            }

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.colour = IN.colour;
                OUT.fogCoord = ComputeFogFactor(pos.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS) * (frontFace ? 1.0 : -1.0);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float nv = saturate(dot(normalWS, viewWS));
                float fresnel = 0.04 + 0.96 * pow(1.0 - nv, 5.0);

                float roughness = 1.0 - _Smoothness;
                float3 reflected = reflect(-viewWS, normalWS);
                float mip = PerceptualRoughnessToMipmapLevel(roughness);
                half4 encoded = SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap, sampler_GlossyEnvironmentCubeMap, reflected, mip);
                float3 sky = DecodeHDREnvironment(encoded, _GlossyEnvironmentCubeMap_HDR);

                Light mainLight = GetMainLight();
                float3 halfDir = normalize(mainLight.direction + viewWS);
                float glint = pow(saturate(dot(normalWS, halfDir)), 220.0) * 3.0 * saturate(dot(normalWS, mainLight.direction) * 4.0);

                float2 wallUV = float2(dot(IN.positionWS.xz, float2(0.73, 0.68)), IN.positionWS.y);
                float dirt = (GlassNoise(wallUV * 3.1) * 0.6 + GlassNoise(wallUV * 11.0) * 0.4) * _Dirt;

                float3 body = _BaseColor.rgb * IN.colour.rgb * (SampleSH(normalWS) + mainLight.color * saturate(dot(normalWS, mainLight.direction)) * 0.5);
                body = lerp(body, float3(0.42, 0.4, 0.36) * SampleSH(normalWS), dirt);

                float reflection = saturate(fresnel * _Reflectivity + 0.06);
                float alpha = saturate(_BaseColor.a + dirt * 0.5);
                float3 colour = body * alpha * (1.0 - reflection) + (sky * reflection + mainLight.color * glint) * (1.0 - dirt * 0.6);
                float coverage = saturate(alpha + reflection + glint);

                colour = colour / max(coverage, 1e-3);
                colour = MixFog(colour, IN.fogCoord);
                return half4(colour, coverage);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
