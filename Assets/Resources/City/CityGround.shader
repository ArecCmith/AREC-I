// Shahar yeri: o't, tuproq va yo'llar. Yo'lgacha masofa _Road rasmida (CityScatter hisoblaydi)
Shader "Game/CityGround"
{
    Properties
    {
        _Grass ("O't", 2D) = "gray" {}
        _Dirt ("Tuproq", 2D) = "gray" {}
        _Asphalt ("Asfalt", 2D) = "gray" {}
        _Noise ("Shovqin", 2D) = "gray" {}
        _Road ("Yo'llar", 2D) = "white" {}
        _City ("Radius, RadiusY, Sin, Seed", Vector) = (100, 180, 0.5446, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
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

            TEXTURE2D(_Grass); SAMPLER(sampler_Grass);
            TEXTURE2D(_Dirt);
            TEXTURE2D(_Asphalt);
            TEXTURE2D(_Noise);
            TEXTURE2D(_Road); SAMPLER(sampler_Road);

            CBUFFER_START(UnityPerMaterial)
                float4 _City;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 m : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.m = v.uv;     // metrda, ekran bo'yicha
                return o;
            }

            float3 Noise(float2 uv) { return (SAMPLE_TEXTURE2D(_Noise, sampler_Grass, uv).rgb - 0.5) * 6.0; }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = float2(i.m.x, i.m.y / _City.z);      // yerdagi joy, metr
                float2 uv = p / 64.0;
                float2 off = float2(_City.w, _City.w * 0.7);
                float3 n = Noise(uv);
                float w = saturate((Noise(p / 435.0 + off).r * 0.8 + Noise(p / 166.0 + off).r * 0.7 + n.y * 0.35 + n.x * 0.3) * 0.9 + 0.35);

                float3 dirt = SAMPLE_TEXTURE2D(_Dirt, sampler_Grass, uv).rgb;
                float3 col = lerp(dirt, SAMPLE_TEXTURE2D(_Grass, sampler_Grass, uv).rgb, w);

                float2 size = 1.1 * _City.xy;
                float2 road = SAMPLE_TEXTURE2D(_Road, sampler_Road, (p + size) / (2.0 * size)).rg;
                float d0 = road.r * 13.0 - 5.0;                 // yo'l chetigacha metr, ichkarida manfiy
                float track = step(0.5, road.g);                // 1 = tuproq yo'l
                float paved = 1.0 - track;
                float d = d0 + n.x * 0.12 + n.y * 0.16;
                float px = max(fwidth(i.m.x), 0.02);            // bitta ekran pikseli necha metr

                float edge = lerp(clamp((2.8 - d) / 2.6, 0.0, 0.9), clamp((1.6 - d) * 0.6, 0.0, 0.95), track);
                col = lerp(col, dirt, edge);
                float rut = saturate((0.42 - abs(abs(d0 + 1.8) - 0.8)) * 2.2) * track * step(d0, 0.0);
                col = lerp(col, float3(0.376, 0.306, 0.212), rut);
                float curb = saturate(0.75 - n.y * 0.25) * paved * step(0.0, d) * step(d, 0.7);
                col = lerp(col, float3(0.557, 0.525, 0.463), curb);
                col = lerp(col, SAMPLE_TEXTURE2D(_Asphalt, sampler_Grass, uv).rgb, saturate(0.5 - d / px) * paved);
                col = lerp(col, float3(0.165, 0.133, 0.102), saturate((1.0 - abs(d) / 0.17) * 0.75) * paved);

                float a = saturate((_City.x - length(i.m) + n.x * 1.2 + n.y) / 7.0);    // cheti xaritaga singib ketadi
                return half4(col * 1.08, a);
            }
            ENDHLSL
        }
    }
}
