// Flammes rouges sur le bord coupé d'un fruit. uv.x : distance le long du bord (m) ; uv.y : 0 braise sur la
// face de coupe, 0,35 bord, 1 pointe des flammes. Alpha prémultiplié. Compatible Single Pass Instanced.
Shader "FruitNinja/FeuCoupe"
{
    Properties
    {
        [HDR] _Couleur ("Rouge des flammes", Color) = (1.35, 0.03, 0.02, 1)
        [HDR] _Coeur ("Coeur, au bord", Color) = (1.9, 0.2, 0.05, 1)
        _Hauteur ("Hauteur des flammes (m)", Float) = 0.11
        _Force ("Force (0-1)", Range(0, 1)) = 1
        _Graine ("Graine", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Feu"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Couleur;
                half4 _Coeur;
                float _Hauteur;
                float _Force;
                float _Graine;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float hash(float2 p) { return frac(sin(dot(fmod(p, 289.0), float2(12.9898, 78.233))) * 4375.8545); }

            float bruit(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 dehors = normalize(TransformObjectToWorldDir(v.normalOS));
                float haut = saturate((v.uv.y - 0.35) / 0.65);
                float vague = bruit(float2(v.uv.x * 14 + _Graine, _Time.y * 3.5));
                p += normalize(float3(0, 1, 0) + dehors * 0.75) * (haut * _Hauteur * (0.45 + 0.9 * vague) * (0.35 + 0.65 * _Force));
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float haut = saturate((i.uv.y - 0.35) / 0.65), bas = saturate(i.uv.y / 0.35);
                float n = bruit(float2(i.uv.x * 30 + _Graine, haut * 2.2 - _Time.y * 4.5)) * 0.65
                        + bruit(float2(i.uv.x * 70 + _Graine, haut * 4 - _Time.y * 8)) * 0.35;
                float langue = smoothstep(haut * 0.95, haut * 0.95 + 0.28, n + 0.12) * (1 - haut);   // langues de feu qui s'effilent
                float braise = bas * bas * (0.55 + 0.45 * n);
                float a = saturate((i.uv.y > 0.35 ? langue : braise) * _Force * 1.25);
                float coeur = saturate(1 - abs(i.uv.y - 0.35) * 5) * a;
                half3 c = lerp(_Couleur.rgb * (1 - 0.45 * haut), _Coeur.rgb, coeur * 0.7);
                return half4(c * a, a * 0.85);
            }
            ENDHLSL
        }
    }
}
