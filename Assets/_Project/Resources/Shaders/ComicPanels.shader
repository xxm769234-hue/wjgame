// C 档转场「漫画格」v2：旧画面被一刀斜切成 3 格大漫画格。
// 每格先像纸片一样微微抬起（缩小、出现墨线描边和网点阴影），再带一点旋转甩出画面；
// 下面的新界面从轻微压暗中亮起。开始时画面上没有任何线条，分镜线随格子抬起才出现。
// _P0~_P2：各格 (位移x, 位移y, 旋转弧度, 缩放)；_Lift：(格0抬起, 格1抬起, 格2抬起, 新界面压暗)。
Shader "ShuYu/UI/ComicPanels"
{
    Properties
    {
        [PerRendererData] _MainTex ("Snapshot", 2D) = "white" {}
        _Aspect ("Aspect", Float) = 1.7777
        _P0 ("Panel 0", Vector) = (0, 0, 0, 1)
        _P1 ("Panel 1", Vector) = (0, 0, 0, 1)
        _P2 ("Panel 2", Vector) = (0, 0, 0, 1)
        _Lift ("Lift", Vector) = (0, 0, 0, 0)
        _Ink ("Ink", Color) = (0.12, 0.09, 0.08, 1)
        _Paper ("Paper Rim", Color) = (0.99, 0.97, 0.92, 1)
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
            float _Aspect;
            float4 _P0, _P1, _P2, _Lift, _Ink, _Paper;

            // 一刀从右上斜劈到左下，右侧再横切一刀；顺时针
            static const float2 PANELS[12] =
            {
                float2(0.000, 1.00), float2(0.580, 1.00), float2(0.380, 0.00), float2(0.000, 0.00),
                float2(0.580, 1.00), float2(1.000, 1.00), float2(1.000, 0.56), float2(0.484, 0.52),
                float2(0.484, 0.52), float2(1.000, 0.56), float2(1.000, 0.00), float2(0.380, 0.00),
            };
            static const float2 CENTERS[3] = { float2(0.24, 0.50), float2(0.76, 0.77), float2(0.72, 0.27) };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // 截图是 sRGB 字节存进线性贴图：线性色彩空间下要先还原，否则整张图会发灰发白
            fixed3 Snap (float2 uv)
            {
                fixed3 c = tex2D(_MainTex, uv).rgb;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                c = GammaToLinearSpace(c);
            #endif
                return c;
            }

            float4 Panel (int i) { return i == 0 ? _P0 : i == 1 ? _P1 : _P2; }
            float LiftOf (int i) { return i == 0 ? _Lift.x : i == 1 ? _Lift.y : _Lift.z; }

            // 屏幕点 → 该格在原截图中的对应点（逆变换），返回原图 uv
            float2 ToSource (float2 uv, int i, float2 extra)
            {
                float4 t = Panel(i);
                float2 a = float2(uv.x * _Aspect, uv.y);
                float2 c = CENTERS[i] * float2(_Aspect, 1);
                float2 q = a - c - float2(t.x * _Aspect, t.y) - extra;
                float s = sin(-t.z), co = cos(-t.z);
                q = float2(q.x * co - q.y * s, q.x * s + q.y * co) / max(0.01, t.w);
                q += c;
                return float2(q.x / _Aspect, q.y);
            }

            // 点到第 i 格边界的最小有符号距离（单位：画面高度；>0 在格内）
            float PanelDist (float2 uv, int i)
            {
                float2 p = uv * float2(_Aspect, 1);
                float d = 1e5;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float2 a = PANELS[i * 4 + k] * float2(_Aspect, 1);
                    float2 b = PANELS[i * 4 + (k + 1) % 4] * float2(_Aspect, 1);
                    float2 e = b - a;
                    d = min(d, dot(p - a, normalize(float2(e.y, -e.x))));
                }
                return d;
            }

            // 漫画网点：45° 旋转的圆点阵
            float Halftone (float2 uv)
            {
                float2 p = float2(uv.x * _Aspect, uv.y) / 0.0085;
                p = float2(p.x + p.y, p.y - p.x) * 0.7071;
                return step(length(frac(p) - 0.5), 0.30);
            }

            fixed4 frag (v2f input) : SV_Target
            {
                // 底层：新界面先轻微压暗，随转场亮起
                float4 acc = float4(0, 0, 0, 0);   // 预乘 alpha
                [unroll] for (int i = 0; i < 3; i++)
                {
                    float lift = LiftOf(i);
                    // 网点阴影：抬得越高越往右下偏
                    float2 ps = ToSource(input.uv, i, float2(0.016, -0.024) * lift);
                    if (lift > 0.001 && PanelDist(ps, i) > 0)
                    {
                        float sa = 0.38 * lift * Halftone(input.uv);
                        acc = float4(acc.rgb * (1 - sa), sa + acc.a * (1 - sa));
                    }
                    float2 p = ToSource(input.uv, i, float2(0, 0));
                    float d = PanelDist(p, i);
                    if (d > 0)
                    {
                        // 描边随抬起出现：外圈纸白，内圈粗墨线
                        float rim = 0.006 * lift, ink = 0.0055 * lift;
                        fixed3 c = d < rim ? _Paper.rgb : d < rim + ink ? _Ink.rgb : Snap(p);
                        acc = float4(c, 1);
                    }
                }
                return acc.a > 0.0001 ? fixed4(acc.rgb / acc.a, acc.a) : fixed4(0, 0, 0, 0);
            }
            ENDCG
        }
    }
}
