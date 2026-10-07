Shader "UI/Default Always On Top"
{
    // AlwaysOnTopCanvas が Canvas 配下の Graphic に割り当てる Built-in UI 用シェーダ。
    // ZTest を行わず、_EyeFilter=-1 は両眼、0 は左眼、1 は右眼だけに描画する。
    // 片眼判定は Single Pass Instanced / Multiview の unity_StereoEyeIndex を使う。
    // 非ステレオのバリアントでは _EyeFilter に関係なく描画する。
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _EyeFilter ("Eye Filter", Float) = -1
    }

    SubShader
    {
        Tags
        {
            "Queue"="Overlay"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float _EyeFilter;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                // unity_StereoEyeIndex はステレオ描画のバリアントでしか定義されない
                #if defined(USING_STEREO_MATRICES)
                if (_EyeFilter >= 0.0 && abs(_EyeFilter - (float)unity_StereoEyeIndex) > 0.5)
                    o.vertex = float4(2.0, 2.0, 2.0, 1.0);
                #endif
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // フォントなどアルファのみのテクスチャは RGB が 0 で返るため、UI が渡す加算値で白にする（UI/Default と同じ）
                fixed4 col = (tex2D(_MainTex, i.texcoord) + _TextureSampleAdd) * i.color;
                return col;
            }
            ENDCG
        }
    }
}
