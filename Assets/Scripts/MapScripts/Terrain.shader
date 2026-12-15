Shader "Custom/TerrainURP"
{
    // Layered PBR terrain for the procedural map.
    // Layer textures and rules are pushed from C# by TerrainSurfaceSet.ApplyToMaterial:
    //   _AlbedoArray  RGB colour, A height (displacement)
    //   _NormalArray  RG tangent-space normal (BC5, OpenGL convention)
    // Each layer is weighted by a height band, a slope band, an optional shore band and world noise,
    // then layers are blended by their height maps so rock shows between grass instead of fading.
    // Building pads ride in vertex colour red and are painted with _RoadLayer.
    // Roads are painted from _RoadField (RoadSurfaceField): metres to the centreline, signed offset across, dash phase, lane-detail mask.
    Properties
    {
        _RoadEdgeStart ("Road Edge Start", Range(0, 1)) = 0.25
        _RoadEdgeEnd ("Road Edge End", Range(0, 1)) = 0.75
        _TriplanarThreshold ("Triplanar Below Normal Y", Range(0.5, 1)) = 0.88
        _FarTilingDistance ("Far Tiling Distance", Float) = 45
        _FarTilingScale ("Far Tiling Scale", Range(0.05, 1)) = 0.3
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #define MAX_LAYERS 8

        CBUFFER_START(UnityPerMaterial)
            float _RoadEdgeStart;
            float _RoadEdgeEnd;
            float _TriplanarThreshold;
            float _FarTilingDistance;
            float _FarTilingScale;
        CBUFFER_END

        float  _LayerCount;
        float4 _LayerTint[MAX_LAYERS];   // rgb linear tint, a strength
        float4 _LayerHeight[MAX_LAYERS]; // start01, end01, blend01, shore band (m)
        float4 _LayerSlope[MAX_LAYERS];  // start deg, end deg, blend deg, noise breakup
        float4 _LayerParams[MAX_LAYERS]; // 1/tile size, smoothness, normal strength, unused
        float4 _LayerPatch[MAX_LAYERS];  // 1/patch size, coverage, offset, unused

        float  _MinHeight;
        float  _MaxHeight;
        float  _SeaLevel;
        float  _RoadLayer;
        float4 _RoadTint;                // rgb linear tint, a strength
        float  _HeightBlendDepth;
        float4 _Macro;                   // 1/scale, strength
        float4 _Wet;                     // band (m), strength

        float4 _RoadFieldRect;           // world min xz, 1 / world size
        float4 _RoadFieldInfo;           // half width (m), enabled, 1 / texture metres, smoothness scale
        float4 _RoadShape;               // painted width share, edge raggedness (m), verge (m), verge strength
        float4 _RoadStyle;               // lane markings, wheel ruts
        float4 _RoadColour;

        TEXTURE2D(_RoadField);
        TEXTURE2D(_RoadBaseMap);
        TEXTURE2D(_RoadNormalMap);
        TEXTURE2D(_RoadARMMap);

        TEXTURE2D_ARRAY(_AlbedoArray);
        SAMPLER(sampler_AlbedoArray);
        TEXTURE2D_ARRAY(_NormalArray);
        SAMPLER(sampler_NormalArray);
        // R ambient occlusion (also the blend height), G roughness.
        TEXTURE2D_ARRAY(_MaskArray);
        SAMPLER(sampler_MaskArray);

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1));
            float d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        // Two octaves of value noise in [-1, 1].
        float Fbm2(float2 p)
        {
            return (ValueNoise(p) * 0.65 + ValueNoise(p * 2.13 + 17.1) * 0.35) * 2.0 - 1.0;
        }

        float3 UnpackRG(float2 rg, float strength)
        {
            float2 xy = (rg * 2.0 - 1.0) * strength;
            return float3(xy, sqrt(saturate(1.0 - dot(xy, xy))));
        }

        float Band(float value, float start, float end, float blend, float lowOpen, float highOpen)
        {
            float lower = lowOpen > 0.5 ? 1.0 : smoothstep(start - blend, start + blend, value);
            float upper = highOpen > 0.5 ? 1.0 : 1.0 - smoothstep(end - blend, end + blend, value);
            return lower * upper;
        }

        // Rule-based weight of one layer before height blending.
        float LayerWeight(int i, float h01, float slopeDeg, float aboveWater, float noise, float2 positionXZ)
        {
            float4 hb = _LayerHeight[i];
            float4 sb = _LayerSlope[i];
            float breakup = sb.w;

            float h = h01 + noise * breakup * 0.07;
            float s = slopeDeg + noise * breakup * 7.0;

            float w = Band(h, hb.x, hb.y, hb.z, hb.x <= 0.0001 ? 1 : 0, hb.y >= 0.9999 ? 1 : 0);
            w *= Band(s, sb.x, sb.y, sb.z, sb.x <= 0.01 ? 1 : 0, sb.y >= 89.99 ? 1 : 0);

            if (hb.w > 0.0)
            {
                float shore = aboveWater + noise * breakup * 0.6;
                w *= 1.0 - smoothstep(hb.w * 0.55, hb.w, shore);
            }

            float4 patch = _LayerPatch[i];
            if (patch.y < 0.999)
            {
                float n = ValueNoise(positionXZ * patch.x + patch.z) * 0.7 + ValueNoise(positionXZ * patch.x * 2.7 + patch.z * 1.3) * 0.3;
                // Spread the bell-shaped noise out so coverage means the share of ground covered.
                n = saturate((n - 0.5) / 0.34 * 0.5 + 0.5);
                float threshold = 1.0 - patch.y;
                w *= smoothstep(threshold - 0.08, threshold + 0.08, n);
            }

            return w * _LayerTint[i].a;
        }

        struct LayerSample
        {
            float4 albedoHeight;
            float3 normalWS;
            float roughness;
        };

        // Samples one layer, top-down where the ground is flat and triplanar where it is steep.
        // The far sample at a larger scale is blended in with distance to hide tiling.
        LayerSample SampleLayer(int i, float3 positionWS, float3 normalWS, float3 blend, bool flat, float farBlend, float macroNoise)
        {
            float4 params = _LayerParams[i];
            float invTile = params.x;
            float strength = params.z;
            float3 axisSign = sign(normalWS);

            LayerSample result;

            if (flat)
            {
                float2 uv = positionWS.xz * invTile;
                uv.x *= axisSign.y >= 0 ? 1 : -1;
                float4 near = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uv, i);
                float4 far = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uv * _FarTilingScale + 0.37, i);
                float2 mask = SAMPLE_TEXTURE2D_ARRAY(_MaskArray, sampler_MaskArray, uv, i).rg;
                result.albedoHeight = float4(lerp(near.rgb, far.rgb, farBlend * (0.55 + 0.25 * macroNoise)), mask.r);
                result.roughness = mask.g;

                float3 tn = UnpackRG(SAMPLE_TEXTURE2D_ARRAY(_NormalArray, sampler_NormalArray, uv, i).rg, strength);
                tn.x *= axisSign.y >= 0 ? 1 : -1;
                result.normalWS = normalize(float3(tn.x + normalWS.x, abs(normalWS.y) * tn.z, tn.y + normalWS.z));
                return result;
            }

            float2 uvX = positionWS.zy * invTile;
            float2 uvY = positionWS.xz * invTile;
            float2 uvZ = positionWS.xy * invTile;
            uvX.x *= axisSign.x;
            uvY.x *= axisSign.y;
            uvZ.x *= -axisSign.z;

            float4 aX = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uvX, i);
            float4 aY = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uvY, i);
            float4 aZ = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uvZ, i);
            float2 mX = SAMPLE_TEXTURE2D_ARRAY(_MaskArray, sampler_MaskArray, uvX, i).rg;
            float2 mY = SAMPLE_TEXTURE2D_ARRAY(_MaskArray, sampler_MaskArray, uvY, i).rg;
            float2 mZ = SAMPLE_TEXTURE2D_ARRAY(_MaskArray, sampler_MaskArray, uvZ, i).rg;
            float2 maskBlend = mX * blend.x + mY * blend.y + mZ * blend.z;
            result.albedoHeight = float4((aX * blend.x + aY * blend.y + aZ * blend.z).rgb, maskBlend.r);
            result.roughness = maskBlend.g;

            float3 tX = UnpackRG(SAMPLE_TEXTURE2D_ARRAY(_NormalArray, sampler_NormalArray, uvX, i).rg, strength);
            float3 tY = UnpackRG(SAMPLE_TEXTURE2D_ARRAY(_NormalArray, sampler_NormalArray, uvY, i).rg, strength);
            float3 tZ = UnpackRG(SAMPLE_TEXTURE2D_ARRAY(_NormalArray, sampler_NormalArray, uvZ, i).rg, strength);
            tX.x *= axisSign.x;
            tY.x *= axisSign.y;
            tZ.x *= -axisSign.z;

            // Whiteout blend: tangent normals swizzled into world space per projection.
            float3 absN = abs(normalWS);
            tX = float3(tX.xy + normalWS.zy, absN.x * tX.z);
            tY = float3(tY.xy + normalWS.xz, absN.y * tY.z);
            tZ = float3(tZ.xy + normalWS.xy, absN.z * tZ.z);
            result.normalWS = normalize(tX.zyx * blend.x + tY.xzy * blend.y + tZ.xyz * blend.z);
            return result;
        }

        struct TerrainSurface
        {
            float3 albedo;
            float3 normalWS;
            float smoothness;
            float occlusion;
        };

        TerrainSurface EvaluateTerrain(float3 positionWS, float3 vertexNormalWS, float surfaceMask)
        {
            float3 normalWS = normalize(vertexNormalWS);
            float slopeDeg = degrees(acos(saturate(normalWS.y)));
            float h01 = saturate((positionWS.y - _MinHeight) / max(_MaxHeight - _MinHeight, 0.01));
            float aboveWater = positionWS.y - _SeaLevel;

            float noise = Fbm2(positionWS.xz * 0.045);
            float macroNoise = Fbm2(positionWS.xz * _Macro.x);

            float3 blend = pow(abs(normalWS), 4.0);
            blend /= max(blend.x + blend.y + blend.z, 1e-4);
            bool flat = normalWS.y >= _TriplanarThreshold;

            float2 pixelDx = ddx(positionWS.xz);
            float2 pixelDy = ddy(positionWS.xz);
            float pixelMetres = max(length(pixelDx), length(pixelDy));

            float viewDistance = distance(positionWS, GetCameraPositionWS());
            float farBlend = saturate((viewDistance - _FarTilingDistance) / (_FarTilingDistance * 2.0));

            int count = (int)_LayerCount;

            float weights[MAX_LAYERS];
            float totalRule = 0;
            [unroll]
            for (int w = 0; w < MAX_LAYERS; w++)
            {
                weights[w] = w < count ? LayerWeight(w, h01, slopeDeg, aboveWater, noise, positionWS.xz) : 0;
                totalRule += weights[w];
            }

            // Nothing matched: fall back to the first layer so there is never a hole.
            if (totalRule < 1e-4)
            {
                weights[0] = 1;
            }

            float4 albedoHeight[MAX_LAYERS];
            float3 normals[MAX_LAYERS];
            float roughs[MAX_LAYERS];
            float blended[MAX_LAYERS];
            float maxHeight = -1;

            [unroll]
            for (int s = 0; s < MAX_LAYERS; s++)
            {
                albedoHeight[s] = 0;
                normals[s] = normalWS;
                roughs[s] = 1;
                blended[s] = 0;

                [branch]
                if (weights[s] > 0.002)
                {
                    LayerSample sampled = SampleLayer(s, positionWS, normalWS, blend, flat, farBlend, macroNoise);
                    albedoHeight[s] = sampled.albedoHeight;
                    normals[s] = sampled.normalWS;
                    roughs[s] = sampled.roughness;
                    blended[s] = sampled.albedoHeight.a + saturate(weights[s]);
                    maxHeight = max(maxHeight, blended[s]);
                }
            }

            float3 albedo = 0;
            float3 normalSum = 0;
            float smoothness = 0;
            float height = 0;
            float total = 0;
            float floorHeight = maxHeight - _HeightBlendDepth;

            [unroll]
            for (int b = 0; b < MAX_LAYERS; b++)
            {
                float k = weights[b] > 0.002 ? max(blended[b] - floorHeight, 0) : 0;
                albedo += albedoHeight[b].rgb * _LayerTint[b].rgb * k;
                normalSum += normals[b] * k;
                smoothness += saturate((1.0 - roughs[b]) * _LayerParams[b].y) * k;
                height += albedoHeight[b].a * k;
                total += k;
            }

            total = max(total, 1e-4);
            albedo /= total;
            smoothness /= total;
            height /= total;
            float3 finalNormal = normalize(normalSum);

            // Building pads and yards.
            int roadLayer = (int)_RoadLayer;
            float roadMask = smoothstep(_RoadEdgeStart, max(_RoadEdgeEnd, _RoadEdgeStart + 1e-4), surfaceMask);
            [branch]
            if (roadLayer >= 0 && roadMask > 0.001)
            {
                LayerSample road = SampleLayer(roadLayer, positionWS, normalWS, blend, true, farBlend, macroNoise);
                float3 roadAlbedo = lerp(road.albedoHeight.rgb * _LayerTint[roadLayer].rgb, _RoadTint.rgb, _RoadTint.a);
                albedo = lerp(albedo, roadAlbedo, roadMask);
                finalNormal = normalize(lerp(finalNormal, road.normalWS, roadMask));
                smoothness = lerp(smoothness, saturate((1.0 - road.roughness) * _LayerParams[roadLayer].y), roadMask);
                height = lerp(height, road.albedoHeight.a, roadMask);
            }

            [branch]
            if (_RoadFieldInfo.y > 0.5)
            {
                float4 field = SAMPLE_TEXTURE2D_LOD(_RoadField, sampler_LinearClamp, (positionWS.xz - _RoadFieldRect.xy) * _RoadFieldRect.zw, 0);
                float halfWidth = _RoadFieldInfo.x * (_RoadShape.x > 0.01 ? _RoadShape.x : 1.0);

                [branch]
                if (field.r < halfWidth + _RoadShape.y + _RoadShape.z + 1.0 && aboveWater > -0.3)
                {
                    float lateral = abs(field.g);
                    float lane = field.a;
                    float coarse = Fbm2(positionWS.xz * 0.23);
                    float fine = Fbm2(positionWS.xz * 1.9);
                    float ragged = field.r + (coarse * 0.35 + fine * 0.65) * _RoadShape.y;
                    float soft = max(pixelMetres, 0.05) + _RoadShape.y * 0.25;
                    float core = 1.0 - smoothstep(halfWidth - soft, halfWidth + soft, ragged);

                    float verge = (1.0 - smoothstep(halfWidth, halfWidth + max(_RoadShape.z, 0.01), ragged)) * _RoadShape.w;
                    float luma = dot(albedo, float3(0.3, 0.59, 0.11));
                    albedo = lerp(albedo, _RoadTint.rgb * (0.5 + luma * 1.7), verge * saturate(0.65 + coarse * 0.5));

                    // Dirt tracks: two worn wheel lines with the ground showing through between and beside them.
                    float wheel = 1.0 - smoothstep(0.5, 1.15, abs(lateral - halfWidth * 0.45));
                    float worn = lerp(0.3, 1.0, max(wheel, 1.0 - lane));
                    float cover = smoothstep(0.36, 0.6, worn * 0.75 + (Fbm2(positionWS.xz * 3.7) * 0.5 + 0.5) * 0.25);
                    core *= lerp(1.0, cover, _RoadStyle.y);

                    float invTile = _RoadFieldInfo.z;
                    float2 uv = positionWS.xz * invTile;
                    float2 du = pixelDx * invTile;
                    float2 dv = pixelDy * invTile;
                    float4 near = SAMPLE_TEXTURE2D_GRAD(_RoadBaseMap, sampler_AlbedoArray, uv, du, dv);
                    float4 far = SAMPLE_TEXTURE2D_GRAD(_RoadBaseMap, sampler_AlbedoArray, uv * _FarTilingScale + 0.37, du * _FarTilingScale, dv * _FarTilingScale);
                    float3 arm = SAMPLE_TEXTURE2D_GRAD(_RoadARMMap, sampler_AlbedoArray, uv, du, dv).rgb;
                    float3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_RoadNormalMap, sampler_AlbedoArray, uv, du, dv), 1.0);

                    float3 roadAlbedo = lerp(near.rgb, far.rgb, farBlend * (0.55 + 0.25 * macroNoise)) * _RoadColour.rgb;
                    float roadLuma = dot(roadAlbedo, float3(0.3, 0.59, 0.11));
                    // Asphalt reads greyer than its photo; packed earth never goes much darker than the ground it was worn from.
                    roadAlbedo = lerp(roadAlbedo, roadLuma.xxx, 0.45 * step(0.01, _RoadStyle.x));
                    roadAlbedo *= lerp(1.0, clamp(luma * 0.8 / max(roadLuma, 0.02), 1.0, 6.0), _RoadStyle.y);
                    roadAlbedo = lerp(roadAlbedo, albedo * 0.82, 0.35 * _RoadStyle.y);
                    roadAlbedo *= 1.0 - 0.18 * wheel * lane * (1.0 - _RoadStyle.y);
                    float roadSmoothness = saturate((1.0 - arm.g) * _RoadFieldInfo.w);

                    // Lane paint thins out with distance instead of shimmering.
                    float lineSoft = max(pixelMetres, 0.015);
                    float thin = saturate(0.35 / max(pixelMetres, 1e-3));
                    float centreLine = (1.0 - smoothstep(0.08 - lineSoft, 0.08 + lineSoft, lateral)) * smoothstep(0.45, 0.55, field.b);
                    float edgeLine = 1.0 - smoothstep(0.07 - lineSoft, 0.07 + lineSoft, abs(field.r - (halfWidth - 0.55)));
                    float paint = max(centreLine, edgeLine) * lane * _RoadStyle.x * thin;
                    paint *= saturate(0.35 + 0.65 * smoothstep(-0.45, 0.35, fine + coarse * 0.6)) * smoothstep(0.25, 0.5, arm.r + 0.15);
                    roadAlbedo = lerp(roadAlbedo, float3(0.74, 0.73, 0.68), paint);
                    roadSmoothness = lerp(roadSmoothness, 0.45, paint * 0.6);

                    float3 roadNormal = normalize(float3(tn.x + normalWS.x, abs(normalWS.y) * tn.z, tn.y + normalWS.z));
                    albedo = lerp(albedo, roadAlbedo, core);
                    finalNormal = normalize(lerp(finalNormal, roadNormal, core));
                    smoothness = lerp(smoothness, roadSmoothness, core);
                    height = lerp(height, arm.r, core);
                }
            }

            // Low-frequency brightness and hue drift hides texture repetition over hundreds of metres.
            albedo *= 1.0 + macroNoise * _Macro.y;
            albedo = lerp(albedo, albedo * float3(1.04, 1.0, 0.94), saturate(macroNoise) * _Macro.y * 2.0);

            // Wet band just above the water line: darker and glossier.
            float wet = (1.0 - smoothstep(0.0, max(_Wet.x, 0.01), aboveWater)) * step(-0.5, aboveWater) * _Wet.y;
            albedo *= lerp(1.0, 0.55, wet);
            smoothness = lerp(smoothness, 0.82, wet);

            TerrainSurface surface;
            surface.albedo = saturate(albedo);
            surface.normalWS = finalNormal;
            surface.smoothness = saturate(smoothness);
            surface.occlusion = lerp(1.0, saturate(height * 1.5 + 0.35), 0.65);
            return surface;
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
            #pragma require 2darray

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma shader_feature_local _TERRAIN_DEBUG
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogCoord    : TEXCOORD2;
                float  surfaceMask : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = nrm.normalWS;
                OUT.fogCoord = ComputeFogFactor(pos.positionCS.z);
                OUT.surfaceMask = IN.color.r;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                TerrainSurface terrain = EvaluateTerrain(IN.positionWS, IN.normalWS, IN.surfaceMask);
            #if defined(_TERRAIN_DEBUG)
                return half4(terrain.smoothness, terrain.occlusion, 0, 1);
            #endif

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionHCS;
                inputData.normalWS = terrain.normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogCoord;
                inputData.bakedGI = SampleSH(terrain.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = terrain.albedo;
                surfaceData.metallic = 0;
                surfaceData.specular = 0;
                surfaceData.smoothness = terrain.smoothness;
                surfaceData.occlusion = terrain.occlusion;
                surfaceData.alpha = 1;
                surfaceData.normalTS = float3(0, 0, 1);
                surfaceData.emission = 0;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, IN.fogCoord);
                return color;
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
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma target 3.5
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings shadowVert(ShadowAttributes IN)
            {
                ShadowVaryings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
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
                return OUT;
            }

            half4 shadowFrag(ShadowVaryings IN) : SV_Target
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
            #pragma vertex depthVert
            #pragma fragment depthFrag
            #pragma target 3.5

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings depthVert(DepthAttributes IN)
            {
                DepthVaryings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half depthFrag(DepthVaryings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // Screen-space ambient occlusion reads normals from this pass. Without it the terrain gets no SSAO.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex depthNormalsVert
            #pragma fragment depthNormalsFrag
            #pragma target 3.5
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct DNAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
            };

            struct DNVaryings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  surfaceMask : TEXCOORD2;
            };

            DNVaryings depthNormalsVert(DNAttributes IN)
            {
                DNVaryings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.surfaceMask = IN.color.r;
                return OUT;
            }

            half4 depthNormalsFrag(DNVaryings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remapped = saturate(octNormalWS * 0.5 + 0.5);
                return half4(PackFloat2To888(remapped), 0.0);
            #else
                return half4(normalWS, 0.0);
            #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
