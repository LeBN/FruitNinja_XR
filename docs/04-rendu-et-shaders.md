# 4. Rendu et shaders

> **En bref** : une nuit bleue sous une lune rouge, obtenue avec l'URP (Universal Render Pipeline), un éclairage et une **brume précalculés**, un **effet pellicule** calculé dans les matériaux du décor et des **shaders maison**.
> Ce document explique comment l'ambiance est construite et comment elle reste fluide sur Quest.

[← VR et interactions](03-vr-et-interactions.md) · [README](../README.md) · Suivant : [Effets multiplateforme →](05-effets-multiplateforme.md)

---

## Sommaire

- [Construire une ambiance de nuit](#construire-une-ambiance-de-nuit)
- [La brume](#la-brume)
- [L'effet pellicule des années 80](#leffet-pellicule-des-années-80)
- [Le post-traitement](#le-post-traitement)
- [L'éclairage précalculé](#léclairage-précalculé)
- [L'occlusion culling](#locclusion-culling)
- [Les shaders maison](#les-shaders-maison)
- [Les fruits réalistes](#les-fruits-réalistes)
- [La flamme et la traînée](#la-flamme-et-la-traînée)
- [Le décor ToonScapes (high poly)](#le-décor-toonscapes-high-poly)
- [Netteté et performance](#netteté-et-performance)

---

## Construire une ambiance de nuit

Une nuit réussie en jeu n'est pas une scène noire : c'est une scène **bleue et contrastée**, où l'on distingue les formes grâce à quelques sources bien choisies.

| Élément | Réglage | Effet |
|---|---|---|
| **Ciel** | texture générée (`Ciel_NuitEtoilee`) : dégradé bleu nuit, étoiles, lune rouge | donne la direction de la lumière et l'identité visuelle |
| **Lumière de lune** | directionnelle, bleu clair (0,62 ; 0,76 ; 1), intensité 0,9, ombres à **pleine force** | découpe les formes, ombres bien marquées |
| **Lumière d'ambiance** | *Trilight* : ciel bleu, horizon bleu moyen, sol bleu sombre (+20 % pour voir les faces à l'ombre) | les faces non éclairées restent lisibles |
| **Brume** | volume **précalculé** : une nappe basse autour de la clairière, un banc de nuages à l'horizon (voir [La brume](#la-brume)) | ferme l'horizon et ajoute du mystère, en gardant le ciel visible au-dessus de toi |
| **Lucioles** | un système de particules léger, dans le prefab `Ambiance_Nuit` | un peu de vie dans le noir |
| **Lune rouge** | affichée rouge-orangé (1,0 ; 0,40 ; 0,24), comme les reflets des lames | rappel de couleur chaude au milieu du bleu |

> [!TIP]
> **À retenir** : la couleur affichée de la lune (dans le ciel) et la couleur de la lumière qu'elle émet sont **indépendantes**. Ici la lune *paraît* rouge, mais *éclaire* en bleu clair : c'est un choix artistique, pas une contrainte physique.

Brume, pellicule et lucioles sont dans **un seul prefab**, `Prefabs/Environnement/Ambiance_Nuit`, posé au centre de la clairière dans les quatre scènes. Chaque scène n'y ajoute que sa propre texture de brume (champ `volume`).

---

## La brume

### Le concept de base

Une brume a deux effets sur ce qu'on voit à travers elle :

1. elle **cache** une partie de l'objet (sa lumière n'arrive pas en entier jusqu'à l'œil) ;
2. elle **ajoute** sa propre lumière, celle qu'elle reçoit du ciel et de la lune.

Pour chaque pixel, il faut donc deux informations : *combien reste-t-il de l'objet ?* et *quelle lumière la brume ajoute-t-elle ?* Le brouillard d'Unity répond avec une seule couleur et la distance : tout devient gris de la même façon. Une vraie brume n'a pas la même densité partout, et n'est pas éclairée pareil en haut et en bas.

### La technique : calculer une fois, lire en jeu

Calculer une vraie brume pendant le jeu demande d'avancer pas à pas le long de chaque regard : bien trop cher sur Quest. Mais ici le décor, la lune et la clairière ne bougent pas. On fait donc ce calcul **une fois, dans l'éditeur**, comme pour l'éclairage précalculé.

```mermaid
flowchart LR
    R[Réglages du composant Brume] --> C[PrecalculBrume<br/>dans l'éditeur, sur la carte graphique]
    D[Relief du sol + ombre des arbres] --> C
    C --> T[Texture 3D<br/>direction × hauteur du regard × distance]
    T --> S[BrumeHauteur.hlsl<br/>1 lecture par pixel du décor]
```

Chaque case de la texture 3D répond aux deux questions, pour une direction du regard et une distance : la couleur (RVB) est la lumière ajoutée, l'alpha est la part de l'objet encore visible. En jeu, chaque matériau du décor lit cette case à la fin de son calcul (`BrumeMixFog`), et le ciel aussi (`CielBrume`) : les objets lointains et l'horizon reçoivent exactement la même brume, donc **aucune séparation** entre les deux.

| Ce qui est calculé | Comment |
|---|---|
| **Voile** | l'air de la nuit : léger, plus dense près du sol |
| **Nappe** | des nuages bas de 1,6 m, qui commencent à 2 m du centre et sont complets à 7 m |
| **Banc de nuages** | 11 m d'épaisseur, de 22 à 65 m : il ferme l'horizon |
| **Lumière du ciel** | bleue, elle arrive d'en haut et s'éteint vers le sol : le haut de la brume a la couleur du ciel, le bas est sombre |
| **Lumière de la lune** | plus vive et plus chaude quand on regarde vers elle, coupée par les arbres (rais de lumière) |

La brume est **fixe dans le monde** : si tu marches, tu t'en approches, elle ne te suit pas. Une petite ondulation (« souffle ») la fait bouger lentement. Tout près du sol, une **fumée** de 25 cm flotte au-dessus de l'herbe : elle est calculée en direct, mais seulement pour les pixels qui regardent vers le sol sous cette hauteur.

> [!NOTE]
> **Coût.** Par pixel du décor : une lecture 2D (l'ondulation) et une lecture 3D (la brume), plus deux lectures 2D près du sol. Aucune transparence, aucune passe plein écran : c'est ce qui coûterait cher sur la puce du Quest.
>
> **Mesuré sur PC** (RTX 3080, 1920×1080, même partie automatique avec l'exe du 28 décembre puis avec celui du 29) : tous les ajouts d'image, brume et effet pellicule compris, coûtent **0,38 ms par image** dans les deux décors. La carte change d'horloge selon le travail demandé : les temps sont donc ramenés à la même fréquence, 1 900 MHz.
>
> **Pas encore mesuré sur Quest.** Le 28 décembre, avant ces ajouts, sa puce graphique était déjà occupée à environ 80 % (9,7 ms par image au niveau 3).

### Les réglages, et lesquels demandent un recalcul

| Dans l'Inspector de `Ambiance_Nuit` | Effet visible |
|---|---|
| « Précalculé : … » (densité, épaisseurs, distances, couleurs du ciel et de la lune) | **aucun tant que la brume n'est pas recalculée** : ouvre la scène, puis menu **Fruity Ninja → Recalculer la brume de la scène ouverte** |
| « En direct » (perte de couleur, silhouettes, souffle, fumée, halo de la lune) | immédiat |

> [!WARNING]
> Si tu déplaces des arbres ou modifies le sol, recalcule la brume de la scène, comme pour l'éclairage. `MainMenu` et `Game` partagent la même texture ; les deux scènes ToonScapes ont chacune la leur.

---

## L'effet pellicule des années 80

La référence est mon fond d'écran, lui-même inspiré de la dark fantasy filmée des années 80. Le profil a été cherché dans les fiches techniques de ces films :

| Film | Matériel trouvé | Source |
|---|---|---|
| *Conan the Barbarian* (1982) | Arriflex 35 BL, optiques Todd-AO, pellicule Eastman 5247 | [ShotOnWhat](https://shotonwhat.com/conan-the-barbarian-1982) |
| *The NeverEnding Story* (1984) | Arriflex 35 BL3 et 35 III, Eastman 5247 et 5293 | [ShotOnWhat](https://shotonwhat.com/the-neverending-story-1984) |
| *Excalibur* (1981) | Arriflex 35 BL3 ; lumière émeraude | [ShotOnWhat](https://shotonwhat.com/excalibur-1981), [MoMA](https://www.moma.org/calendar/events/570) |
| *The Keep* (1983) | Arriflex 35 BL3, anamorphiques JDC Xtal Xpress | [ShotOnWhat](https://shotonwhat.com/the-keep-1983) |

Les nuits bleues viennent souvent d'un éclairage « lumière du jour » filmé sur une pellicule prévue pour la lumière chaude des studios, et une lune basse est vraiment rouge ([Neil Oseman](https://neiloseman.com/?p=11788)).

> [!NOTE]
> **Ce qui n'a pas été trouvé** : les courbes de couleur et de grain exactes de ces pellicules, et le matériel de *Legend* (1985). L'effet reprend donc leur **comportement connu**, pas un profil mesuré.

`Pellicule.hlsl` l'applique en trois temps, à la fin des matériaux du décor :

1. **lumière** : exposition, puis courbe de film. Les fortes lumières s'arrondissent au lieu de saturer ;
2. **couleur** : les verts glissent vers le bleu (bleu pétrole), et le noir devient un vert-bleu sombre, jamais 0. C'est ce qui colore les ombres ;
3. **grain et bords** : le grain change 24 fois par seconde comme au cinéma, il est plus fort dans le bleu (la couche la plus granuleuse d'une pellicule), et les bords de l'image s'assombrissent un peu.

**Pourquoi dans les matériaux, et pas par-dessus l'image ?** Un filtre plein écran relit toute l'image, ce que le Quest supporte mal, et il s'appliquerait aussi au menu. Ici, tout ce qui n'utilise pas les matériaux du décor (menu, textes, sabres, fruits, bombes) reste **net et garde ses couleurs**. Il n'y a aucun flou.

L'option **Effet pellicule** des Paramètres le coupe : il ne reste alors que l'exposition et la courbe de film. Les réglages sont sur `Ambiance_Nuit`, composant `Pellicule`.

---

## Le post-traitement

Du profil `PostProcess_Nuit` (dans `Assets/Settings`), il ne reste qu'un effet actif, le **bloom** :

| Effet | Réglage | Pourquoi |
|---|---|---|
| Bloom | intensité 2, **seuil 1,5**, plafond 8, teinte rouge | halo autour des lames, des textes lumineux et de la lune ; les textes blancs posés sur le bois restent nets |

Le tonemapping, l'exposition et le contraste de la Part 1 y sont encore, mais **désactivés** : leur travail est fait dans les matériaux du décor par l'effet pellicule. Les réactiver appliquerait la courbe de film deux fois.

### Les « éclairs » du bloom sur Quest

Dans le casque uniquement, des points des arbres et des plantes ToonScapes s'illuminaient brutalement, quelle que soit l'intensité du bloom.

**Première tentative (insuffisante)** : *Stop NaN* sur la caméra et bloom plafonné (`clamp` = 8). Le halo a diminué, mais les points brillaient toujours : le pixel lui-même était déjà trop lumineux **avant** le post-traitement.

**Cause trouvée dans le shader de végétation** : son reflet secondaire calcule `normalize(vue + lumière)`. Ce vecteur s'annule quand on regarde une feuille à contre-jour, face à la lune : la normalisation d'un vecteur nul donne un pixel **invalide (NaN)**. Sur PC, il est éliminé ; sur Quest, l'image HDR est stockée dans un format compact (R11G11B10) où ce pixel devient la **valeur maximale** : un blanc éclatant, qui n'est plus « invalide » et échappe donc à Stop NaN.

**Correction à la source** : des copies de nuit des matériaux de végétation (`Materiaux/ToonScapes/Vegetation/*_Nuit`) avec le **reflet secondaire coupé**. Il était à peine visible la nuit, et le pack n'est pas modifié. Stop NaN et le plafond du bloom restent en place, par sécurité.

> [!TIP]
> **À retenir** : un `normalize()` sur un vecteur qui peut s'annuler (demi-vecteur, différence de positions) est une source classique de NaN. Sur mobile, ces NaN ne se voient pas toujours comme du noir : selon le format de l'image, ils peuvent devenir des points blancs.

---

## L'éclairage précalculé

### L'idée

Calculer la lumière **pendant le jeu** coûte cher, surtout la lumière **indirecte** (celle qui rebondit sur le sol et les rochers) et l'**occlusion ambiante** (l'assombrissement dans les recoins). Comme le décor ne bouge pas, on peut la calculer **une fois pour toutes** dans l'éditeur et la stocker dans des textures : les *lightmaps*.

### Le choix fait ici : « Baked Indirect »

```mermaid
flowchart LR
    Lune[Lumière de lune<br/>mode Mixed] -->|directe| TR[Temps réel<br/>ombres + ombrage toon]
    Lune -->|indirecte| LM[Lightmaps<br/>+ occlusion ambiante]
    Amb[Ambiance Trilight] --> LM
    LM --> Sol[Sol, rochers, falaises, collines]
    TR --> Tout[Tous les objets]
```

| Ce qui est **précalculé** | Ce qui reste **en temps réel** |
|---|---|
| lumière indirecte et occlusion ambiante du sol, des rochers, des falaises et des collines | lumière directe de la lune et ses ombres, pour tous les objets |
| sonde de reflets de la zone de jeu | fruits, sabres, canons, végétation |

Réglages (`Assets/FruitNinja/Reglages/Eclairage_Nuit.lighting`) : lightmapper GPU progressif, 3 texels/m, lightmaps de 2048 px compressées, occlusion ambiante sur 1,5 m, indirect ×1,8.

> [!WARNING]
> **Le premier essai était raté, et c'est instructif.** En mode *Subtractive* avec des sondes de lumière, la lumière directe de la lune n'éclairait plus la végétation, et les sondes, très bouchées par la forêt et les collines, étaient 5 à 10 fois plus sombres que l'ambiance réglée à la main : les arbres sont devenus noirs.
> Le mode *Baked Indirect*, qui garde la lune en temps réel et exclut la végétation du précalcul, a permis de garder l'ambiance tout en ajoutant l'occlusion.

### Pourquoi la végétation est exclue

Un arbre a des milliers de petites feuilles : précalculer sa lumière demanderait d'énormes lightmaps. On le laisse éclairé en temps réel par la lune et l'ambiance, comme avant.

---

## L'occlusion culling

Dans une forêt, la plupart des objets sont **cachés derrière d'autres** (rochers, collines, troncs). Sans précaution, le GPU les dessine quand même.

L'occlusion culling précalcule, pour chaque zone de la scène, ce qui peut être visible. En jeu, la caméra ne dessine plus ce qui est caché. Le décor statique est marqué *Occluder* (il cache) et *Occludee* (il peut être caché). La végétation n'est qu'*Occludee*, car ses feuillages sont troués et ne cachent pas vraiment.

> [!NOTE]
> Le **static batching** (fusion des objets statiques en gros maillages) avait aussi été activé, puis **retiré** : il stockait une copie fusionnée de centaines d'arbres dans chaque scène et avait **doublé l'APK** (de 221 à 404 Mo), pour un gain faible, puisque l'URP regroupe déjà les rendus avec le SRP Batcher.

---

## Les shaders maison

Tous sont dans `Assets/FruitNinja/Shaders/`, écrits en HLSL pour l'URP et compatibles Single Pass Instanced.

| Shader | Utilisé pour | Principe |
|---|---|---|
| `BladeShine` | reflet sur les lames au départ | une bande blanche parcourt la lame en fonction d'un paramètre animé de 0 à 1 |
| `Phantom` | fantôme du fruit de difficulté choisi | translucide, plus opaque sur les bords (effet Fresnel) |
| `ParticleMask` | toutes les particules (jus, explosion, fumée) | lit un canal d'une texture comme masque × couleur de la particule ; additif ou transparent |
| `OrReflet` | pomme d'or | or entièrement métallique : reflet de l'environnement **précalculé dans une cubemap** |
| `LitBrume` | décor low poly | le shader *Lit* d'URP, dont seul le calcul du brouillard change |
| `CielBrume` | ciel étoilé | panorama vu à travers la même brume que les objets |
| `FruitRealiste` | fruits dans le décor détaillé | relief, rugosité et reflets de vraies peaux (voir plus bas) |
| `FeuCoupe` | flamme des coupes rapides | une simulation de feu jouée image par image, recolorée en rouge |
| `TraineeLame` | croissant rouge derrière la lame | plein contre la lame, déchiré en mèches vers le bout |
| `Interface3D`, `Aura` | menus en relief et leur halo | voir [Interface](07-interface.md#linterface-en-3d) |
| `Luciole` | lucioles | un point doux additif, sans texture |

Deux fichiers `.hlsl` contiennent les calculs partagés : `BrumeHauteur.hlsl` (la brume) et `Pellicule.hlsl` (l'effet pellicule). Un matériau du décor n'a qu'à appeler `BrumeMixFog(couleur, …)` à la fin de son calcul pour recevoir les deux.

> [!WARNING]
> Un matériau est limité à **16 échantillonneurs** de textures sur Quest, et les rochers ToonScapes en utilisent déjà 14. La brume et le grain lisent donc leurs textures avec un échantillonneur **partagé** d'URP (`sampler_LinearRepeat`). Sans cela, les rochers ne compilaient plus pour le Quest.

### Zoom : la pomme d'or « or métallique »

<img src="images/pomme-or.jpg" width="80%" alt="Pomme d'or métallique qui reflète le décor, à côté d'une pomme normale">

Un métal n'a presque pas de couleur propre : **il reflète son environnement teinté de sa couleur**. La nuit, un vrai reflet en temps réel serait quasi noir, et coûteux. La solution :

1. une **cubemap par décor** (`Cubemap_Reflet_Or_LowPoly`, `Cubemap_Reflet_Or_HighPoly`) est capturée **une fois** depuis la zone de jeu ; le composant `CubemapOr` de chaque scène la fournit au shader (texture globale), et elle sert aussi de **reflet d'environnement** et d'image de la **sonde de reflets** (mode *Custom*) de la scène : les lames reflètent exactement la même image que la pomme d'or ;
2. le shader calcule la direction du reflet (`reflect(-vue, normale)`) et lit la cubemap dans cette direction ;
3. il teinte le résultat en or et ajoute le reflet de la lune et des bords plus brillants (effet Fresnel).

```hlsl
float3 r = reflect(-v, n);
half3 env = SAMPLE_TEXTURECUBE(_RefletOrGlobal, sampler_RefletOrGlobal, r).rgb;
half3 c = _Teinte.rgb * (env * _Intensite + _Ambiant);   // métal : reflet teinté
```

Une seule texture lue par pixel : c'est aussi léger qu'un matériau simple, y compris sur Quest.

---

## Les fruits réalistes

Dans le décor détaillé, les fruits gardent leur forme low poly et leurs couleurs, mais leur **peau** devient réaliste : pores de l'agrume, graines de la fraise, grain mat de la pêche, vernis de la cerise.

| Étape | Où |
|---|---|
| Une texture de peau par fruit : relief (R, G), rugosité (B), nuances de couleur (A) | `Textures/Fruits/Tex_Peau_*`, un matériau par fruit dans `Materiaux/Fruits/` |
| Quelle peau pour quel fruit | `Resources/PeauxFruits` : une table maillage → matériau |
| Le remplacement, au réveil du fruit | `PeauxFruits.Habiller`, seulement si `Decor.Detaille` |

Les modèles du pack n'ont pas d'UV dépliés : toute la surface d'un fruit lit un seul pixel de palette. La peau est donc **projetée sur trois axes** (triplanaire) dans le repère du fruit : elle ne s'étire pas, et le motif reste en place sur les morceaux après la coupe.

---

## La flamme et la traînée

**La flamme** apparaît sur la face coupée au-dessus de 7 m/s. `FeuCoupe.cs` pose un seul rectangle au milieu de la face ; le shader le tourne vers le joueur et y joue une **vraie simulation de feu** (60 images en boucle, Unity Labs, CC0).

L'astuce : la texture ne contient pas de couleur, seulement la **chaleur**. Le shader choisit la couleur selon cette chaleur : rouge sombre, rouge vif, puis cœur clair. Le vert et le bleu n'arrivent qu'à la toute fin, donc jamais d'orange. Deux images successives sont mélangées, pour que le mouvement reste fluide à 72 ou 90 images par seconde. Quand le morceau vole, la pointe de la flamme prend du retard : elle se couche.

**La traînée** (`TraineeLame.cs`) est un maillage reconstruit à chaque image à partir des dernières positions de la lame. Chaque point de la lame garde sa propre longueur de traînée : nulle à la garde, la plus longue à la pointe, qui va plus vite. C'est ce qui dessine le croissant. Elle n'apparaît que lorsque la lame siffle (voir [Audio](06-audio.md#le-vent-de-la-lame)).

| Pour changer… | Où |
|---|---|
| la couleur ou la taille de la flamme | matériau `Mat_Coupe_Feu` (rouge, cœur, largeur, hauteur, images par seconde) |
| la vitesse à partir de laquelle ça brûle, la durée | `Resources/ReglagesSabre` : `vitesseFeu`, `dureeFeu` |
| la longueur et la courbe de la traînée | `Resources/ReglagesSabre` : `dureeTrainee`, `courbeTrainee` |

---

## Le décor ToonScapes (high poly)

Le pack ToonScapes – Spring Isles fournit ses propres **shaders URP** (générés avec Amplify Shader Editor) avec un ombrage *toon* (une rampe de couleurs à la place d'un dégradé réaliste). Les copies de scènes l'utilisent tel quel, avec quelques ajustements pour la nuit :

| Élément | Ajustement |
|---|---|
| Sol | herbe de terrain du pack, shader `SurfaceTop` (projection vue du dessus, tuile de 1 m), peu de reflets |
| Touffes d'herbe | copie du matériau : normale inversée, brillance 0,84 → 0,1 |
| Montagnes et collines de fond | copie des matériaux **sans la brume de hauteur intégrée**, réglée pour le jour, qui les délavait |
| Arbres et plantes | copies de nuit **sans reflet secondaire** (source des éclairs sur Quest, voir plus haut) |

Les matériaux ajustés sont des **copies** dans `Assets/FruitNinja/Materiaux/ToonScapes/`.

> [!IMPORTANT]
> **Les shaders du pack, eux, sont complétés sur place.** Pour que ses arbres et ses rochers reçoivent la brume, `BrumeToonScapes.cs` remplace dans chaque shader la ligne du brouillard d'Unity par l'appel à `BrumeMixFog`, et ajoute l'inclusion du fichier : deux lignes par shader. Comme le pack n'est pas dans le dépôt, cela se fait automatiquement à l'ouverture du projet, une seule fois. Pour revenir en arrière, réimporte le pack.

---

## Le décor low poly lissé

Les modèles du pack *Simple Nature Pack* importaient leurs normales **facettées** depuis le FBX, et les sols ignoraient leur angle de lissage, car Unity privilégiait les groupes de lissage du fichier. Tous les modèles calculent maintenant leurs normales **selon l'angle** (`Normals: Calculate`, `Smoothing Source: From Angle`) :

| Modèles | Angle | Résultat |
|---|---|---|
| arbres, buissons, rochers, fleurs, champignons… | 60° | feuillages arrondis ; les grandes arêtes des rochers restent vives |
| sols et collines | 180° | relief entièrement doux |

L'éclairage précalculé des deux scènes low poly a été refait après ce changement, puisqu'il dépend des normales.

---

## Netteté et performance

| Réglage | PC | Quest | Pourquoi |
|---|---|---|---|
| Échelle de rendu | 100 % | 100 % (au lieu de 80 %) | l'interface et les textes étaient flous sur Quest |
| MSAA | 4x | 4x | bords nets, indispensable en VR |
| Textures d'interface | mipmaps + filtrage trilinéaire, anisotrope 8x | ASTC 4x4 (haute qualité) | pas de scintillement quand on regarde l'interface de biais ou de loin |
| Textures ToonScapes | taille d'origine | limitées à 2048 px, ASTC 6x6 | mémoire et taille de l'APK |

---

[← VR et interactions](03-vr-et-interactions.md) · [README](../README.md) · Suivant : [Effets multiplateforme →](05-effets-multiplateforme.md)
