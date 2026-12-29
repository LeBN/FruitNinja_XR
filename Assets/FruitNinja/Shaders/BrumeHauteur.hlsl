// Brume de nuit du décor. Elle est précalculée dans l'éditeur (PrecalculBrume.cs) : une texture 3D donne, pour chaque
// direction du regard et chaque distance, la lumière que la brume ajoute et la part de l'objet encore visible.
// Chaque matériau du décor la lit une fois, à la fin de son calcul : aucune transparence, aucune passe en plus.
// Tout est fixe dans le monde. Valeurs fournies par le composant Brume ; sans lui, brouillard normal d'Unity.
#ifndef FRUITNINJA_BRUME_INCLUS
#define FRUITNINJA_BRUME_INCLUS
#include "Assets/FruitNinja/Shaders/Pellicule.hlsl"

float4 _BrumeActive;        // actif, perte de couleur, 1/distance de cette perte, souffle
float4 _BrumeCentre;        // yeux du joueur au centre de la clairière ; w : 1/première distance
float4 _BrumeLecture;       // distance -> profondeur dans la texture (facteur, décalage), finesse vers l'horizon, échelle
float4 _BrumeFumee;         // densité, hauteur (m), altitude du sol (m) ; w : assombrissement des silhouettes
float4 _BrumeCiel;          // lumière du ciel
float4 _BrumeLuneDir;
float4 _BrumeAureole;       // halo de pellicule autour de la lune ; w : finesse
// Lues avec sampler_LinearRepeat, partagé par URP : un matériau est limité à 16 échantillonneurs et les rochers
// de ToonScapes en utilisent déjà 14.
TEXTURE3D(_BrumeVolume);
TEXTURE2D(_BrumeNuages);    // R, G : ondulation ; B : dessin de la fumée au sol

float4 LireBrume(float3 dir, float dist)
{
    // Point moyen de la brume traversée, vu depuis le centre de la clairière : chaque oeil le voit un peu
    // différemment, la brume a donc du relief devant les objets.
    float3 q = _WorldSpaceCameraPos + dir * min(dist * 0.8, 25) - _BrumeCentre.xyz;
    float pente = q.y / max(length(q.xz), 1e-3), v = pente / (abs(pente) + _BrumeLecture.z);
    // Hauteur et distance s'arrêtent à la dernière case de la texture ; seul le tour d'horizon se répète
    float3 uvw = float3(atan2(q.z, q.x) * INV_TWO_PI, 0.5 + 0.5 * clamp(v, -0.99, 0.99),
                        min(log2(max(dist * _BrumeCentre.w, 1)) * _BrumeLecture.x + _BrumeLecture.y, 1 - _BrumeLecture.y));
    // Souffle : la brume ondule lentement (de moins en moins quand on lève ou baisse les yeux)
    float2 s = SAMPLE_TEXTURE2D_LOD(_BrumeNuages, sampler_LinearRepeat, float2(uvw.x * 5 + _Time.y * 0.004, uvw.y * 1.5 - _Time.y * 0.003), 0).rg - 0.5;
    v = 1 - abs(v);
    uvw.xy += s * float2(0.010, 0.030 * v * v) * _BrumeActive.w;
    return SAMPLE_TEXTURE3D_LOD(_BrumeVolume, sampler_LinearRepeat, uvw, 0);
}

/// Fumée au ras du sol, lue à sa propre hauteur : elle flotte au-dessus de l'herbe et s'arrête sur les troncs
float3 AjouterFumee(float3 couleur, float3 dir, float dist)
{
    float versPlan = _BrumeFumee.z + _BrumeFumee.y - _WorldSpaceCameraPos.y;       // du regard au dessus de la fumée
    float dedans = saturate((versPlan - dir.y * dist) / _BrumeFumee.y);             // 1 au sol, 0 au-dessus de la fumée
    if (dir.y >= 0 || dedans <= 0) return couleur;
    float2 p = _WorldSpaceCameraPos.xz + dir.xz * clamp(versPlan / dir.y, 0, dist), d = _Time.y * float2(-0.16, 0.11);
    // Deux dessins de fumée qui glissent l'un sur l'autre : le motif change sans cesse
    float f1 = SAMPLE_TEXTURE2D_LOD(_BrumeNuages, sampler_LinearRepeat, (p + d) / 7.3, 0).b;
    float f2 = SAMPLE_TEXTURE2D_LOD(_BrumeNuages, sampler_LinearRepeat, (p.yx - d * 0.7) / 4.9 + f1 * 0.10, 0).b;
    float volutes = smoothstep(0.55, 2.0, f1 + f2) * dedans;
    float a = 1 - exp(-_BrumeFumee.x * _BrumeFumee.y * volutes / max(-dir.y, 0.2));
    return lerp(couleur, _BrumeCiel.rgb * (0.6 + 0.5 * volutes), a);
}

/// Remplace MixFog dans les matériaux du décor
float3 BrumeMixFog(float3 couleur, float fogCoord, float3 posWS)
{
    if (_BrumeActive.x <= 0) return MixFog(couleur, fogCoord);
    float3 v = posWS - _WorldSpaceCameraPos;
    float dist = max(length(v), 0.01);
    float3 dir = v / dist;
    // La nuit efface les couleurs lointaines, puis les assombrit : des silhouettes devant la brume
    float nuit = 1 - exp(-dist * _BrumeActive.z);
    float gris = dot(couleur, float3(0.25, 0.55, 0.20));
    couleur = lerp(couleur, gris * float3(0.72, 1.0, 1.22), _BrumeActive.y * nuit) * (1 - _BrumeFumee.w * nuit);
    couleur = AjouterFumee(couleur, dir, dist);
    float4 b = LireBrume(dir, dist);
    return Pellicule(couleur * b.a + b.rgb * _BrumeLecture.w, v);
}

/// Pour les matériaux qui n'avaient pas de brouillard
float3 BrumeSeule(float3 couleur, float3 posWS)
{
    return _BrumeActive.x <= 0 ? couleur : BrumeMixFog(couleur, 0, posWS);
}

float3 BrumeCiel(float3 couleur, float3 dir)
{
    if (_BrumeActive.x <= 0) return couleur;
    // Halo rouge de la pellicule autour de la lune : la lumière vive rebondit au dos du film (« halation »)
    float c = saturate(dot(dir, _BrumeLuneDir.xyz));
    couleur *= 1 + float3(6.0, 2.6, 2.0) * exp((c - 1) * 2500);      // la lune elle-même : plus vive et plus rouge que le ciel
    couleur += _BrumeAureole.rgb * (exp((c - 1) * _BrumeAureole.w) + 0.35 * exp((c - 1) * _BrumeAureole.w * 0.12));
    float4 b = LireBrume(dir, 1000);
    return Pellicule(couleur * b.a + b.rgb * _BrumeLecture.w, dir);
}
#endif
