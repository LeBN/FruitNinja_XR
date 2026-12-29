// Peau de fruit réaliste (décor détaillé). La couleur vient toujours de la palette du pack ; une texture de peau
// raccordable ajoute le relief (R, G), la rugosité (B) et les nuances (A). Elle est projetée sur trois axes dans le
// repère du fruit : pas besoin d'UV dépliés, et le motif reste en place sur les morceaux après la coupe.
// Lumière : lune en diffus doux et en reflet GGX, plus le reflet du décor (même cubemap que la pomme d'or).
Shader "FruitNinja/FruitRealiste"
{
    Properties
    {
        _MainTex ("Palette du fruit", 2D) = "white" {}
        [NoScaleOffset] _Peau ("Peau : relief RG, rugosité B, nuances A", 2D) = "bump" {}
        _Echelle ("Répétitions par unité du modèle", Float) = 90
        _Relief ("Force du relief", Range(0, 3)) = 1
        _Nuances ("Force des nuances de couleur", Range(0, 2)) = 1
        _Reflet ("Force des reflets", Range(0, 3)) = 1
        _Ambiant ("Lumière minimale (fruit toujours lisible)", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "FruitRealiste"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Peau);
            SAMPLER(sampler_Peau);
            TEXTURECUBE(_RefletOrGlobal);
            SAMPLER(sampler_RefletOrGlobal);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Echelle;
                half _Relief;
                half _Nuances;
                half _Reflet;
                half _Ambiant;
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
                float3 positionOS : TEXCOORD1;
                float3 normalOS : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                half fog : TEXCOORD4;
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
                o.positionOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Projection sur trois axes : chaque point prend surtout la texture vue de face
                float3 n = normalize(i.normalOS), p = i.positionOS * _Echelle;
                float3 poids = abs(n); poids *= poids; poids *= poids;
                poids /= poids.x + poids.y + poids.z;
                half4 tx = SAMPLE_TEXTURE2D(_Peau, sampler_Peau, p.zy);
                half4 ty = SAMPLE_TEXTURE2D(_Peau, sampler_Peau, p.xz + 0.37);
                half4 tz = SAMPLE_TEXTURE2D(_Peau, sampler_Peau, p.xy + 0.71);
                float3 bosse = float3(0, tx.g, tx.r) * poids.x + float3(ty.r, 0, ty.g) * poids.y + float3(tz.r, tz.g, 0) * poids.z;
                bosse = (bosse * 2 - float3(poids.y + poids.z, poids.x + poids.z, poids.x + poids.y)) * _Relief;
                n = TransformObjectToWorldNormal(n + bosse);
                half2 matiere = tx.ba * poids.x + ty.ba * poids.y + tz.ba * poids.z;

                half3 couleur = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * (1 + (matiere.y - 0.5) * 2 * _Nuances);
                half rugosite = max(matiere.x, 0.08);

                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                n = normalize(n + v * max(0, 0.15 - dot(n, v)));           // facettes du bord : jamais tournées vers l'arrière (sinon liseré blanc)
                Light lune = GetMainLight();
                half3 lueur = lune.color / max(max(lune.color.r, max(lune.color.g, lune.color.b)), 0.001);
                lueur = lerp(1, lueur, 0.35);                              // teinte de la lune, sans dénaturer le fruit
                // La lune seule laisserait la moitié du fruit noire : une lumière douce vient aussi du joueur
                half diffus = 0.65 * pow(saturate(dot(n, lune.direction) * 0.5 + 0.5), 1.5) + 0.45 * saturate(dot(n, v));
                half3 c = couleur * (_Ambiant + diffus * lueur);

                // Reflets : peau non métallique, réflectance 4 %
                float a2 = rugosite * rugosite; a2 *= a2;
                float3 h = normalize(lune.direction + v), hv = normalize(v + float3(0, 0.6, 0));
                float d1 = saturate(dot(n, h)); d1 = d1 * d1 * (a2 - 1) + 1;
                float d2 = saturate(dot(n, hv)); d2 = d2 * d2 * (a2 - 1) + 1;
                half eclat = min(a2 / (d1 * d1), 40) * 0.05 * saturate(dot(n, lune.direction) * 4) + min(a2 / (d2 * d2), 40) * 0.012;
                half fresnel = 0.04 + 0.3 * (1 - rugosite) * pow(1 - saturate(dot(n, v)), 5);
                half3 decor = SAMPLE_TEXTURECUBE_LOD(_RefletOrGlobal, sampler_RefletOrGlobal, reflect(-v, n), rugosite * 6).rgb;
                c += (lueur * eclat + decor * fresnel * 2) * _Reflet;

                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
