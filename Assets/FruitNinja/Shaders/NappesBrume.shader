// Nappes de brume du matin : rideaux souples posés au sol autour du joueur, qui dérivent lentement.
// uv.x : angle (0-1), uv.y : hauteur dans la nappe (0 sol, 1 sommet), uv.z : rayon (m).
// La plupart des nappes sont basses, quelques-unes dépassent le joueur. Compatible Single Pass Instanced.
Shader "FruitNinja/NappesBrume"
{
    Properties
    {
        [NoScaleOffset] _Bruit ("Bruit raccordable", 2D) = "grey" {}
        _Eclat ("Éclat par rapport à la couleur du brouillard", Range(0.5, 2)) = 1.12
        _Opacite ("Opacité d'une nappe", Range(0, 1)) = 0.5
        _Basse ("Hauteur des nappes basses (m)", Float) = 1.3
        _Haute ("Hauteur des nappes hautes (m)", Float) = 8
        _Derive ("Dérive (m/s)", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Nappes"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _BORDS_DOUX
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Bruit);
            SAMPLER(sampler_Bruit);
            CBUFFER_START(UnityPerMaterial)
                half _Eclat;
                half _Opacite;
                float _Basse;
                float _Haute;
                float _Derive;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvBruit : TEXCOORD0;
                float3 hautDist : TEXCOORD1;   // hauteur 0-1, distance à l'oeil, profondeur
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float r = v.uv.z, tour = max(round(r * 6.2832 / 24), 1);           // motif d'environ 24 m, raccordé sur un tour
                float sens = frac(r * 0.37) > 0.5 ? 1 : -1;
                float u = v.uv.x * tour + sens * _Time.y * _Derive / 24 + r * 0.618;
                // Peu de nappes hautes : le bruit est élevé à une puissance
                float n = SAMPLE_TEXTURE2D_LOD(_Bruit, sampler_Bruit, float2(u, r * 0.173), 3).r;
                float h = lerp(_Basse, _Haute, pow(smoothstep(0.35, 0.8, n), 1.5));
                float3 p = v.positionOS.xyz;
                p.y = v.uv.y * h;
                float3 ws = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(ws);
                o.uvBruit = float4(u, p.y / 14 + r * 0.29, u * 3 + _Time.y * 0.006, p.y / 5 - _Time.y * 0.008);
                o.hautDist = float3(v.uv.y, distance(ws, _WorldSpaceCameraPos), o.positionCS.w);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half n = SAMPLE_TEXTURE2D(_Bruit, sampler_Bruit, i.uvBruit.xy).r * 0.6
                       + SAMPLE_TEXTURE2D(_Bruit, sampler_Bruit, i.uvBruit.zw).r * 0.4;
                half t = i.hautDist.x;
                half a = smoothstep(0, 0.75, (1 - t) * (0.45 + 1.1 * n)) * smoothstep(0, 0.12, 1 - t);   // sommet effiloché
                a *= _Opacite * smoothstep(0.2, 0.65, n + 0.15);
                a *= smoothstep(1.5, 4.5, i.hautDist.y);                                   // jamais collée au visage
                #if defined(_BORDS_DOUX)
                    float fond = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)), _ZBufferParams);
                    a *= saturate((fond - i.hautDist.z) / 1.5);                           // pas de trait net contre le sol et les troncs
                #else
                    a *= smoothstep(0, 0.12, t);
                #endif
                return half4(unity_FogColor.rgb * _Eclat, a);
            }
            ENDHLSL
        }
    }
}
