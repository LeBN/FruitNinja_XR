// Ciel étoilé (panorama latitude/longitude) au-dessus d'une brume posée au sol (10 m au plus).
// À l'horizontale, le regard reste dans la nappe : l'horizon disparaît. Vers le haut, il en sort vite : la
// lune et les étoiles restent visibles. Il traverse épaisseur / sin(élévation) mètres de brume, avec
// la même loi et la même couleur que le brouillard de la scène.
Shader "FruitNinja/CielBrume"
{
    Properties
    {
        _MainTex ("Panorama", 2D) = "grey" {}
        _Tint ("Teinte", Color) = (0.5, 0.5, 0.5, 0.5)
        _Exposure ("Exposition", Range(0, 8)) = 1
        _Rotation ("Rotation", Range(0, 360)) = 0
        _EpaisseurBrume ("Épaisseur équivalente au-dessus des yeux (m) : la brume s'éclaircit avec la hauteur", Float) = 3
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half _Exposure;
                float _Rotation;
                float _EpaisseurBrume;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float a = radians(_Rotation);
                float3 p = v.positionOS.xyz;
                float3 q = float3(p.x * cos(a) - p.z * sin(a), p.y, p.x * sin(a) + p.z * cos(a));
                o.positionCS = TransformObjectToHClip(q);
                o.dir = p;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float2 uv = float2(0.5 - atan2(d.z, d.x) * INV_TWO_PI, 1 - acos(clamp(d.y, -1, 1)) * INV_PI);
                half3 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0).rgb * _Tint.rgb * 4.59479380 * _Exposure;   // même facteur que Skybox/Panoramic en espace linéaire
                float dist = _EpaisseurBrume / max(d.y, 0.02);
                #if defined(FOG_LINEAR)
                    float clair = saturate(dist * unity_FogParams.z + unity_FogParams.w);
                #elif defined(FOG_EXP)
                    float clair = exp2(-min(unity_FogParams.y * dist, 60));
                #else
                    float x = unity_FogParams.x * dist;
                    float clair = exp2(-min(x * x, 60));
                #endif
                c = lerp(unity_FogColor.rgb, c, clair);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
