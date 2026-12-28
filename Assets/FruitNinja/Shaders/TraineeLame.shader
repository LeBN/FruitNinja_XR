// Traînée rouge de la lame. uv.x : 0 sur la lame, 1 au bout ; uv.y : 0 vers la garde, 1 à la pointe.
// Pleine contre la lame, puis déchirée en mèches qui finissent en pointe ; coeur clair, bords rouges.
// Alpha prémultiplié. Compatible Single Pass Instanced.
Shader "FruitNinja/TraineeLame"
{
    Properties
    {
        [HDR] _Couleur ("Rouge", Color) = (1.0, 0.01, 0.025, 1)
        [HDR] _Coeur ("Coeur clair", Color) = (1.25, 0.42, 0.36, 1)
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
                // Mèches de largeurs inégales, inclinées vers la pointe : leur nombre augmente vers l'extérieur
                float k = (y * y * 0.55 + y * 0.45) * 5 + 0.35 * sin(y * 9) - x * 0.45 + 1;
                float id = floor(k), f = abs(frac(k) * 2 - 1);
                float h = frac(sin(id * 12.9898) * 437.5), vie = 0.5 + 0.5 * sin(_Time.y * (9 + 5 * h) + id * 2.4);
                float plein = 0.12 + 0.3 * h + 0.12 * vie;                               // la traînée est pleine jusque-là
                float reste = 1 - pow(saturate((x - plein) / (0.98 - plein - 0.25 * h)), 0.75);   // largeur de la mèche, 0 à sa pointe
                float d = min(reste - f * smoothstep(plein * 0.6, plein, x), min(y * 6, (1 - y) * 14));
                float doux = fwidth(d) + 0.02;
                half a = smoothstep(0, doux + 0.18, d);
                half coeur = smoothstep(0.12, 0.75, d) * (1 - x) * smoothstep(0.15, 0.7, y);
                a *= lerp(1, 0.35, x) * smoothstep(0, 0.35, y) * _Opacite * saturate(force * 1.5);
                half3 c = lerp(_Couleur.rgb, _Coeur.rgb, coeur * saturate(0.35 + force));
                return half4(c * a, a * 0.8);
            }
            ENDHLSL
        }
    }
}
