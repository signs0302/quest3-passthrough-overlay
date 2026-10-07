Shader "Hidden/CK/CropChromaKey"
{
    // CropChromaKeyController から Graphics.Blit で呼ぶ多段処理。Pass の順番が C# 側の番号になる。
    // キー・手・クロップの各マスクは同じ downsample 後の UV 空間で扱い、合成時にカメラ実解像度へ拡大する。
    // 左右眼の分離はこのシェーダではなく、眼ごとの処理系と Canvas の _EyeFilter が担当する。
    // Hidden シェーダなので、配布先の Always Included Shaders に登録してストリップを防ぐ。
    Properties
    {
        _MainTex        ("Camera / Mask Texture", 2D) = "white" {}
        _KeyColor       ("Key Color",  Color)          = (0,1,0,1)
        _HueRange       ("Hue Range",  Range(0,1))     = 0.08
        _SatRange       ("Sat Range",  Range(0,1))     = 0.35
        _ValRange       ("Val Range",  Range(0,1))     = 0.35
        _StepSize       ("Step Size (stride)", Float)  = 1
        _CropMaskTex    ("Crop Mask",  2D)             = "white" {}
        _GreenMaskTex   ("Green Mask", 2D)             = "black" {}
        _TransparentBackground ("Transparent BG", Float) = 1
        _SecondTex      ("Second Mask (MIN_COMBINE)", 2D) = "white" {}
        _HandMaskTex    ("Hand Mask",  2D)             = "black" {}
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // Pass 0: KEY_MASK — カメラ映像からHSV緑マスク（R=1:緑, R=0:非緑）
        Pass
        {
            Name "KEY_MASK"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _KeyColor;
            float  _HueRange;
            float  _SatRange;
            float  _ValRange;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0*d + e)), d / (q.x + e), q.x);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 col    = tex2D(_MainTex, i.uv).rgb;
                float3 hsv    = RGBtoHSV(col);
                float3 keyHSV = RGBtoHSV(_KeyColor.rgb);
                float  hDiff  = min(abs(hsv.x - keyHSV.x), 1.0 - abs(hsv.x - keyHSV.x));
                float  isGreen = (hDiff <= _HueRange &&
                                  abs(hsv.y - keyHSV.y) <= _SatRange &&
                                  abs(hsv.z - keyHSV.z) <= _ValRange) ? 1.0 : 0.0;
                return fixed4(isGreen, isGreen, isGreen, 1);
            }
            ENDCG
        }

        // Pass 1: DILATE_DOWN — -y方向サンプル（ストライド=_StepSize）
        // 緑信号を下向きに伝播: 各列で「上方向に緑が存在するか」を表すマスクを作成
        Pass
        {
            Name "DILATE_DOWN"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float  _StepSize;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float dy = _MainTex_TexelSize.y * _StepSize;
                // -yサンプル: 上にある緑信号を現在ピクセルへ引き下げる
                float v = max(tex2D(_MainTex, i.uv).r,
                              tex2D(_MainTex, i.uv + float2(0, dy)).r);
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }

        // Pass 2: COMPOSITE — cropMask × (1-greenMask) でコンポジット
        // cropMask=1: 布の上端より下のピクセル
        // greenMask=1: 緑ピクセル（布自体を除去）
        // visible = cropMask × (1-greenMask) = 布上端より下かつ非緑（食器・テーブル等）
        Pass
        {
            Name "COMPOSITE"
            Blend One Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _CropMaskTex;
            sampler2D _GreenMaskTex;
            sampler2D _HandMaskTex;
            float     _TransparentBackground;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 src      = tex2D(_MainTex, i.uv);
                float  crop     = smoothstep(0.4, 0.6, tex2D(_CropMaskTex,  i.uv).r);
                float  isGreen  = smoothstep(0.4, 0.6, tex2D(_GreenMaskTex, i.uv).r);
                float  handMask = tex2D(_HandMaskTex, i.uv).r;
                float  visible  = max(crop * (1.0 - isGreen), handMask);
                if (_TransparentBackground > 0.5)
                    return fixed4(src.rgb, visible);
                else
                    return fixed4(src.rgb * visible, 1.0);
            }
            ENDCG
        }

        // Pass 3: DILATE_X_POS — +x方向サンプル: 右側に緑があるかを表すマスク（現行コントローラでは未使用）
        Pass
        {
            Name "DILATE_X_POS"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float  _StepSize;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float dx = _MainTex_TexelSize.x * _StepSize;
                float v = max(tex2D(_MainTex, i.uv).r,
                              tex2D(_MainTex, i.uv + float2(dx, 0)).r);
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }

        // Pass 4: DILATE_X_NEG — -x方向サンプル: 左側に緑があるかを表すマスク（現行コントローラでは未使用）
        Pass
        {
            Name "DILATE_X_NEG"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float  _StepSize;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float dx = _MainTex_TexelSize.x * _StepSize;
                float v = max(tex2D(_MainTex, i.uv).r,
                              tex2D(_MainTex, i.uv + float2(-dx, 0)).r);
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }

        // Pass 5: DILATE_Y_NEG — -y方向サンプル: 下側に緑があるかを表すマスク（現行コントローラでは未使用）
        Pass
        {
            Name "DILATE_Y_NEG"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float  _StepSize;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float dy = _MainTex_TexelSize.y * _StepSize;
                float v = max(tex2D(_MainTex, i.uv).r,
                              tex2D(_MainTex, i.uv + float2(0, -dy)).r);
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }

        // Pass 6: MIN_COMBINE — min(_MainTex, _SecondTex)（現行コントローラでは未使用）
        Pass
        {
            Name "MIN_COMBINE"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _SecondTex;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float v = min(tex2D(_MainTex, i.uv).r, tex2D(_SecondTex, i.uv).r);
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }

        // Pass 7: CHROMA_NORMAL — 指定色を透過（通常クロマキー）
        Pass
        {
            Name "CHROMA_NORMAL"
            Blend One Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _KeyColor;
            float  _HueRange;
            float  _SatRange;
            float  _ValRange;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0*d + e)), d / (q.x + e), q.x);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col    = tex2D(_MainTex, i.uv);
                float3 hsv    = RGBtoHSV(col.rgb);
                float3 keyHSV = RGBtoHSV(_KeyColor.rgb);
                float  hDiff  = min(abs(hsv.x - keyHSV.x), 1.0 - abs(hsv.x - keyHSV.x));
                float  isKey  = (hDiff <= _HueRange &&
                                 abs(hsv.y - keyHSV.y) <= _SatRange &&
                                 abs(hsv.z - keyHSV.z) <= _ValRange) ? 1.0 : 0.0;
                return fixed4(col.rgb, 1.0 - isKey);  // 一致 → 透過
            }
            ENDCG
        }

        // Pass 8: CHROMA_INVERSE — 指定色のみ表示（インバースクロマキー）
        Pass
        {
            Name "CHROMA_INVERSE"
            Blend One Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _KeyColor;
            float  _HueRange;
            float  _SatRange;
            float  _ValRange;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0*d + e)), d / (q.x + e), q.x);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col    = tex2D(_MainTex, i.uv);
                float3 hsv    = RGBtoHSV(col.rgb);
                float3 keyHSV = RGBtoHSV(_KeyColor.rgb);
                float  hDiff  = min(abs(hsv.x - keyHSV.x), 1.0 - abs(hsv.x - keyHSV.x));
                float  isKey  = (hDiff <= _HueRange &&
                                 abs(hsv.y - keyHSV.y) <= _SatRange &&
                                 abs(hsv.z - keyHSV.z) <= _ValRange) ? 1.0 : 0.0;
                return fixed4(col.rgb, isKey);  // 一致 → 表示
            }
            ENDCG
        }

        // Pass 9: HAND_DEBUG — ハンドマスク領域のみ表示（デバッグ用）
        Pass
        {
            Name "HAND_DEBUG"
            Blend One Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _HandMaskTex;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 src      = tex2D(_MainTex, i.uv);
                float  handMask = tex2D(_HandMaskTex, i.uv).r;
                return fixed4(src.rgb, handMask);
            }
            ENDCG
        }
    }
}
