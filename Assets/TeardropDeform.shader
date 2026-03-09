Shader "Custom/TeardropDeform_Unlit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}

        _DirWorld ("Direction (World)", Vector) = (0,0,1,0)

        _Stretch ("Stretch", Range(0, 2)) = 0.8
        _TipScale ("Tip Radius Scale", Range(0.05, 1)) = 0.25
        _Sharpness ("Sharpness", Range(0.5, 8)) = 3.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;

            float4 _DirWorld;
            float _Stretch;
            float _TipScale;
            float _Sharpness;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;

                // Unity 內建 Sphere（GameObject > 3D Object > Sphere）
                // mesh 通常是以物件原點為中心，半徑約 0.5（local space）
                const float r = 0.5;

                float3 p = v.vertex.xyz;

                // 把世界方向轉成物件(local)方向
                float3 dirObj = mul((float3x3)unity_WorldToObject, normalize(_DirWorld.xyz));
                dirObj = normalize(dirObj);

                // s：頂點沿 dir 的前後位置（約落在 [-r, r]）
                float s = dot(p, dirObj);

                // t：0=尾端(-r)，1=尖端(+r)
                float t = saturate((s / r + 1.0) * 0.5);

                // 讓尖端附近變形更集中：t^sharpness
                float tipMask = pow(t, _Sharpness);

                // 徑向分量（垂直於方向的部分）縮小 → 形成「收尖」
                float3 radial = p - dirObj * s;
                float radialScale = lerp(1.0, _TipScale, tipMask);
                radial *= radialScale;

                // 沿方向拉長：越靠尖端越往前推
                float3 along = dirObj * (s + _Stretch * tipMask);

                float3 p2 = radial + along;

                o.vertex = UnityObjectToClipPos(float4(p2, 1.0));
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                return tex * _Color;
            }
            ENDCG
        }
    }
}
