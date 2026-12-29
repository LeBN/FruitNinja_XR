// Interface en 3D du décor détaillé : bois, or et lettres en relief. L'éclairage appartient au matériau (une lumière
// chaude devant le menu, en haut à gauche, la lune en contre-jour) : le menu reste lisible dans n'importe quel décor.
// Pas de brume ni d'effet pellicule. Compatible Single Pass Instanced.
Shader "FruitNinja/Interface3D"
{
    Properties
    {
        _MainTex ("Couleur (RVB), métal (A)", 2D) = "white" {}
        [NoScaleOffset] _Relief ("Normale (RV), rugosité (B), ombre des creux (A)", 2D) = "bump" {}
        _Rugosite ("Rugosité", Range(0.2, 2)) = 1
        _Vernis ("Vernis (reflets du bois et des lettres)", Range(0, 1)) = 0.35
        _Cle ("Lumière chaude", Color) = (1.0, 0.80, 0.56, 1)
        _ForceCle ("Force de la lumière chaude", Range(0, 3)) = 1.1
        _Ambiant ("Lumière minimale (lisibilité)", Range(0, 1)) = 0.35
        _ContreJour ("Contre-jour de la lune", Range(0, 2)) = 0.6
        _Tranche ("Pied de la tranche (A : force)", Color) = (0.05, 0.015, 0.01, 0.8)
        _Bosses ("Or martelé : bosses en largeur, en hauteur, pente", Vector) = (0, 0, 0, 0)
        [Toggle(_JAUGE)] _Jauge ("Jauge : seule la part remplie est visible", Float) = 0
        [HideInInspector] _Teinte ("Teinte du bouton", Color) = (1, 1, 1, 1)
        [HideInInspector] _Rempli ("Part remplie de la jauge", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Interface3D"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _JAUGE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Relief);
            SAMPLER(sampler_Relief);
            TEXTURECUBE(_RefletOrGlobal);              // reflet du décor, le même que pour la pomme d'or (CubemapOr)
            SAMPLER(sampler_RefletOrGlobal);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Cle;
                half4 _Tranche;
                half4 _Teinte;
                float4 _Bosses;
                half _Rugosite;
                half _Vernis;
                half _ForceCle;
                half _Ambiant;
                half _ContreJour;
                half _Jauge;
                half _Rempli;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 couleur : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalOS : TEXCOORD2;
                half3 cle : TEXCOORD3;
                half4 couleur : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalOS = v.normalOS;
                o.uv = v.uv;
                o.couleur = v.couleur;
                o.cle = normalize(TransformObjectToWorldDir(float3(-0.45, 0.62, -0.64)));   // devant, en haut à gauche
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #ifdef _JAUGE
                clip(_Rempli - i.uv.x);
                #endif

                half4 matiere = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 relief = SAMPLE_TEXTURE2D(_Relief, sampler_Relief, i.uv);
                half3 couleur = matiere.rgb * i.couleur.rgb * _Teinte.rgb;
                couleur = lerp(couleur, _Tranche.rgb, _Tranche.a * smoothstep(0.35, 0.95, 1 + i.normalOS.z));
                half metal = matiere.a, rugosite = clamp(relief.b * _Rugosite, 0.08, 1), creux = relief.a;

                // Le relief de la texture s'ajoute à la normale du modèle (face avant : -z)
                half2 pente = relief.rg * 2 - 1;
                float2 p = i.uv * _Bosses.xy * TWO_PI;                   // bosses calculées : nettes même de très près
                pente += metal * _Bosses.z * half2(sin(p.x + 0.3 * p.y + 1.9 * sin(0.46 * p.y)), sin(p.y - 0.35 * p.x + 1.7 * sin(0.37 * p.x)));
                half3 n = i.normalOS * sqrt(saturate(1 - dot(pente, pente))) + half3(pente, 0);
                n = TransformObjectToWorldNormal(n);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS), r = reflect(-v, n), l = i.cle;
                Light lune = GetMainLight();

                // Lumière diffuse : minimum, ciel de nuit par le haut, lampe chaude, lune par derrière
                half haut = n.y * 0.5 + 0.5;
                half3 diffus = _Ambiant * lerp(half3(0.55, 0.55, 0.65), half3(1.0, 1.05, 1.2), haut)
                             + _Cle.rgb * _ForceCle * saturate(dot(n, l))
                             + lune.color * _ContreJour * saturate(dot(n, lune.direction));

                // Reflets : tache de la lampe (GGX) et décor flou selon la rugosité
                half a2 = rugosite * rugosite; a2 *= a2;
                half3 h = normalize(l + v);
                half d = saturate(dot(n, h)); d = d * d * (a2 - 1) + 1;
                half eclat = min(a2 / (d * d * 4), 12) * saturate(dot(n, l) * 3);
                half fresnel = 0.04 + (1 - rugosite) * 0.5 * pow(1 - saturate(dot(n, v)), 5);
                half3 decor = SAMPLE_TEXTURECUBE_LOD(_RefletOrGlobal, sampler_RefletOrGlobal, r, 4).rgb;   // décor très flou
                half lampe = smoothstep(0.15, 0.95, dot(r, l));          // grande lampe floue : l'or passe de sombre à brillant
                half3 reflet = decor * 0.6 + _Cle.rgb * _ForceCle * (0.45 + 1.05 * lampe);

                half3 mat = couleur * diffus + (eclat * _Cle.rgb * 0.35 + reflet * fresnel) * _Vernis;
                half3 dore = couleur * lerp(half3(1, 0.7, 0.45), 1, lampe) * (reflet + eclat * _Cle.rgb * 0.25);   // l'or à l'ombre tire vers l'orange
                return half4(lerp(mat, dore, metal) * creux, 1);
            }
            ENDHLSL
        }
    }
}
