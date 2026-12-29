// Grande flamme rouge au milieu de la face de coupe : rectangle tourné vers le joueur, debout dans le monde.
// Le mouvement vient d'une vraie simulation de feu : 60 images en boucle qui ne contiennent que la chaleur
// (Unity Labs Paris, CC0). La couleur est donnée ici. Alpha prémultiplié. Compatible Single Pass Instanced.
Shader "FruitNinja/FeuCoupe"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Simulation : chaleur, 15 x 4 images", 2D) = "black" {}
        _Couleur ("Rouge des parties fines", Color) = (0.51, 0.0, 0.03, 1)
        _Coeur ("Cœur, là où c'est le plus chaud", Color) = (1, 0.665, 0.58, 1)
        _Eclat ("Éclat du cœur", Range(0, 4)) = 1.5
        _Largeur ("Largeur (1 = rayon de la face)", Range(1, 5)) = 2.7
        _Hauteur ("Hauteur (1 = rayon de la face)", Range(1, 8)) = 4.7
        _Vitesse ("Images par seconde", Range(10, 90)) = 50
        [HideInInspector] _Rayon ("Rayon de la face (m)", Float) = 0.2
        [HideInInspector] _Force ("Force (0-1)", Range(0, 1)) = 1
        [HideInInspector] _Graine ("Graine", Float) = 0
        [HideInInspector] _Vent ("Déplacement de la pointe (m)", Vector) = (0, 0, 0, 0)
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Couleur;
                half4 _Coeur;
                float4 _Vent;
                half _Eclat;
                float _Largeur;
                float _Hauteur;
                float _Vitesse;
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
                float4 uv : TEXCOORD0;               // image en cours, image suivante
                half melange : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Place d'une des 60 images dans la planche (15 colonnes, 4 lignes, la première en haut à gauche)
            float2 Image(float2 uv, float n)
            {
                n = fmod(n, 60);
                return (float2(fmod(n, 15), 3 - floor(n / 15)) + uv) / float2(15, 4);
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
                float taille = _Rayon * (0.6 + 0.4 * _Force);
                // Face visible mais penchée vers le bas : son bord haut vient vers le joueur, la flamme passe devant lui
                float3 face = TransformObjectToWorldDir(float3(0, 0, 1));
                float devant = max(0.35, (0.1 - face.y) * saturate(dot(face, vers) * 3));
                float3 p = centre + droite * ((v.uv.x - 0.5) * _Largeur * taille)
                         + float3(0, (v.uv.y - 0.15) * _Hauteur * taille, 0)       // le pied est un peu sous le milieu de la face
                         + _Vent.xyz * max(v.uv.y - 0.15, 0) + vers * (_Rayon * devant);
                o.positionCS = TransformWorldToHClip(p);

                float n = _Graine + _Time.y * _Vitesse, avant = floor(n);
                float2 uv = frac(_Graine) < 0.5 ? v.uv : float2(1 - v.uv.x, v.uv.y);   // une flamme sur deux est retournée
                o.uv = float4(Image(uv, avant), Image(uv, avant + 1));
                o.melange = n - avant;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half chaleur = lerp(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).r,
                                    SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.zw).r, i.melange);
                chaleur = chaleur * chaleur * 1.3 * lerp(0.6, 1, _Force) * saturate(_Force * 2);
                // Du plus froid au plus chaud : rouge sombre, rouge vif, puis cœur clair (le vert et le bleu n'arrivent
                // qu'à la fin, donc jamais d'orange). Vite opaque : ni la chair du fruit ni le jus ne teintent la flamme.
                half a = 1 - exp(-9 * chaleur * sqrt(chaleur));
                half3 c = a * _Couleur.rgb + _Coeur.rgb * _Eclat * pow(chaleur, half3(1.7, 4, 4.1));
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
