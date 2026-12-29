Shader "Game/DecorSnow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _SnowColor ("Snow", Color) = (0.86, 0.9, 0.95, 1)
        _SnowStrength ("Snow strength", Range(0, 1)) = 0.9
                _SnowMin ("Snow threshold", Range(0, 0.6)) = 0.22
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "CanUseSpriteAtlas" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                float4 _SnowColor;
                float _SnowStrength;
                float _SnowMin;
            CBUFFER_END

            TEXTURE2D(_MapNoiseN);      // MapLand beradi

            // SeasonSystem beradi
            TEXTURE2D(_SnowBiomeMap);
            float4 _SnowMapSize;
            float4 _SnowMapRect;
            float _SnowDay;
            float _SnowLatMin;
            float _SnowLatFull;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float snow : TEXCOORD1; };

            // GroundBiomes va SeasonSystem.SnowAt bilan bir xil hisob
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
                float mAllow = isMt * lerp(smoothstep(3000.0, 4500.0, elev), 1.0, smoothstep(22.0, 32.0, alat));
                return max(mountain * mAllow, low * lowAllow);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 wp = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = v.uv;

                // daraxt turgan joyning biomi, balandligi va kengligi
                float u = saturate((wp.x - _SnowMapRect.x) / max(_SnowMapRect.z, 1e-4));
                float vv = saturate((wp.y - _SnowMapRect.y) / max(_SnowMapRect.w, 1e-4));
                int2 t = int2(min(u, 0.9999) * _SnowMapSize.x, min(vv, 0.9999) * _SnowMapSize.y);
                float4 c = LOAD_TEXTURE2D_LOD(_SnowBiomeMap, t, 0);
                float id = floor(c.r * 255.0 / 16.0 + 0.001);
                float lat = vv * 180.0 - 90.0;
                o.snow = c.a > 0.5 ? SnowAt(lat, c.g * 6400.0, id) : 0.0;
                return o;
            }

                        float4 frag(Varyings i) : SV_Target
            {
                float4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float snow = i.snow;
                [branch] if (snow < 0.004) return c;
                float lum = dot(c.rgb, float3(0.3, 0.59, 0.11));
                // qor yorug' (yuqoriga qaragan) joylarga tushadi, ichki qorong'i qismlar va konturlar saqlanadi
                float n = LOAD_TEXTURE2D(_MapNoiseN, ((int2)floor(i.uv * _MainTex_TexelSize.zw * 0.36)) & 255).x;
                float mask = snow * smoothstep(_SnowMin, _SnowMin + 0.2, lum + n * 0.12);
                float3 sc = _SnowColor.rgb * (0.8 + 0.3 * lum);
                c.rgb = lerp(c.rgb, sc, mask * _SnowStrength);
                return c;
            }
            ENDHLSL
        }
    }
}