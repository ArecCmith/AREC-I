Shader "Game/BiomeBlend"
{
    Properties
    {
        _BiomeMap ("Biome Map (weights)", 2D) = "black" {}
        _LandMap  ("Land Map", 2D) = "white" {}

        _D_Base   ("Desert Base",  Color) = (0.84, 0.74, 0.49, 1)
        _D_Dark   ("Desert Dark",  Color) = (0.74, 0.62, 0.39, 1)
        _D_Light  ("Desert Light", Color) = (0.92, 0.84, 0.62, 1)
        _D_Params ("Desert: BigFreq, FineFreq, FineAmount, Contrast", Vector) = (0.6, 12, 0.35, 1.5)

        _S_Base   ("Steppe Base",  Color) = (0.62, 0.64, 0.35, 1)
        _S_Dark   ("Steppe Dark",  Color) = (0.52, 0.54, 0.30, 1)
        _S_Light  ("Steppe Light", Color) = (0.72, 0.70, 0.42, 1)
        _S_Params ("Steppe: BigFreq, FineFreq, FineAmount, Contrast", Vector) = (0.75, 15, 0.45, 1.6)

        _F_Base   ("Forest Base",  Color) = (0.25, 0.42, 0.22, 1)
        _F_Dark   ("Forest Dark",  Color) = (0.17, 0.32, 0.16, 1)
        _F_Light  ("Forest Light", Color) = (0.33, 0.50, 0.27, 1)
        _F_Params ("Forest: BigFreq, FineFreq, FineAmount, Contrast", Vector) = (0.8, 18, 0.5, 1.8)

        _T_Base   ("Tundra Base",  Color) = (0.55, 0.57, 0.48, 1)
        _T_Dark   ("Tundra Dark",  Color) = (0.45, 0.48, 0.40, 1)
        _T_Light  ("Tundra Light", Color) = (0.65, 0.66, 0.56, 1)
        _T_Params ("Tundra: BigFreq, FineFreq, FineAmount, Contrast", Vector) = (0.7, 14, 0.4, 1.4)

        _I_Base   ("Ice Base",  Color) = (0.90, 0.93, 0.96, 1)
        _I_Dark   ("Ice Dark",  Color) = (0.80, 0.85, 0.90, 1)
        _I_Light  ("Ice Light", Color) = (0.97, 0.98, 1.00, 1)
        _I_Params ("Ice: BigFreq, FineFreq, FineAmount, Contrast", Vector) = (0.5, 10, 0.25, 1.2)

        _BiomeWarp  ("Biome Border Warp", Range(0, 0.02)) = 0.006
        _BiomeSharp ("Biome Border Sharpness", Range(1, 6)) = 2.5

        _SeaDeep       ("Sea Deep",    Color) = (0.17, 0.33, 0.46, 1)
        _SeaShallow    ("Sea Shallow", Color) = (0.28, 0.50, 0.62, 1)
        _CoastColor    ("Coast Color", Color) = (0.40, 0.34, 0.22, 1)
        _ShoreWidth    ("Shore Width (uv)", Range(0.0005, 0.02)) = 0.004
        _CoastStrength ("Coast Strength", Range(0, 1)) = 0.45
        _CoastRagged   ("Coast Raggedness", Range(0, 0.5)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _BiomeMap;
            sampler2D _LandMap;
            float4 _D_Base, _D_Dark, _D_Light, _D_Params;
            float4 _S_Base, _S_Dark, _S_Light, _S_Params;
            float4 _F_Base, _F_Dark, _F_Light, _F_Params;
            float4 _T_Base, _T_Dark, _T_Light, _T_Params;
            float4 _I_Base, _I_Dark, _I_Light, _I_Params;
            float _BiomeWarp, _BiomeSharp;
            float4 _SeaDeep, _SeaShallow, _CoastColor;
            float _ShoreWidth, _CoastStrength, _CoastRagged;

            static const float2 dirs[8] = {
                float2(1, 0), float2(0.7071, 0.7071), float2(0, 1), float2(-0.7071, 0.7071),
                float2(-1, 0), float2(-0.7071, -0.7071), float2(0, -1), float2(0.7071, -0.7071)
            };

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 wpos : TEXCOORD1; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float3 biomeColor(float2 p, float3 baseC, float3 darkC, float3 lightC, float4 prm)
            {
                float big = vnoise(p * prm.x) * 0.65 + vnoise(p * prm.x * 2.7 + 17.3) * 0.35;
                float fine = vnoise(p * prm.y);
                float t = lerp(big, fine, prm.z);
                t = saturate((t - 0.5) * prm.w + 0.5);
                return t < 0.5 ? lerp(darkC, baseC, t * 2.0)
                               : lerp(baseC, lightC, (t - 0.5) * 2.0);
            }

            float3 landColor(float2 p, float2 uv)
            {
                // chegaralarni noto'g'ri chiziqli qilish
                float2 warp = (float2(vnoise(p * 3.0), vnoise(p * 3.0 + 50.0)) - 0.5) * _BiomeWarp;
                float4 w4 = tex2Dlod(_BiomeMap, float4(uv + warp, 0, 0));
                float wI = saturate(1.0 - (w4.r + w4.g + w4.b + w4.a));

                float4 s = pow(w4, _BiomeSharp);
                float sI = pow(wI, _BiomeSharp);
                float tot = s.r + s.g + s.b + s.a + sI + 1e-5;
                s /= tot;
                sI /= tot;

                float3 col = float3(0, 0, 0);
                float used = 0.0;
                if (s.r > 0.01) { col += s.r * biomeColor(p,          _D_Base.rgb, _D_Dark.rgb, _D_Light.rgb, _D_Params); used += s.r; }
                if (s.g > 0.01) { col += s.g * biomeColor(p + 31.0,   _S_Base.rgb, _S_Dark.rgb, _S_Light.rgb, _S_Params); used += s.g; }
                if (s.b > 0.01) { col += s.b * biomeColor(p + 67.0,   _F_Base.rgb, _F_Dark.rgb, _F_Light.rgb, _F_Params); used += s.b; }
                if (s.a > 0.01) { col += s.a * biomeColor(p + 101.0,  _T_Base.rgb, _T_Dark.rgb, _T_Light.rgb, _T_Params); used += s.a; }
                if (sI  > 0.01) { col += sI  * biomeColor(p + 149.0,  _I_Base.rgb, _I_Dark.rgb, _I_Light.rgb, _I_Params); used += sI; }
                return col / max(used, 1e-4);
            }

            float4 frag(v2f i) : SV_Target
            {
                // quruqlik yoki dengiz
                float land = tex2D(_LandMap, i.uv).r;
                float rag = (vnoise(i.wpos * 4.0) * 0.65 + vnoise(i.wpos * 11.0) * 0.35 - 0.5) * _CoastRagged;
                float isLand = smoothstep(0.46, 0.54, land + rag);

                // atrofdagi quruqlik ulushi (qirg'oqqa yaqinlik)
                float2 r = float2(_ShoreWidth * 0.5, _ShoreWidth);
                float nearLand = land;
                [unroll] for (int k = 0; k < 8; k++)
                    nearLand += tex2D(_LandMap, i.uv + dirs[k] * r).r;
                nearLand /= 9.0;

                float3 landCol = float3(0, 0, 0);
                if (isLand > 0.001)
                {
                    landCol = landColor(i.wpos, i.uv);
                    float coastEdge = smoothstep(0.15, 0.6, 1.0 - nearLand) * _CoastStrength;
                    landCol = lerp(landCol, _CoastColor.rgb, coastEdge);
                }

                // dengiz: chuqur ko'k, qirg'oqqa yaqin ochroq
                float sn = vnoise(i.wpos * 0.6) * 0.6 + vnoise(i.wpos * 2.2) * 0.4;
                float3 sea = lerp(_SeaDeep.rgb, _SeaShallow.rgb, sn * 0.35);
                sea = lerp(sea, _SeaShallow.rgb, saturate(nearLand * 1.8));

                return float4(lerp(sea, landCol, isLand), 1.0);
            }
            ENDCG
        }
    }
}