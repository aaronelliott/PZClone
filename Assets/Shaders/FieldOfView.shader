// Mutes (darkens and desaturates) every part of the screen the player can't see.
// Runs as a Full Screen Pass Renderer Feature (Fetch Color Buffer on, Requirements: Depth), before
// post-processing. All of its inputs are global values set each frame by FieldOfViewDisplay on the player;
// while _FovEye.w is 0 (no player, or not playing) it leaves the picture unchanged.
Shader "Hidden/Game/FieldOfView"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "Field Of View"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _FovEye;      // xyz: eye position, w: 1 = effect on
            float4 _FovForward;  // xy: facing (world x, z), z: edge softness (m), w: angle softness (degrees)
            float4 _FovCones;    // x: main half-angle (deg), y: main range, z: peripheral half-angle (deg), w: peripheral range
            float4 _FovRadii;    // x: close awareness radius (0 = off), y: always-visible radius, z: wall face allowance
            float4 _FovLook;     // x: hidden brightness, y: hidden saturation, z: peripheral visibility

            // How far sight reaches in each horizontal direction around the eye (u = angle from -180 to 180 degrees).
            TEXTURE2D(_FovSightMap);
            SAMPLER(sampler_FovSightMap);

            // 1 inside [0, edge], fading to 0 over softness beyond it.
            float Inside(float value, float edge, float softness)
            {
                return 1.0 - smoothstep(edge, edge + softness, value);
            }

            float Cone(float angle, float dist, float halfAngle, float range, float angleSoftness, float edgeSoftness)
            {
                if (range <= 0.0 || halfAngle <= 0.0)
                {
                    return 0.0;
                }
                float byAngle = halfAngle >= 180.0 ? 1.0 : Inside(angle, halfAngle - angleSoftness, angleSoftness);
                return byAngle * Inside(dist, range - edgeSoftness, edgeSoftness);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                if (_FovEye.w < 0.5)
                {
                    return color;
                }

                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (rawDepth <= 0.0000001)
                    {
                        return color; // nothing drawn here (sky)
                    }
                #else
                    if (rawDepth >= 0.9999999)
                    {
                        return color;
                    }
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, rawDepth);
                #endif
                float3 world = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);

                float2 flat = world.xz - _FovEye.xz;
                float dist = length(flat);
                float edgeSoftness = max(_FovForward.z, 0.01);
                float angleSoftness = max(_FovForward.w, 0.01);

                float alwaysVisible = Inside(dist, _FovRadii.y - 0.25, 0.25);
                float visible = 1.0;
                if (dist > 0.001)
                {
                    float2 direction = flat / dist;
                    float angle = degrees(acos(clamp(dot(direction, _FovForward.xy), -1.0, 1.0)));

                    float mainCone = Cone(angle, dist, _FovCones.x, _FovCones.y, angleSoftness, edgeSoftness);
                    float peripheral = Cone(angle, dist, _FovCones.z, _FovCones.w, angleSoftness, edgeSoftness) * _FovLook.z;
                    float close = _FovRadii.x > 0.0 ? Inside(dist, _FovRadii.x - edgeSoftness, edgeSoftness) : 0.0;
                    float inCones = max(mainCone, max(peripheral, close));

                    // Blocked if this point is further away than sight reaches in its direction.
                    float u = atan2(direction.y, direction.x) / (2.0 * PI) + 0.5;
                    float sightReach = SAMPLE_TEXTURE2D_LOD(_FovSightMap, sampler_FovSightMap, float2(u, 0.5), 0).r;
                    float unblocked = Inside(dist, sightReach + _FovRadii.z, edgeSoftness * 0.5);

                    visible = max(inCones * unblocked, alwaysVisible);
                }

                half luminance = dot(color.rgb, half3(0.2126, 0.7152, 0.0722));
                half3 muted = lerp(luminance.xxx, color.rgb, (half)_FovLook.y) * (half)_FovLook.x;
                return half4(lerp(muted, color.rgb, (half)visible), color.a);
            }
            ENDHLSL
        }
    }
}
