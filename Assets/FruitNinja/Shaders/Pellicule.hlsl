// Effet « pellicule des années 80 », calculé à la fin des matériaux du décor : pas de passe plein écran, et tout ce
// qui n'utilise pas ces matériaux (menu, textes, sabres, fruits) reste net et garde ses couleurs.
//  1. lumière : exposition, puis courbe de film (les fortes lumières s'arrondissent au lieu de saturer) ;
//  2. couleur : les verts glissent vers le bleu (bleu pétrole), le noir devient un vert-bleu sombre, jamais 0 ;
//  3. grain et bords assombris, placés selon la direction du regard : identiques pour les deux yeux.
#ifndef FRUITNINJA_PELLICULE_INCLUS
#define FRUITNINJA_PELLICULE_INCLUS

float4 _PelliculeNoir;      // couleur du noir (racine carrée du linéaire) ; w : exposition
float4 _PelliculeBlanc;     // couleur du blanc (idem) ; w : glissement des verts vers le bleu
float4 _PelliculeGrain;     // force du grain, taille d'un motif, décalage de l'image en cours
float4 _PelliculeBords;     // force de l'assombrissement des bords
TEXTURE2D(_PelliculeTexture);      // grain ; lu avec l'échantillonneur partagé d'URP

float3 Pellicule(float3 c, float3 regard)
{
    if (_PelliculeNoir.w <= 0) return c;
    c = max(c, 0) * _PelliculeNoir.w;
    c = saturate(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14));
    float3 s = sqrt(c);
    s.g = lerp(s.g, s.b, _PelliculeBlanc.w);
    s = lerp(_PelliculeNoir.rgb, _PelliculeBlanc.rgb, s);

    float3 v = mul((float3x3)UNITY_MATRIX_V, regard);
    float2 e = v.xy / max(-v.z, 0.05);
    float g = SAMPLE_TEXTURE2D(_PelliculeTexture, sampler_LinearRepeat, e / _PelliculeGrain.y + _PelliculeGrain.zw).r - 0.5;
    s += g * _PelliculeGrain.x * float3(0.9, 0.8, 1.3) * (0.35 + s * (1 - s) * 2.6);       // la couche bleue d'une pellicule est la plus granuleuse
    s *= 1 - _PelliculeBords.x * smoothstep(0.35, 1.5, length(e));
    return s * s;
}
#endif
