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

            // Shovqin jadvallari: MapLand.cs yasab beradi. Har nuqtada to'rtta qo'shni qiymat yonma-yon turadi,
            // shuning uchun bitta shovqin = bitta o'qish. Telefon videochipi katta sonlarni boshqacha yaxlitlaydi,
            // jadvalda esa hamma qurilmada natija bir xil.
            TEXTURE2D(_MapNoiseA);      // chegaralarning yirik egriligi (butun xarita, takrorlanmaydi)
            TEXTURE2D(_MapNoiseN);      // 256x256, takrorlanadi

            float Mix4(float4 c, float2 f)
            {
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 v = lerp(c.xz, c.yw, u.x);
                return lerp(v.x, v.y, u.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                return Mix4(LOAD_TEXTURE2D(_MapNoiseN, ((int2)i) & 255), p - i);
            }

            float rnd(int2 i) { return LOAD_TEXTURE2D(_MapNoiseN, i & 255).x; }

            // qiymat (x) va qiyalik (yz): qirg'oqqacha masofani aniq o'lchash uchun
            float3 MixD(float4 c, float2 f)
            {
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 du = 6.0 * f * (1.0 - f);
                float k = c.x - c.y - c.z + c.w;
                return float3(c.x + (c.y - c.x) * u.x + (c.z - c.x) * u.y + k * u.x * u.y,
                              du * float2(c.y - c.x + k * u.y, c.z - c.x + k * u.x));
            }

            float3 NoiseA(float2 p) { float2 i = floor(p); return MixD(LOAD_TEXTURE2D(_MapNoiseA, (int2)i), p - i); }
            float3 NoiseN(float2 p) { float2 i = floor(p); return MixD(LOAD_TEXTURE2D(_MapNoiseN, ((int2)i) & 255), p - i); }

            // egri-bugri chegara: MapLand.Bend bilan bir xil
            float2 Bend(float2 texel, out float2 dtx, out float2 dty)
            {
                float2 wp = texel * 0.35;
                float3 nx = NoiseA(wp), ny = NoiseA(wp + 17.3);
                float3 mx = NoiseN(wp * 4.0), my = NoiseN(wp * 4.0 + 5.1);
                dtx = float2(1, 0) + 0.35 * _BlendWarp * (nx.yz * 2.0 + mx.yz * 2.4);
                dty = float2(0, 1) + 0.35 * _BlendWarp * (ny.yz * 2.0 + my.yz * 2.4);
                return texel + ((float2(nx.x, ny.x) - 0.5) * 2.0 + (float2(mx.x, my.x) - 0.5) * 0.6) * _BlendWarp;
            }

            // xarita katagi: r = biom, g = balandlik, b = radiatsiya, a = quruqlik (eni 2 ning darajasi)
            float4 MapPx(int2 t)
            {
                int2 size = (int2)_BiomeId_TexelSize.zw;
                t.x = t.x & (size.x - 1);
                t.y = clamp(t.y, 0, size.y - 1);
                return LOAD_TEXTURE2D(_BiomeId, t);
            }

            // Yerning bitta turi. Takror bilinmasligi uchun xarita dog'larga bo'lingan, har dog'da rasm boshqa joyga surilgan
            half3 GroundTex(float slice, float2 guv, float4 off, float2 odd, float mixN, float lod)
            {
                float two = slice < 0.5 ? 0.0 : 1.0;
                half3 c1 = 0, c2 = 0;
                [branch] if (mixN < 0.75) c1 = SAMPLE_TEXTURE2D_ARRAY_LOD(_Ground, sampler_Ground, guv + off.xy, slice + two * odd.x, lod).rgb;
                [branch] if (mixN > 0.25) c2 = SAMPLE_TEXTURE2D_ARRAY_LOD(_Ground, sampler_Ground, guv + off.zw, slice + two * odd.y, lod).rgb;
                float d = clamp(dot(c2 - c1, half3(0.35, 0.35, 0.35)) * 0.9, -0.17, 0.17);    // ravshanroq narsa butun qoladi
                return lerp(c1, c2, smoothstep(0.42, 0.58, mixN + d));
            }

            // radioaktiv botqoqdagi skelet, bochka, qayiq va belgilar: 15-rasm 4x4 katak, har katakda bitta narsa.
            // Har biri butunligicha qo'yiladi; markazi radioaktiv botqoqda bo'lsagina chiqadi
            float4 Relics(float2 km, float lod)
            {
                const float cell = 6.0;      // km: bitta narsaga ajratilgan joy
                const float size = 5.0;      // km: rasmdagi bitta katak
                float2 g = km / cell;
                int row = (int)floor(g.y);
                g.x += rnd(int2(row, 201));
                int2 id = int2((int)floor(g.x), row);
                float4 h = float4(rnd(id), rnd(id + int2(71, 29)), rnd(id + int2(13, 101)), rnd(id + int2(151, 53)));
                float2 c = float2(id) + 0.5 + (h.yz - 0.5) * (1.0 - size / cell);
                float2 q = (g - c) * cell / size + 0.5;                 // 0..1 katak ichida
                if (h.x > 0.8 || q.x < 0.0 || q.y < 0.0 || q.x > 1.0 || q.y > 1.0) return 0;

                // markazi qaysi biomda
                float2 uv = (km + (c - g) * cell) / float2(360.0 * 111.0, 180.0 * 111.0);
                float2 e1, e2;
                float4 m = MapPx((int2)floor(Bend(uv * _BiomeId_TexelSize.zw, e1, e2)));
                float id3 = floor(m.r * 15.9375 + 0.001);
                if (abs(id3 - 3.0) > 0.5 || m.a < 0.5 || m.b < 0.002) return 0;

                // uchdan ikki qismi skelet va kallalar (0..8), qolgani bochka, suyak uyumi, belgi, shina, qayiq (9..15)
                float pick = h.w < 0.66 ? floor(h.w / 0.66 * 8.99) : 9.0 + floor((h.w - 0.66) / 0.34 * 6.99);
                float2 a = (float2(fmod(pick, 4.0), floor(pick / 4.0)) + q) * 0.25;
                return SAMPLE_TEXTURE2D_ARRAY_LOD(_Ground, sampler_Ground, a, 15, lod);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float pxKm = max(fwidth(i.uv.y) * 180.0 * 111.0, 0.001);    // bitta ekran pikseli necha km
                float2 texel = i.uv * _BiomeId_TexelSize.zw;
                float2 dtx, dty;                                              // egri-bugrilik joyni qancha cho'zgani
                float2 p = Bend(texel, dtx, dty) - 0.5;
                float2 b0 = floor(p);
                float2 f = p - b0;
                int2 b = (int2)b0;

                float4 t0 = MapPx(b), t1 = MapPx(b + int2(1, 0)), t2 = MapPx(b + int2(0, 1)), t3 = MapPx(b + int2(1, 1));
                float4 lnd = step(0.5, float4(t0.a, t1.a, t2.a, t3.a));       // to'rtta qo'shni katak quruqlikmi
                float lndSum = dot(lnd, 1.0);

                half3 water = lerp(_WaterDeep.rgb, _WaterColor.rgb, vnoise(i.uv * 400.0));
                [branch] if (lndSum < 0.5) return float4(water * _Tint.rgb, 1);        // ochiq dengiz

                float4 w4 = float4((1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y);
                float4 lw = w4 * lnd;
                float wsum = dot(lw, 1.0);
                float4 ids = floor(float4(t0.r, t1.r, t2.r, t3.r) * 15.9375 + 0.001);
                float4 isS = step(abs(ids - 3.0), 0.5);                       // botqoqlik
                float4 swp = isS * lnd;
                float wS = dot(w4, swp), wD = wsum - wS;

                // radioaktiv zona chegarasi keskin: eng yaqin katakka qarab
                float radHere = (f.x < 0.5 ? (f.y < 0.5 ? t0.b : t2.b) : (f.y < 0.5 ? t1.b : t3.b)) > 0.002 ? 1.0 : 0.0;

                // Yer rasmlari: dasht 1-2, o'rmon 3-4, botqoqlik 5-6, radioaktivlari +8. 0 = qor, 8 = sohil qumi, 15 = skeletlar.
                // Xaritadagi eski raqamlar: 2 o'rmon, 3 botqoq, 0 muz (doim qor ostida), qolgan hammasi dasht
                float4 slice = 1.0 + 2.0 * step(abs(ids - 2.0), 0.5) + 4.0 * isS;
                slice = radHere > 0.5 ? slice + 8.0 : slice * step(0.5, ids);

                float2 km = i.uv * float2(360.0 * 111.0, 180.0 * 111.0);
                float2 tuv = km / _TileKm;
                float2 guv = tuv * 2.0;                                       // yer rasmi 20 km da takrorlanadi
                float blur = clamp(log2(pxKm / 0.1) * 0.7, 0.0, 1.7);         // uzoqdan mayda naqsh silliqlanadi
                float lod0 = log2(pxKm * 1024.0 / _TileKm);
                float lod = max(lod0 + 1.0 + blur, 0.0);
                float spots = (vnoise(tuv * 1.7 + 3.1) * 0.65 + vnoise(tuv * 4.3 + 11.0) * 0.35) * 14.0;
                int spot = (int)floor(spots);
                float mixN = spots - spot;
                float4 off = float4(rnd(int2(spot, 17)), rnd(int2(spot, 83)), rnd(int2(spot + 1, 17)), rnd(int2(spot + 1, 83)));
                float2 odd = float2(spot & 1, (spot + 1) & 1);

                // bir xil yerlar bitta qilib qo'shiladi: ko'p joyda faqat bitta rasm o'qiladi
                float4 aw = lw;
                float3 e0 = step(abs(slice.yzw - slice.x), 0.1);
                aw.x += dot(aw.yzw, e0);
                aw.yzw *= 1.0 - e0;
                float2 e1 = step(abs(slice.zw - slice.y), 0.1);
                aw.y += dot(aw.zw, e1);
                aw.zw *= 1.0 - e1;
                float e2 = step(abs(slice.w - slice.z), 0.1);
                aw.z += aw.w * e2;
                aw.w *= 1.0 - e2;
                half3 col = 0, colS = 0;
                [branch] if (aw.x > 0.0) { half3 g = GroundTex(slice.x, guv, off, odd, mixN, lod) * aw.x; col += g * (1.0 - isS.x); colS += g * isS.x; }
                [branch] if (aw.y > 0.0) { half3 g = GroundTex(slice.y, guv, off, odd, mixN, lod) * aw.y; col += g * (1.0 - isS.y); colS += g * isS.y; }
                [branch] if (aw.z > 0.0) { half3 g = GroundTex(slice.z, guv, off, odd, mixN, lod) * aw.z; col += g * (1.0 - isS.z); colS += g * isS.z; }
                [branch] if (aw.w > 0.0) { half3 g = GroundTex(slice.w, guv, off, odd, mixN, lod) * aw.w; col += g * (1.0 - isS.w); colS += g * isS.w; }

                // qor: SeasonSystem.SnowAt bilan bir xil hisob. Botqoq yeri qor bilan qoplanmaydi
                float lat = i.uv.y * 180.0 - 90.0, alat = abs(lat);
                float day = lat < 0.0 ? fmod(_SnowDay + 182.5, 365.0) : _SnowDay;
                day += day < 200.0 ? 365.0 : 0.0;
                float shift = clamp((55.0 - alat) * 1.5, -30.0, 20.0);
                float low = saturate((day - (334.0 + shift)) / 30.0) * (1.0 - saturate((day - (424.0 - shift)) / 30.0)) * smoothstep(_SnowLatMin, _SnowLatFull, alat);
                float mount = saturate((day - 304.0) / 30.0) * (1.0 - saturate((day - 455.0) / 30.0));
                float4 elev = float4(t0.g, t1.g, t2.g, t3.g) * 6400.0;
                float4 mAllow = max(step(abs(ids - 1.0), 0.5), step(1800.0, elev)) * lerp(smoothstep(3000.0, 4500.0, elev), 1.0, smoothstep(22.0, 32.0, alat));
                float4 sn = max(max(mount * mAllow, low), step(ids, 0.5)) * (1.0 - isS);
                float snow = dot(sn, lw);

                float inv = 1.0 / max(wsum, 1e-4);
                float texelKm = 180.0 * 111.0 / _BiomeId_TexelSize.w;
                half3 landCol = col / max(wD, 1e-4);
                [branch] if (wS > 1e-4)
                {
                    half3 swampCol = colS / wS;
                    // botqoq bilan quruqlik chegarasigacha masofa, km: quruqlikda musbat
                    float2 gs = lerp(swp.y - swp.x, swp.w - swp.z, f.y) * dtx + lerp(swp.z - swp.x, swp.w - swp.y, f.x) * dty;
                    float gl = length(gs);
                    float2 nrm = -gs / max(gl, 1e-4);                        // quruqlik tomonga
                    float bank = wD < 1e-4 ? -20.0 : (0.5 - wS * inv) / max(gl / texelKm, 0.02);
                    [branch] if (bank < -5.0) { landCol = swampCol; snow = 0.0; }           // ochiq botqoqlik
                    else if (bank > 5.0) snow = snow / max(wD, 1e-4);
                    else
                    {
                        bank += (vnoise(km * 0.35) - 0.5) * 2.2 + (vnoise(km * 1.3) - 0.5) * 0.9 + (vnoise(km * 5.0) - 0.5) * 0.22;
                        float aa = max(0.02, pxKm);

                        // qirg'oq yoni: quruqlik suvdan baland, tuproqli yon bag'ri suvga tushadi (bizga qaragan tomoni kengroq)
                        float face = max(0.16 + 0.46 * saturate(nrm.y * 0.75 + 0.25), 1.2 * pxKm);
                        float down = saturate(-bank / face);                     // 0 = tepasi, 1 = suv yuzasi
                        float streak = vnoise(float2(km.x * 7.0, km.y * 2.2)) * 0.6 + vnoise(km * 13.0) * 0.4;
                        float3 earth = lerp(float3(0.36, 0.265, 0.175), float3(0.15, 0.12, 0.075), down) * (0.62 + 0.7 * streak);

                        // suv: qirg'oq ostida to'q soya va nam chiziq
                        float offB = -bank - face;                               // yon bag'irdan keyingi masofa
                        float shade = saturate(dot(nrm, float2(0.62, 0.62)) * 0.8 + 0.45);
                        float ln = (offB - 0.10) / 0.035;
                        swampCol *= 1.0 - 0.55 * shade * exp(-max(offB, 0.0) / 0.28);
                        swampCol = lerp(swampCol, radHere > 0.5 ? float3(0.52, 0.27, 0.20) : float3(0.40, 0.44, 0.27), 0.30 * exp(-min(ln * ln, 60.0)) * step(pxKm, 0.12));

                        // quruqlik labi: qalinroq o't, eng chetida och hoshiya
                        float lip = (1.0 - smoothstep(0.2, 1.5, bank + (streak - 0.5) * 1.1));
                        float3 turf = (radHere > 0.5 ? float3(0.29, 0.235, 0.16) : float3(0.27, 0.27, 0.145)) * (0.62 + 0.6 * dot(landCol, float3(0.3, 0.59, 0.11)) / 0.42) * (0.8 + 0.4 * streak);
                        float le = (bank - 0.05) / 0.05;
                        landCol = lerp(landCol, turf, lip * 0.68);
                        landCol *= 1.0 + 0.10 * exp(-min(le * le, 60.0)) * step(pxKm, 0.12);

                        float dryK = smoothstep(-aa, aa, bank);
                        float3 wet = lerp(swampCol, earth, smoothstep(-aa, aa, bank + face));
                        landCol = lerp(wet, landCol, dryK);
                        snow = snow / max(wD, 1e-4) * dryK;
                    }
                }
                else snow *= inv;

                // katta joylarda rang asta o'zgaradi: och va to'q yerlar tabiiy shaklda
                float2 wide1 = i.uv * float2(360.0, 180.0) * 1.11;          // 100 km = 1
                wide1 += (float2(vnoise(wide1 * 2.3 + 7.0), vnoise(wide1 * 2.3 + 31.0)) - 0.5) * 0.7;
                float tone = vnoise(wide1 * 0.9) * 0.42 + vnoise(wide1 * 2.7 + 3.0) * 0.34 + vnoise(wide1 * 8.3 + 5.0) * 0.24;
                landCol *= lerp(1.0 - _Variation, 1.0 + _Variation * 0.6, smoothstep(0.2, 0.8, tone));

                // skelet va tashlandiq narsalar: uzoqdan asta yo'qoladi
                float relic = (1.0 - smoothstep(0.35, 0.8, pxKm)) * radHere * step(1e-4, wS);
                [branch] if (relic > 0.0)
                {
                    float4 rc = Relics(km, max(log2(pxKm * 51.2), 0.0));
                    landCol = lerp(landCol, rc.rgb, rc.a * relic);
                }

                float shore = 100.0, rag = 0.0;
                [branch] if (lndSum < 3.5)
                {
                    // qirg'oq chizig'igacha masofa, km: quruqlikda musbat, suvda manfiy
                    float2 slope = lerp(lnd.y - lnd.x, lnd.w - lnd.z, f.y) * dtx + lerp(lnd.z - lnd.x, lnd.w - lnd.y, f.x) * dty;
                    shore = (wsum - 0.45) / max(length(slope) / texelKm, 0.02);

                    // sohil: suv bo'yida ochiq qum yo'lagi, quruqlik tomoni notekis, suv tomoni nam
                    rag = (vnoise(km * 0.55) - 0.5) * 0.65 + (vnoise(km * 2.3) - 0.5) * 0.35;
                    float wide = max(_BeachKm, 1.2 * pxKm) + rag * _BeachKm * 0.9;
                    float soft = max(0.3 * _BeachKm, 0.8 * pxKm);
                    float beach = (1.0 - smoothstep(wide - soft, wide + soft * 0.6, shore)) * _BeachAmount * (pxKm < 1.0 ? 1.0 : 0.83);
                    float grain = dot(SAMPLE_TEXTURE2D_ARRAY_LOD(_Ground, sampler_Ground, tuv, 8, max(lod0, 0.0)).rgb, float3(0.3, 0.59, 0.11));
                    float3 sand = _BeachColor.rgb * (0.6 + 0.55 * grain) * (1.0 - 0.25 * (1.0 - smoothstep(0.05, 0.45, shore)));
                    landCol = lerp(landCol, sand, beach * step(0.001, _BeachKm));
                }

                // qor: dog'-dog' tushadi, miqdor oshgani sari yoyiladi
                [branch] if (snow > 0.001)
                {
                    float n = vnoise(tuv * 0.25) * 0.65 + vnoise(tuv * 1.9) * 0.35;
                    float snowMask = saturate((snow * 1.25 - n) / 0.12);
                    float2 tuv2 = float2(tuv.y, -tuv.x) * 0.43 + 0.37;
                    float3 iceCol = SAMPLE_TEXTURE2D_ARRAY_LOD(_Ground, sampler_Ground, tuv2, 0, max(lod0 - 1.2 + 5.0 * smoothstep(0.4, 1.6, pxKm), 0.0)).rgb;     // uzoqdan takror chiziqlari ko'rinmasin
                    float landLum = dot(landCol, float3(0.3, 0.59, 0.11));
                    float3 snowCol = iceCol * _SnowBright * (0.8 + 0.5 * landLum);   // yer relyefi qor ostidan ham sezilsin
                    landCol = lerp(landCol, snowCol, snowMask * 0.92);
                }

                water = lerp(water, _ShallowColor.rgb, smoothstep(-1.6, 0.0, shore + rag * 0.5) * 0.38 * step(pxKm, 2.0));    // sayoz suv
                float edgeKm = max(0.1, pxKm);
                float3 final = lerp(water, landCol, smoothstep(-edgeKm, edgeKm, shore));
                return float4(final * _Tint.rgb, 1);
            }
            ENDHLSL
        }
    }
}