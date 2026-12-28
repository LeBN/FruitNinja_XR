// Traînée rouge de la lame. uv.x : 0 sur la lame, 1 au bout ; uv.y : 0 vers la garde, 1 à la pointe.
// Dégradé transparent dans les deux sens, alpha prémultiplié. Compatible Single Pass Instanced.
Shader "FruitNinja/TraineeLame"
{
    Properties
    {
        [HDR] _Couleur ("Rouge", Color) = (1.2, 0.025, 0.03, 1)
        [HDR] _Coeur ("Filet vif, près de la pointe", Color) = (1.7, 0.2, 0.15, 1)
        _Opacite ("Opacité maximale", Range(0, 1)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Trainee"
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
                half _Opacite;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uvForce : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uvForce = float3(v.uv, v.color.a);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float x = i.uvForce.x, y = i.uvForce.y;
                half force = i.uvForce.z;
                half arriere = pow(saturate(1 - x), 1.6);
                half bord = 1 - smoothstep(0.93, 1, y);
                half travers = smoothstep(0, 0.85, y) * bord;
                half filet = smoothstep(0.7, 0.9, y) * bord * arriere;
                half a = saturate(arriere * travers * _Opacite * force);
                half3 c = lerp(_Couleur.rgb, _Coeur.rgb, filet * force * 0.8);
                return half4(c * a, a * 0.9);
            }
            ENDHLSL
        }
    }
}
