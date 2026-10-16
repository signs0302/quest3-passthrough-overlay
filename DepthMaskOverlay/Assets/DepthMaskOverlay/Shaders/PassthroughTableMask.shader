Shader "Custom/PassthroughTableMask"
{
    // Environment depth is reprojected to reconstruct real-world surface positions.
    // The pass writes _InsideAlpha (default 0) inside the selected table OBB and _OutsideAlpha (default 1) everywhere else,
    // overwriting alpha left by transparent VR rendering without modifying scene color or depth.
    // This shader is assigned to the camera-enclosing mask sphere managed by PassthroughTableMaskController
    // and runs last in the Overlay queue.
    Properties
    {
        _MaskColor   ("Mask Color", Color) = (0, 0, 0, 1)
        _BoundsMin   ("Bounds Min (local)", Vector) = (-0.5, -0.025, -0.4, 0)
        _BoundsMax   ("Bounds Max (local)", Vector) = ( 0.5,  0.525,  0.4, 0)
        _InsideAlpha ("Inside Alpha (table)", Range(0, 1)) = 0.0
        _OutsideAlpha ("Outside Alpha (VR)", Range(0, 1)) = 1.0
        _DepthStabilityMeters ("Depth Stability (m)", Float) = 0.15
        _DepthStabilityTexelRadius ("Depth Stability Texel Radius", Float) = 0.0
        _DebugMaskMode ("Debug Mask Mode", Float) = 0.0
        _DebugOverlayAlpha ("Debug Overlay Alpha", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderType"     = "Transparent"
            "Queue"          = "Overlay"
            "RenderPipeline" = "UniversalPipeline"
        }
        LOD 100

        Pass
        {
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One Zero
            ColorMask A

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION

            // Supplies per-eye reprojection matrices and linear environment depth in meters.
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            struct Attributes
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWorld   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4   _MaskColor;
            float    _InsideAlpha;
            float    _OutsideAlpha;
            float    _DepthStabilityMeters;
            float    _DepthStabilityTexelRadius;
            float    _DebugMaskMode;
            float    _DebugOverlayAlpha;
            float3   _BoundsMin;
            float3   _BoundsMax;
            // World position -> centered table-bounds local coordinates; bounds values are in meters.
            float4x4 _TableWorldToBoundsLocal;

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.vertex.xyz);
                output.posWorld   = TransformObjectToWorld(input.vertex.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Reproject with the current eye; the two eyes do not share depth UVs.
                float4 depthSpace = mul(
                    _EnvironmentDepthReprojectionMatrices[unity_StereoEyeIndex],
                    float4(input.posWorld, 1.0));
                float2 uv = (depthSpace.xy / depthSpace.w + 1.0) * 0.5;

                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 0.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                float depthMeters = SampleEnvironmentDepthLinear(uv);
                if (depthMeters <= 0.0 || depthMeters > 9999.0)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 0.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                if (_DepthStabilityTexelRadius > 0.0)
                {
                    // Radius is in depth-texture texels; rejection threshold is a linear-depth difference in meters.
                    float2 texel = _DepthStabilityTexelRadius / _EnvironmentDepthTexture_TexelSize.zw;
                    float dL = SampleEnvironmentDepthLinear(uv + float2(-texel.x, 0.0));
                    float dR = SampleEnvironmentDepthLinear(uv + float2( texel.x, 0.0));
                    float dD = SampleEnvironmentDepthLinear(uv + float2(0.0, -texel.y));
                    float dU = SampleEnvironmentDepthLinear(uv + float2(0.0,  texel.y));

                    bool stableDepth =
                        dL > 0.0 && dL < 9999.0 &&
                        dR > 0.0 && dR < 9999.0 &&
                        dD > 0.0 && dD < 9999.0 &&
                        dU > 0.0 && dU < 9999.0 &&
                        abs(dL - depthMeters) <= _DepthStabilityMeters &&
                        abs(dR - depthMeters) <= _DepthStabilityMeters &&
                        abs(dD - depthMeters) <= _DepthStabilityMeters &&
                        abs(dU - depthMeters) <= _DepthStabilityMeters;

                    if (!stableDepth)
                    {
                        if (_DebugMaskMode > 0.5)
                            return half4(1.0, 1.0, 0.0, _DebugOverlayAlpha);
                        return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                    }
                }

                // Linear depth is camera-forward distance, not Euclidean ray length.
                float forwardComp = -mul(UNITY_MATRIX_V, float4(input.posWorld, 1.0)).z;
                if (forwardComp <= 0.001)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 1.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                float3 viewRay = input.posWorld - _WorldSpaceCameraPos;
                float scale = depthMeters / forwardComp;
                float3 realWorld = _WorldSpaceCameraPos + viewRay * scale;
                float3 boundsLocal = mul(_TableWorldToBoundsLocal, float4(realWorld, 1.0)).xyz;

                bool inside =
                    boundsLocal.x >= _BoundsMin.x && boundsLocal.x <= _BoundsMax.x &&
                    boundsLocal.y >= _BoundsMin.y && boundsLocal.y <= _BoundsMax.y &&
                    boundsLocal.z >= _BoundsMin.z && boundsLocal.z <= _BoundsMax.z;

                if (_DebugMaskMode > 0.5)
                {
                    if (inside)
                        return half4(1.0, 0.0, 0.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _DebugOverlayAlpha);
                }

                if (!inside)
                {
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                return half4(0.0, 0.0, 0.0, _InsideAlpha);
            }
            ENDHLSL
        }
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue"      = "Overlay"
        }
        LOD 100

        Pass
        {
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One Zero
            ColorMask A

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION

            // Supplies the Built-in pipeline variants of the same depth sampling helpers.
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWorld   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4   _MaskColor;
            float    _InsideAlpha;
            float    _OutsideAlpha;
            float    _DepthStabilityMeters;
            float    _DepthStabilityTexelRadius;
            float    _DebugMaskMode;
            float    _DebugOverlayAlpha;
            float3   _BoundsMin;
            float3   _BoundsMax;
            // World position -> centered table-bounds local coordinates; bounds values are in meters.
            float4x4 _TableWorldToBoundsLocal;

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = UnityObjectToClipPos(input.vertex);
                output.posWorld   = mul(unity_ObjectToWorld, input.vertex).xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Reproject with the current eye; the two eyes do not share depth UVs.
                float4 depthSpace = mul(
                    _EnvironmentDepthReprojectionMatrices[unity_StereoEyeIndex],
                    float4(input.posWorld, 1.0));
                float2 uv = (depthSpace.xy / depthSpace.w + 1.0) * 0.5;

                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 0.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                float depthMeters = SampleEnvironmentDepthLinear(uv);
                if (depthMeters <= 0.0 || depthMeters > 9999.0)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 0.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                if (_DepthStabilityTexelRadius > 0.0)
                {
                    // Radius is in depth-texture texels; rejection threshold is a linear-depth difference in meters.
                    float2 texel = _DepthStabilityTexelRadius / _EnvironmentDepthTexture_TexelSize.zw;
                    float dL = SampleEnvironmentDepthLinear(uv + float2(-texel.x, 0.0));
                    float dR = SampleEnvironmentDepthLinear(uv + float2( texel.x, 0.0));
                    float dD = SampleEnvironmentDepthLinear(uv + float2(0.0, -texel.y));
                    float dU = SampleEnvironmentDepthLinear(uv + float2(0.0,  texel.y));

                    bool stableDepth =
                        dL > 0.0 && dL < 9999.0 &&
                        dR > 0.0 && dR < 9999.0 &&
                        dD > 0.0 && dD < 9999.0 &&
                        dU > 0.0 && dU < 9999.0 &&
                        abs(dL - depthMeters) <= _DepthStabilityMeters &&
                        abs(dR - depthMeters) <= _DepthStabilityMeters &&
                        abs(dD - depthMeters) <= _DepthStabilityMeters &&
                        abs(dU - depthMeters) <= _DepthStabilityMeters;

                    if (!stableDepth)
                    {
                        if (_DebugMaskMode > 0.5)
                            return half4(1.0, 1.0, 0.0, _DebugOverlayAlpha);
                        return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                    }
                }

                // Linear depth is camera-forward distance, not Euclidean ray length.
                float forwardComp = -mul(UNITY_MATRIX_V, float4(input.posWorld, 1.0)).z;
                if (forwardComp <= 0.001)
                {
                    if (_DebugMaskMode > 0.5)
                        return half4(0.0, 1.0, 1.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                float3 viewRay = input.posWorld - _WorldSpaceCameraPos;
                float scale = depthMeters / forwardComp;
                float3 realWorld = _WorldSpaceCameraPos + viewRay * scale;
                float3 boundsLocal = mul(_TableWorldToBoundsLocal, float4(realWorld, 1.0)).xyz;

                bool inside =
                    boundsLocal.x >= _BoundsMin.x && boundsLocal.x <= _BoundsMax.x &&
                    boundsLocal.y >= _BoundsMin.y && boundsLocal.y <= _BoundsMax.y &&
                    boundsLocal.z >= _BoundsMin.z && boundsLocal.z <= _BoundsMax.z;

                if (_DebugMaskMode > 0.5)
                {
                    if (inside)
                        return half4(1.0, 0.0, 0.0, _DebugOverlayAlpha);
                    return half4(0.0, 0.0, 0.0, _DebugOverlayAlpha);
                }

                if (!inside)
                {
                    return half4(0.0, 0.0, 0.0, _OutsideAlpha);
                }

                return half4(0.0, 0.0, 0.0, _InsideAlpha);
            }
            ENDCG
        }
    }
}
