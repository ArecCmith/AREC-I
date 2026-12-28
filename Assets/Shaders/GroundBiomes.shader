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

            #ifndef SAMPLE_TEXTURE2D_ARRAY_GRAD
            #define SAMPLE_TEXTURE2D_ARRAY_GRAD(tex, smp, uv, idx, dx, dy) tex.SampleGrad(smp, float3(uv, idx), dx, dy)
            #endif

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

            // 6 ta biom: dasht 1-2, o'rmon 3-4, botqoqlik 5-6, radioaktivlari 9-10, 11-12, 13-14.
            // Har birining ikkita rasmi bor, ikkinchisi = birinchisi + 1. 0 = qor, 8 = sohil qumi.
            // Xaritadagi eski raqamlar: 2 o'rmon, 3 botqoq, 0 muz (doim qor ostida), qolgan hammasi dasht
            float GroundSlice(float id, float rad)
            {
                float s = abs(id - 2.0) < 0.5 ? 3.0 : abs(id - 3.0) < 0.5 ? 5.0 : 1.0;
                if (rad > 0.5) return s + 8.0;
                return id < 0.5 ? 0.0 : s;
            }

            // radioaktiv botqoqdagi skelet, bochka, qayiq va belgilar: 15-rasm 4x4 katak, har katakda bitta narsa.
            // Har biri butunligicha qo'yiladi; markazi radioaktiv botqoqda bo'lsagina chiqadi
            float4 Relics(float2 km, float2 dx, float2 dy)
            {
                const float cell = 6.0;      // km: bitta narsaga ajratilgan joy
                const float size = 5.0;      // km: rasmdagi bitta katak
                float2 g = km / cell;
                float row = floor(g.y);
                g.x += hash21(float2(fmod(row, 211.0), 3.7));
                float col = floor(g.x);
                float2 id = fmod(float2(col, row), 211.0);   // kichik sonlar: telefonda ham aniq hisoblanadi
                float4 h = float4(hash21(id + 0.5), hash21(id + 19.1), hash21(id + 47.7), hash21(id + 83.3));
                if (h.x > 0.8) return 0;
                float2 c = float2(col, row) + 0.5 + (h.yz - 0.5) * (1.0 - size / cell);
                float2 q = (g - c) * cell / size + 0.5;                 // 0..1 katak ichida
                if (q.x < 0.0 || q.y < 0.0 || q.x > 1.0 || q.y > 1.0) return 0;

                // markazi qaysi biomda
                float2 uv = (km + (c - g) * cell) / float2(360.0 * 111.0, 180.0 * 111.0);
                float2 t = uv * _BiomeId_TexelSize.zw;
                float2 wp = t * 0.35;
                t += (float2(vnoise(wp), vnoise(wp + 17.3)) - 0.5) * 2.0 * _BlendWarp;
                t += (float2(vnoise(wp * 4.0), vnoise(wp * 4.0 + 5.1)) - 0.5) * 0.6 * _BlendWarp;
                float4 m = BiomeAt((int2)floor(t));
                if (abs(m.x - 3.0) > 0.5 || m.y < 0.5 || m.w < 0.5) return 0;

                // uchdan ikki qismi skelet va kallalar (0..8), qolgani bochka, suyak uyumi, belgi, shina, qayiq (9..15)
                float pick = h.w < 0.66 ? floor(h.w / 0.66 * 8.99) : 9.0 + floor((h.w - 0.66) / 0.34 * 6.99);
                float2 a = (float2(fmod(pick, 4.0), floor(pick / 4.0)) + q) * 0.25;
                float k = 0.25 / size;
                return SAMPLE_TEXTURE2D_ARRAY_GRAD(_Ground, sampler_Ground, a, 15, dx * k, dy * k);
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
                float pxKm = max(fwidth(i.uv.y) * 180.0 * 111.0, 0.001);    // bitta ekran pikseli necha km
                float blur = clamp(log2(pxKm / 0.1) * 0.7, 0.0, 1.7);        // uzoqdan mayda naqsh silliqlanadi: katak-katak ko'rinmaydi
                float2 guv = tuv * 2.0;                                       // yer rasmi 20 km da takrorlanadi
// takror bilinmasligi uchun: xarita dog'larga bo'linadi, har dog'da rasm boshqa joyga surilgan
                float spots = (vnoise(tuv * 1.7 + 3.1) * 0.65 + vnoise(tuv * 4.3 + 11.0) * 0.35) * 14.0;
                float spotA = floor(spots), spotB = spotA + 1.0;
                float2 offA = float2(hash21(float2(spotA, 1.7)), hash21(float2(spotA, 8.3)));
                float2 offB = float2(hash21(float2(spotB, 1.7)), hash21(float2(spotB, 8.3)));
                float mixN = spots - spotA;
                float2 gx = ddx(guv) * exp2(blur), gy = ddy(guv) * exp2(blur);

                float3 col = 0;
                float wsum = 0;
                float snow = 0;
                float4 lnd = 0;     // to'rtta qo'shni katak quruqlikmi
                float4 swp = 0;     // to'rtta qo'shni katak botqoqmi
                float3 colS = 0;    // botqoqning o'z rangi
                float wS = 0;
                [unroll]
                for (int k = 0; k < 4; k++)
                {
                    int2 o = int2(k & 1, k >> 1);
                    float w = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y);
                    float4 bl = BiomeAt(b + o);
                    float slice = GroundSlice(bl.x, radHere);
                    float two = slice < 0.5 ? 0.0 : 1.0;
                    float3 c1 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Ground, sampler_Ground, guv + offA, slice + two * fmod(spotA, 2.0), gx, gy).rgb;
                    float3 c2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Ground, sampler_Ground, guv + offB, slice + two * fmod(spotB, 2.0), gx, gy).rgb;
                    float lw = w * bl.y;
                    lnd[k] = bl.y;
                    float isS = abs(bl.x - 3.0) < 0.5 ? 1.0 : 0.0;
                    swp[k] = isS * bl.y;
                    float3 cc = lerp(c1, c2, smoothstep(0.42, 0.58, mixN + dot(c2 - c1, float3(0.35, 0.35, 0.35)) * 0.9));   // ravshanroq narsa butun qoladi
                    col += cc * lw * (1.0 - isS);
                    colS += cc * lw * isS;
                    wS += lw * isS;
                    // botqoq yeri qor bilan qoplanmaydi (ustidagi qamish va daraxtlarni esa qor bosadi)
                    snow += (abs(bl.x - 3.0) < 0.5 ? 0.0 : SnowAt(lat, bl.z, bl.x)) * lw;
                    wsum += lw;
                }
                float inv = 1.0 / max(wsum, 1e-4);
                float wD = wsum - wS;       // botqoqdan boshqa quruqlik ulushi
                float texelKm = 180.0 * 111.0 / _BiomeId_TexelSize.w;
                float2 km = i.uv * float2(360.0 * 111.0, 180.0 * 111.0);
                float3 landCol = col / max(wD, 1e-4);
                if (wS > 1e-4)
                {
                    float3 swampCol = colS / wS;
                    // botqoq bilan quruqlik chegarasigacha masofa, km: quruqlikda musbat
                    float2 gs = lerp(swp[1] - swp[0], swp[3] - swp[2], f.y) * dtx + lerp(swp[2] - swp[0], swp[3] - swp[1], f.x) * dty;
                    float gl = length(gs);
                    float2 nrm = -gs / max(gl, 1e-4);                        // quruqlik tomonga
                    float bank = (0.5 - wS * inv) / max(gl / texelKm, 0.02);
                    bank += (vnoise(fmod(km * 0.35, 509.0)) - 0.5) * 2.2 + (vnoise(fmod(km * 1.3, 509.0)) - 0.5) * 0.9 + (vnoise(fmod(km * 5.0, 509.0)) - 0.5) * 0.22;
                    if (wD < 1e-4) bank = min(bank, -20.0);
                    float aa = max(0.02, pxKm);

                    // qirg'oq yoni: quruqlik suvdan baland, tuproqli yon bag'ri suvga tushadi (bizga qaragan tomoni kengroq)
                    float face = max(0.16 + 0.46 * saturate(nrm.y * 0.75 + 0.25), 1.2 * pxKm);
                    float down = saturate(-bank / face);                     // 0 = tepasi, 1 = suv yuzasi
                    float streak = vnoise(fmod(float2(km.x * 7.0, km.y * 2.2), 509.0)) * 0.6 + vnoise(fmod(km * 13.0, 509.0)) * 0.4;
                    float3 earth = lerp(float3(0.36, 0.265, 0.175), float3(0.15, 0.12, 0.075), down) * (0.62 + 0.7 * streak);

                    // suv: qirg'oq ostida to'q soya va nam chiziq
                    float off = -bank - face;                                // yon bag'irdan keyingi masofa
                    float shade = saturate(dot(nrm, float2(0.62, 0.62)) * 0.8 + 0.45);
                    swampCol *= 1.0 - 0.55 * shade * exp(-max(off, 0.0) / 0.28);
                    swampCol = lerp(swampCol, radHere > 0.5 ? float3(0.52, 0.27, 0.20) : float3(0.40, 0.44, 0.27), 0.30 * exp(-pow((off - 0.10) / 0.035, 2.0)) * step(pxKm, 0.12));

                    // quruqlik labi: qalinroq o't, eng chetida och hoshiya
                    float lip = (1.0 - smoothstep(0.2, 1.5, bank + (streak - 0.5) * 1.1));
                    float3 turf = (radHere > 0.5 ? float3(0.29, 0.235, 0.16) : float3(0.27, 0.27, 0.145)) * (0.62 + 0.6 * dot(landCol, float3(0.3, 0.59, 0.11)) / 0.42) * (0.8 + 0.4 * streak);
                    landCol = lerp(landCol, turf, lip * 0.68);
                    landCol *= 1.0 + 0.10 * exp(-pow((bank - 0.05) / 0.05, 2.0)) * step(pxKm, 0.12);

                    float dryK = smoothstep(-aa, aa, bank);
                    float3 wet = lerp(swampCol, earth, smoothstep(-aa, aa, bank + face));
                    landCol = lerp(wet, landCol, dryK);
                    snow = snow / max(wD, 1e-4) * dryK;
                }
                else snow *= inv;
                // katta joylarda rang asta o'zgaradi: och va to'q yerlar tabiiy shaklda
                float2 wide1 = i.uv * float2(360.0, 180.0) * 1.11;          // 100 km = 1
                wide1 += (float2(vnoise(wide1 * 2.3 + 7.0), vnoise(wide1 * 2.3 + 31.0)) - 0.5) * 0.7;
                float tone = vnoise(wide1 * 0.9) * 0.4 + vnoise(wide1 * 2.7 + 3.0) * 0.3 + vnoise(wide1 * 7.3 + 5.0) * 0.18 + vnoise(wide1 * 19.0) * 0.12;
                landCol *= lerp(1.0 - _Variation, 1.0 + _Variation * 0.6, smoothstep(0.2, 0.8, tone));

                // skelet va tashlandiq narsalar: uzoqdan asta yo'qoladi
                float relic = (1.0 - smoothstep(0.35, 0.8, pxKm)) * step(0.5, radHere);
                float2 kx = ddx(km), ky = ddy(km);
                if (relic > 0.0)
                {
                    float4 rc = Relics(km, kx, ky);
                    landCol = lerp(landCol, rc.rgb, rc.a * relic);
                }

                // qirg'oq chizig'igacha masofa, km: quruqlikda musbat, suvda manfiy
                float2 slope = lerp(lnd[1] - lnd[0], lnd[3] - lnd[2], f.y) * dtx + lerp(lnd[2] - lnd[0], lnd[3] - lnd[1], f.x) * dty;
                float shore = (wsum - 0.45) / max(length(slope) / texelKm, 0.02);

                // sohil: suv bo'yida ochiq qum yo'lagi, quruqlik tomoni notekis, suv tomoni nam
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