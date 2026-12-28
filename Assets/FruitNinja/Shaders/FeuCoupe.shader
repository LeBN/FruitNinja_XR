// Grande flamme rouge au milieu de la face de coupe : rectangle tourné vers le joueur, debout dans le monde.
// Alpha prémultiplié. Compatible Single Pass Instanced.
Shader "FruitNinja/FeuCoupe"
{
    Properties
    {
        _Couleur ("Rouge des flammes", Color) = (0.85, 0.0, 0.015, 1)
        _Coeur ("Coeur", Color) = (1, 0.07, 0.05, 1)
        _Rayon ("Rayon de la face (m)", Float) = 0.2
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

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Couleur;
                half4 _Coeur;
                float _Rayon;
                float _Force;
                float _Graine;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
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
                float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                float3 vers = _WorldSpaceCameraPos - centre;
                vers.y = 0;
                vers = normalize(vers + float3(0, 0, 1e-4));
                float3 droite = float3(-vers.z, 0, vers.x);
                float taille = _Rayon * (0.55 + 0.45 * _Force);
                float3 p = centre + droite * ((v.uv.x * 2 - 1) * taille * 1.25)
                         + float3(0, (v.uv.y * 3.1 - 0.6) * taille, 0) + vers * (_Rayon * 0.35);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float y = i.uv.y, x = i.uv.x * 2 - 1, t = _Time.y;
                float gros = bruit(float2(x * 1.3 + _Graine, y * 1.7 - t * 2.4) + 40);
                float fin = bruit(float2(x * 3.4 + _Graine, y * 3.6 - t * 4.6) + 80);
                x += (gros - 0.5) * 1.1 * y;                                                      // ondule, surtout en haut
                // Profil : base ronde, puis de plus en plus fin
                float profil = y < 0.28 ? sqrt(saturate(1 - pow(1 - y / 0.28, 2))) : pow(saturate(1 - (y - 0.28) / 0.72), 0.85);
                float d = 1 - abs(x) / max(0.92 * profil, 0.01);                                   // 1 au milieu, 0 au bord
                d -= (fin * 0.95 + gros * 0.35) * (0.12 + 1.05 * y);                                 // langues déchirées
                float a = smoothstep(0, 0.14, d) * saturate(_Force * 1.8);
                float veines = bruit(float2(x * 5 + _Graine, y * 2.6 - t * 5.6) + 120);              // filets clairs qui montent
                float coeur = saturate(smoothstep(0.2, 0.75, d) * (1 - y * 1.2) * (0.35 + veines));
                half3 c = lerp(_Couleur.rgb * lerp(0.95, 0.4, y) * (0.65 + 0.6 * veines), _Coeur.rgb, coeur);
                a *= lerp(1, 0.7, y);
                return half4(c * a, a);                                                           // opaque : le jus ne la teinte pas
            }
            ENDHLSL
        }
    }
}
