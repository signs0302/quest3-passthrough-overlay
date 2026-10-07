Shader "Custom/ChromaKey_RangeMask"
{
    // RawImage 用の通常クロマキー。ColorPickerFromRawImage が _KeyColor を更新する。
    // HSV は各成分 0〜1 で比較し、色相差だけは 0/1 の境界をまたぐ最短距離を使う。
    // _KeyColor.a が 0 の間はキー処理をせず、入力テクスチャをそのまま返す。
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _KeyColor ("Key Color", Color) = (0,1,0,1)
        _HueRange ("Hue Range", Range(0,1)) = 0.1
        _SatRange ("Saturation Range", Range(0,1)) = 0.3
        _ValRange ("Value Range", Range(0,1)) = 0.3
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _KeyColor;
            float _HueRange;
            float _SatRange;
            float _ValRange;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // RGB → HSV 変換 (0〜1範囲)
            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));

                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0*d + e)),
                              d / (q.x + e),
                              q.x);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv);

                // KeyColorが未設定なら全部表示
                if (_KeyColor.a == 0)
                {
                    return col;
                }

                float3 hsv = RGBtoHSV(col.rgb);
                float3 keyHSV = RGBtoHSV(_KeyColor.rgb);

                float hueDiff = abs(hsv.x - keyHSV.x);
                hueDiff = min(hueDiff, 1.0 - hueDiff);

                float satDiff = abs(hsv.y - keyHSV.y);
                float valDiff = abs(hsv.z - keyHSV.z);

                // 選択色に一致するピクセルを透過（通常クロマキー）
                if (hueDiff <= _HueRange &&
                    satDiff <= _SatRange &&
                    valDiff <= _ValRange)
                {
                    return fixed4(0, 0, 0, 0); // 一致 → 透過（消す）
                }
                else
                {
                    return col; // 不一致 → 表示
                }
            }
            ENDCG
        }
    }
}