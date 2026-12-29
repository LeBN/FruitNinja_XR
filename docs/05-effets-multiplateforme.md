# 5. Effets multiplateforme (PCVR et Quest)

> **En bref** : chaque effet de particules existe en **deux prefabs**, une version **PCVR** complète et une version **Quest** allégée. Chaque build ne contient que la sienne, et le jeu la charge au lancement par son adresse (Part 2, [Addressables](12-addressables.md)).

[← Rendu et shaders](04-rendu-et-shaders.md) · [README](../README.md) · Suivant : [Audio →](06-audio.md)

---

## Sommaire

- [Pourquoi deux versions ?](#pourquoi-deux-versions-)
- [Ce qui change entre les deux](#ce-qui-change-entre-les-deux)
- [Comment le bon effet est choisi](#comment-le-bon-effet-est-choisi)
- [Le shader des particules](#le-shader-des-particules)
- [Faire la même chose pour un nouvel effet](#faire-la-même-chose-pour-un-nouvel-effet)
- [Ce qu'il reste à mesurer](#ce-quil-reste-à-mesurer)

---

## Pourquoi deux versions ?

| | PC VR | Quest autonome |
|---|---|---|
| Qui calcule l'image ? | la carte graphique du PC (ici une RTX 3080) | la puce mobile du casque |
| Temps par image | **11,1 ms** à 90 Hz | **13,9 ms** à 72 Hz (cadence du jeu sur Quest), pour les **deux yeux ensemble** |

Sur Quest, ce qui coûte le plus avec les particules, ce n'est pas leur **nombre** en soi, c'est le **remplissage**. Chaque particule est un carré transparent ; quand plusieurs grandes particules se superposent devant la caméra, le GPU calcule **les mêmes pixels plusieurs fois**. C'est l'*overdraw*, et les GPU mobiles y sont très sensibles.

> [!TIP]
> **À retenir** : pour alléger un effet sur mobile, on retire d'abord les **grandes particules transparentes qui couvrent l'écran** (halos, brumes), avant de compter les petites étincelles.

---

## Ce qui change entre les deux

<table>
<tr><th></th><th>PCVR</th><th>Quest</th></tr>
<tr><td><b>Jus</b></td>
<td><img src="images/fx-jus-pcvr.jpg" width="100%" alt="Jus PCVR"></td>
<td><img src="images/fx-jus-quest.jpg" width="100%" alt="Jus Quest"></td></tr>
<tr><td><b>Explosion</b></td>
<td><img src="images/fx-explosion-pcvr.jpg" width="100%" alt="Explosion PCVR"></td>
<td><img src="images/fx-explosion-quest.jpg" width="100%" alt="Explosion Quest"></td></tr>
</table>

| Paramètre | Jus PCVR | Jus Quest | Explosion PCVR | Explosion Quest |
|---|---|---|---|---|
| Couches (Particle Systems) | 5 | 3 | 9 | 4 |
| Particules max simultanées | 134 | 27 | 106 | 22 |
| Nombre de particules par burst | d'origine | ×0,4 | d'origine | ×0,4 |
| Durée de vie | d'origine | ×0,7 | d'origine | ×0,7 |
| Module Noise | oui | non | non | non |
| Lumière dynamique (flash) | non | non | oui | non |
| Collisions de particules | non | non | non | non |
| Textures sur Android | – | 256 px max, ASTC 6×6 | – | 256 px max, ASTC 6×6 |

Pourquoi chaque réduction :

| Réduction | Raison |
|---|---|
| Moins de couches | on retire surtout les halos et brumes, la cause principale de l'overdraw |
| Bursts ×0,4, durée de vie ×0,7 | moins de particules vivantes en même temps |
| Pas de module Noise | il recalcule la trajectoire de chaque particule à chaque image (calcul CPU) |
| Pas de lumière dynamique | une lumière temps réel en plus coûte cher sur mobile ; le flash visuel suffit |
| Textures 256 px en ASTC | moins de mémoire et de bande passante (ASTC est le format compressé natif du Quest) |
| Pas de collisions | inutiles pour un effet de 0,5 s, et coûteuses |

Le plus important est que l'effet reste **lisible** : on voit toujours l'éclaboussure à la couleur du fruit et le flash orange de la bombe.

---

## Comment le bon effet est choisi

Trois moments, trois mécanismes (détails dans le [document 12](12-addressables.md)) :

1. **Au build**, `ConstructionBuilds` n'inclut que le groupe Addressables de la plateforme (`FX_PCVR` ou `FX_Quest`) : l'autre variante n'est même pas dans l'application.
2. **Au lancement de la scène**, `ChargeurEffets` demande la variante de la plateforme par son adresse (`FX/Jus/Quest`, `FX/Explosion/PCVR`…) :

   ```csharp
   public static string Variante => Application.platform == RuntimePlatform.Android ? "Quest" : "PCVR";
   ```

3. **Pendant la partie**, le sabre joue l'effet avec `EffetsJeu.Jouer(...)` : il ne sait pas quelle variante c'est. Si le chargement a échoué, l'appel est ignoré et le jeu continue sans l'effet.

- **Contrôle** : au lancement, le journal du jeu écrit la variante chargée (`[Addressables] effets Quest : FX_Fruit_Jus_Quest + …`).
- **Dans l'éditeur**, `Application.platform` vaut `WindowsEditor` : on voit toujours les effets et les sabres **du PC**, même avec Android comme plateforme active. Pour regarder la version Quest, ouvrir la galerie de debug (`Debug_Fruits`) : ses boutons d'effets jouent les deux variantes côte à côte.

> [!NOTE]
> En Part 1, le choix se faisait **à la compilation** avec `PlatformFx` (`#if UNITY_ANDROID`), et les deux variantes partaient dans les deux builds. `PlatformFx.IsQuest` sert encore pour deux petites choses : le décor par défaut (`Parametres.HighPoly`) et le nombre d'étincelles à l'apparition de START (24 sur Quest, 48 sur PC). Comme il suit la plateforme **active** de l'éditeur, ces deux-là changent dès qu'on passe sur Android.

---

## Le shader des particules

Les effets d'origine (pack **Vefects**) utilisaient des shaders du pipeline *Built-in*, qui s'affichent **en rose** en URP. Plutôt que d'ajouter un pack de conversion, un shader léger a été écrit : `FruitNinja/ParticleMask`.

```hlsl
half mask = saturate(dot(tex, _Channel));   // un canal de la texture sert de masque
half4 col = i.color * _Tint;                // couleur de la particule × teinte
half a = saturate(col.a * mask);
// prémultiplié : additif (Blend One One) ou transparent (Blend One OneMinusSrcAlpha)
```

Il est commun aux deux versions, compatible Single Pass Instanced, et ne fait qu'une lecture de texture par pixel.

---

## Faire la même chose pour un nouvel effet

1. **Dupliquer** le prefab de l'effet et l'appeler `…_Quest`.
2. Dans la copie, **retirer** les couches les plus grandes et les plus transparentes, puis **réduire** les bursts, la durée de vie et le nombre maximal de particules.
3. **Couper** le module Noise, les lumières et les collisions.
4. Sur les textures utilisées, régler la **taille max et le format pour Android** (onglet de la plateforme dans l'import).
5. Cocher **Addressable** sur les deux prefabs, donner une adresse par variante (`FX/MonEffet/PCVR`, `FX/MonEffet/Quest`) et ranger chacun dans le groupe de sa plateforme (`FX_PCVR`, `FX_Quest`).
6. Ajouter l'effet à `EffetsJeu.Type` (et agrandir le tableau `prefabs`), le charger dans `ChargeurEffets` comme le jus, puis le déclencher avec `EffetsJeu.Jouer(...)`.
7. **Mesurer dans le casque** (voir ci-dessous).

---

## Ce qu'il reste à mesurer

L'allègement a été fait **par principe**, à partir des causes connues de lenteur sur mobile. Il reste à le **prouver par la mesure** :

- lancer le jeu sur Quest avec l'**OVR Metrics Tool** (FPS, temps GPU) ;
- couper plusieurs fruits et une bombe d'affilée pour obtenir le **pire cas** ;
- comparer avec les effets PCVR forcés sur Quest.

C'est cette mesure qui dira si l'allègement était **nécessaire et suffisant**. Elle fait aussi le lien entre la Task 3 (effets) et la Task 4 (tests) du TP.

---

[← Rendu et shaders](04-rendu-et-shaders.md) · [README](../README.md) · Suivant : [Audio →](06-audio.md)
