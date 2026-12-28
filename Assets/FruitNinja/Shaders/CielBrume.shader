// Ciel étoilé (panorama latitude/longitude) au-dessus d'une nappe de brume posée au sol, haute de 10 m.
// À l'horizontale, le regard reste dans la nappe : l'horizon disparaît. Vers le haut, il en sort vite : la
// lune et les étoiles restent visibles. Il traverse (sommet - oeil) / sin(élévation) mètres de brume, avec
// la même loi et la même couleur que le brouillard « Exponential Squared » de la scène.
Shader "FruitNinja/CielBrume"
{
    Properties
    {
        _MainTex ("Panorama", 2D) = "grey" {}
        _Tint ("Teinte", Color) = (0.5, 0.5, 0.5, 0.5)
        _Exposure ("Exposition", Range(0, 8)) = 1
        _Rotation ("Rotation", Range(0, 360)) = 0
        _SommetBrume ("Sommet de la nappe de brume (hauteur monde, m)", Float) = 10.8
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half _Exposure;
                float _Rotation;
                float _SommetBrume;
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
                // unity_FogParams.x = densité / racine(ln 2) : exp2(-x²) redonne exp(-(densité·distance)²)
                float x = unity_FogParams.x * max(_SommetBrume - _WorldSpaceCameraPos.y, 0) / max(d.y, 0.02);
                c = lerp(unity_FogColor.rgb, c, exp2(-min(x * x, 60)));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
