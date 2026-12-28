Shader "Game/GroundBiomes"
{
    Properties
    {
        _BiomeId ("Biome Id Map", 2D) = "black" {}
        _Ground ("Ground Array", 2DArray) = "" {}
        _TileKm ("Tile size (km)", Float) = 40
        _BlendWarp ("Border warp", Float) = 1.5
        _Variation ("Variation", Range(0, 0.4)) = 0.15
        _SnowBright ("Snow brightness", Range(0.6, 1.4)) = 1.05
        _WaterColor ("Water", Color) = (0.17, 0.24, 0.29, 1)
        _WaterDeep ("Water deep", Color) = (0.10, 0.15, 0.20, 1)
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _BeachColor ("Beach color", Color) = (0.74, 0.66, 0.51, 1)
        _BeachAmount ("Beach amount", Range(0, 1)) = 0.9
        _BeachKm ("Beach width (km)", Range(0, 8)) = 1.5
        _ShallowColor ("Shallow water", Color) = (0.30, 0.42, 0.44, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma require 2darray
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BiomeId);
            TEXTURE2D_ARRAY(_Ground);
            SAMPLER(sampler_Ground);

            CBUFFER_START(UnityPerMaterial)
                float4 _BiomeId_ST;
                float4 _BiomeId_TexelSize;
                float _TileKm;
                float _BlendWarp;
                float _Variation;
                float _SnowBright;
                float4 _WaterColor;
                float4 _WaterDeep;
                float4 _Tint;
                float4 _BeachColor;
                float4 _ShallowColor;
                float _BeachAmount;
                float _BeachKm;
            CBUFFER_END

            // SeasonSystem beradi
            float _SnowDay;
            float _SnowLatMin;
            float _SnowLatFull;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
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

            // vnoise bilan bir xil qiymat (x) va uning qiyaligi (yz): qirg'oqqacha masofani aniq o'lchash uchun
            float3 vnoiseD(float2 p)
            {
                float2 i = floor(p);
                float2 f = p - i;
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 du = 6.0 * f * (1.0 - f);
                float k = a - b - c + d;
                return float3(a + (b - a) * u.x + (c - a) * u.y + k * u.x * u.y,
                              du * float2(b - a + k * u.y, c - a + k * u.x));
            }

            // x = biom (0..8), y = quruqlikmi, z = balandlik (m), w = radioaktivmi
            float4 BiomeAt(int2 t)
            {
                int W = (int)_BiomeId_TexelSize.z;
                int H = (int)_BiomeId_TexelSize.w;
                t.x = ((t.x % W) + W) % W;
                t.y = clamp(t.y, 0, H - 1);
                float4 c = LOAD_TEXTURE2D(_BiomeId, t);
                float land = c.a > 0.5 ? 1.0 : 0.0;
                float id = floor(c.r * 255.0 / 16.0 + 0.001);
                float rad = c.b > 0.002 ? 1.0 : 0.0;
                return float4(clamp(id, 0, 8), land, c.g * 6400.0, rad);
            }

            // radioaktiv tekstura: tog' va muz -> tosh, botqoq -> zaharli botqoq, o'rmon va tundra -> kul, qolgani -> zang
            float RadSlice(float id)
            {
                if (id < 1.5) return 12.0;
                if (abs(id - 3.0) < 0.5) return 11.0;
                if (abs(id - 2.0) < 0.5 || abs(id - 4.0) < 0.5) return 10.0;
                return 9.0;
            }

            // SeasonSystem.SnowAt bilan bir xil hisob
            float SnowAt(float lat, float elev, float id)
            {
                if (id < 0.5) return 1.0;
                float alat = abs(lat);
                float d = lat < 0 ? fmod(_SnowDay + 182.5, 365.0) : _SnowDay;
                float t = d < 200.0 ? d + 365.0 : d;
                float mountain = saturate((t - 304.0) / 30.0) * (1.0 - saturate((t - 455.0) / 30.0));
                float shift = clamp((55.0 - alat) * 1.5, -30.0, 20.0);
                float low = saturate((t - (334.0 + shift)) / 30.0) * (1.0 - saturate((t - (424.0 - shift)) / 30.0));
                float lowAllow = smoothstep(_SnowLatMin, _SnowLatFull, alat);
                float isMt = (abs(id - 1.0) < 0.5 || elev > 1800.0) ? 1.0 : 0.0;
                float mAllow = isMt * (alat > 25.0 ? 1.0 : smoothstep(3000.0, 4500.0, elev));
                return max(mountain * mAllow, low * lowAllow);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float lat = i.uv.y * 180.0 - 90.0;

                // chegaralarni egri-bugri qilish
                float2 texel = i.uv * _BiomeId_TexelSize.zw;
                float2 wp = texel * 0.35;
                float3 nx = vnoiseD(wp), ny = vnoiseD(wp + 17.3);
                float3 mx = vnoiseD(wp * 4.0), my = vnoiseD(wp * 4.0 + 5.1);
                texel += (float2(nx.x, ny.x) - 0.5) * 2.0 * _BlendWarp;
                texel += (float2(mx.x, my.x) - 0.5) * 0.6 * _BlendWarp;
                // egri-bugrilik joyni qancha cho'zgani
                float2 dtx = float2(1, 0) + 0.35 * _BlendWarp * (nx.yz * 2.0 + mx.yz * 2.4);
                float2 dty = float2(0, 1) + 0.35 * _BlendWarp * (ny.yz * 2.0 + my.yz * 2.4);

                // radioaktiv zona chegarasi keskin: eng yaqin katakka qarab
                float radHere = BiomeAt((int2)floor(texel)).w;

                float2 p = texel - 0.5;
                int2 b = (int2)floor(p);
                float2 f = p - floor(p);

                float2 tuv = i.uv * float2(360.0 * 111.0 / _TileKm, 180.0 * 111.0 / _TileKm);
                float2 tuv2 = float2(tuv.y, -tuv.x) * 0.43 + 0.37;
                float mixN = smoothstep(0.3, 0.7, vnoise(tuv * 0.15)) * 0.5;

                float3 col = 0;
                float wsum = 0;
                float snow = 0;
                float4 lnd = 0;     // to'rtta qo'shni katak quruqlikmi
                [unroll]
                for (int k = 0; k < 4; k++)
                {
                    int2 o = int2(k & 1, k >> 1);
                    float w = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y);
                    float4 bl = BiomeAt(b + o);
                    float slice = radHere > 0.5 ? RadSlice(bl.x) : bl.x;
                    float3 c1 = SAMPLE_TEXTURE2D_ARRAY(_Ground, sampler_Ground, tuv, slice).rgb;
                    float3 c2 = SAMPLE_TEXTURE2D_ARRAY(_Ground, sampler_Ground, tuv2, slice).rgb;
                    float lw = w * bl.y;
                    lnd[k] = bl.y;
                    col += lerp(c1, c2, mixN) * lw;
                    // botqoq yeri qor bilan qoplanmaydi (ustidagi qamish va daraxtlarni esa qor bosadi)
                    snow += (abs(bl.x - 3.0) < 0.5 ? 0.0 : SnowAt(lat, bl.z, bl.x)) * lw;
                    wsum += lw;
                }
                                               float inv = 1.0 / max(wsum, 1e-4);
                float3 landCol = col * inv;
                snow *= inv;
                landCol *= lerp(1.0 - _Variation, 1.0 + _Variation * 0.5, vnoise(i.uv * 900.0));

                // qirg'oq chizig'igacha masofa, km: quruqlikda musbat, suvda manfiy
                float texelKm = 180.0 * 111.0 / _BiomeId_TexelSize.w;
                float2 slope = lerp(lnd[1] - lnd[0], lnd[3] - lnd[2], f.y) * dtx + lerp(lnd[2] - lnd[0], lnd[3] - lnd[1], f.x) * dty;
                float shore = (wsum - 0.45) / max(length(slope) / texelKm, 0.02);
                float pxKm = max(fwidth(i.uv.y) * 180.0 * 111.0, 0.001);    // bitta ekran pikseli necha km

                // sohil: suv bo'yida ochiq qum yo'lagi, quruqlik tomoni notekis, suv tomoni nam
                float2 km = i.uv * float2(360.0 * 111.0, 180.0 * 111.0);
                float rag = (vnoise(fmod(km * 0.55, 509.0)) - 0.5) * 0.65 + (vnoise(fmod(km * 2.3, 509.0)) - 0.5) * 0.35;
                float wide = max(_BeachKm, 1.2 * pxKm) + rag * _BeachKm * 0.9;
                float soft = max(0.3 * _BeachKm, 0.8 * pxKm);
                float beach = (1.0 - smoothstep(wide - soft, wide + soft * 0.6, shore)) * _BeachAmount * (pxKm < 1.0 ? 1.0 : 0.83);
                float grain = dot(SAMPLE_TEXTURE2D_ARRAY(_Ground, sampler_Ground, tuv, 8).rgb, float3(0.3, 0.59, 0.11));
                float3 sand = _BeachColor.rgb * (0.6 + 0.55 * grain) * (1.0 - 0.25 * (1.0 - smoothstep(0.05, 0.45, shore)));
                landCol = lerp(landCol, sand, beach * step(0.001, _BeachKm));

                // qor: dog'-dog' tushadi, miqdor oshgani sari yoyiladi
                float n = vnoise(tuv * 0.25) * 0.65 + vnoise(tuv * 1.9) * 0.35;
                float snowMask = saturate((snow * 1.25 - n) / 0.12);
                float3 iceCol = SAMPLE_TEXTURE2D_ARRAY(_Ground, sampler_Ground, tuv2, 0).rgb;
                float landLum = dot(landCol, float3(0.3, 0.59, 0.11));
                float3 snowCol = iceCol * _SnowBright * (0.8 + 0.5 * landLum);   // yer relyefi qor ostidan ham sezilsin
                landCol = lerp(landCol, snowCol, snowMask * 0.92);

                float3 water = lerp(_WaterDeep.rgb, _WaterColor.rgb, vnoise(i.uv * 400.0));
                water = lerp(water, _ShallowColor.rgb, smoothstep(-1.6, 0.0, shore + rag * 0.5) * 0.38 * step(pxKm, 2.0));    // sayoz suv
                float edgeKm = max(0.1, pxKm);
                float3 final = lerp(water, landCol, smoothstep(-edgeKm, edgeKm, shore));
                return float4(final * _Tint.rgb, 1);
            }
            ENDHLSL
        }
    }
}