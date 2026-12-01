// 翻页转场：把旧页面截图当作一张纸，沿折线卷过一个圆柱翻走，露出下面的新页面。
// _Fold：折线位置（沿翻页方向的距离，单位为画面高度）；从页外逐渐减小，纸张随之卷起翻走。
// 纸背显示米色纸张与透过来的淡墨（旧画面的镜像），卷曲处有明暗与高光，新页面上有纸张投影。
Shader "ShuYu/UI/PageCurl"
{
    Properties
    {
        [PerRendererData] _MainTex ("Page", 2D) = "white" {}
        _Fold ("Fold", Float) = 2
        _Radius ("Curl Radius", Float) = 0.12
        _Aspect ("Aspect", Float) = 1.7777
        _Dir ("Turn Direction", Vector) = (0.94, -0.34, 0, 0)
        _PaperColor ("Paper Back", Color) = (0.95, 0.91, 0.82, 1)
        _InkThrough ("Ink Show-through", Range(0, 1)) = 0.22
        _ShadowStrength ("Shadow", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            sampler2D _MainTex;
            float _Fold, _Radius, _Aspect, _InkThrough, _ShadowStrength;
            float4 _Dir, _PaperColor;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            bool Inside (float2 p)
            {
                return p.x >= 0 && p.x <= _Aspect && p.y >= 0 && p.y <= 1;
            }

            fixed3 Front (float2 p)
            {
                // 截图是 sRGB 字节存进线性贴图：线性色彩空间下要先还原，否则整页发灰
                fixed3 c = tex2D(_MainTex, float2(p.x / _Aspect, p.y)).rgb;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                c = GammaToLinearSpace(c);
            #endif
                return c;
            }

            fixed3 Back (float2 p, float shade)
            {
                fixed3 ink = Front(p);
                float lum = LinearToGammaSpace(ink).g * 0.6 + dot(LinearToGammaSpace(ink), float3(0.12, 0.2, 0.08));
                fixed3 paper = _PaperColor.rgb * lerp(1.0, lum * 0.6 + 0.4, _InkThrough);
                return paper * shade;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                const float PI = 3.14159265;
                float2 q = float2(i.uv.x * _Aspect, i.uv.y);
                float2 D = normalize(_Dir.xy);
                float r = _Radius;
                float f = _Fold;
                float s = dot(q, D);

                if (s < f)
                {
                    // 最上层：已经翻过来平铺的纸背
                    float s0 = 2.0 * f + PI * r - s;
                    float2 p0 = q + (s0 - s) * D;
                    if (Inside(p0))
                    {
                        float near = saturate((f - s) / (r * 1.5));
                        return fixed4(Back(p0, lerp(0.82, 1.0, near)), 1);
                    }
                    // 还没卷起的旧页面；靠近折线处有一点卷起纸张的阴影
                    float shadow = 1.0 - 0.18 * exp(-(f - s) / (r * 0.6));
                    return fixed4(Front(q) * shadow, 1);
                }

                if (s <= f + r)
                {
                    float a = asin(saturate((s - f) / r));
                    // 圆柱上半圈：朝向观察者的纸背
                    float2 pTop = q + (f + (PI - a) * r - s) * D;
                    if (Inside(pTop))
                    {
                        float shade = 0.72 + 0.28 * sin(a);
                        return fixed4(Back(pTop, shade), 1);
                    }
                    // 圆柱下半圈：卷起的正面，越接近顶端越暗，顶端有一道高光
                    float2 pBot = q + (f + a * r - s) * D;
                    if (Inside(pBot))
                    {
                        float shade = lerp(1.0, 0.55, a / (PI * 0.5));
                        float rim = smoothstep(0.85, 1.0, a / (PI * 0.5)) * 0.25;
                        return fixed4(Front(pBot) * shade + rim, 1);
                    }
                }

                // 纸已经离开的区域：透明露出新页面，靠近卷起处投下柔和阴影
                float2 pEdge = q + (f + PI * 0.5 * r - s) * D;
                float alpha = Inside(pEdge) ? _ShadowStrength * exp(-max(0.0, s - f - r) / (r * 0.7)) : 0.0;
                return fixed4(0, 0, 0, alpha);
            }
            ENDCG
        }
    }
}
