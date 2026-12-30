# Rendu — Mini projet VR, Part 2 : gestion des ressources et optimisation mémoire

> Structure calquée sur le sujet (Tasks 1 à 5). Détails techniques : [Pooling](../11-pooling.md), [Addressables](../12-addressables.md), [Mesures](../13-mesures-performances.md).

| Élément | Valeur |
|---|---|
| Projet | https://github.com/LeBN/FruitNinja_XR |
| Scène de démarrage | `Assets/FruitNinja/Scenes/MainMenu.unity` |
| Unity / packages | 6000.4.6f1, Addressables 5.0.0, URP 17.4, OpenXR 1.16.1, XRI 3.4.1 |
| Référence Part 1 | tag `part1-final` (jeu) et `part1-mesure` (+ instrumentation identique à la Part 2) |
| Matériel | Meta Quest 3 (Adreno 740, 8 Go) ; PC i7-11700K, RTX 3080, 64 Go |

Légende : ✅ fait · 🟡 fait en partie · ⏳ à faire par moi (mesure dans le casque).

---

## Task 1 — Object Pooling des fruits et des bombes ✅

1. **Créations / destructions repérées** : `FruitSpawnerManager` faisait `Instantiate` + `Destroy(obj, 1.5 s)` pour chaque fruit, pomme d'or et bombe ; `SwordSlicer` faisait `Destroy` à la coupe. Mesuré en Part 1 : ~60 objets créés **et** détruits par partie de 60 s. Centralisé dans **`ReserveObjets`** : un `UnityEngine.Pool.ObjectPool` **par prefab** (10 fruits, pomme d'or, bombe).
2. **Réutilisation en priorité** : `Prendre` sort une instance inactive ; création seulement si aucune n'est libre. **Stock initial** préparé pendant le chargement : 2 par fruit, 2 pommes d'or, 3 bombes. Justification : pic mesuré de **3 objets en vol** en Normal (8 au plus en Hardcore), répartis sur 10 types. Résultat : **aucun fruit, pomme d'or ou bombe créé pendant les parties** (Part 2, PC : 56 à 65 réutilisations par partie). Les sources de sons et la fumée des canons passent aussi par la réserve, mais **sans stock initial** : 17 à 20 créations dans les premières secondes de chaque partie (Quest), puis elles sont réutilisées. Le texte « -3 » d'une bombe (`PenaltyPopup`) est encore créé puis détruit.
3. **Réinitialisation** (`ObjetPoole` + `ObjetLance`) : position, rotation, échelle du prefab, vitesses linéaire et angulaire, `isKinematic`/gravité/interpolation, colliders et renderers, type, valeur, état (*en vol*, *coupé*, *explosé*, *sorti*), durée de vie de 1,5 s.
4. **Retour au pool** après coupe, explosion, durée de vie écoulée ou sortie de zone (chute 3 m sous le point de départ), et en fin de partie. **Destruction définitive** distincte : pool plein (48), `Vider` (libération Addressables), fermeture de la scène.
5. **Vérifications** (tests automatiques, *Fruity Ninja → Tests*) : fruit touché par les deux sabres dans la même image → **+1** (en Part 1 : +2, chaque sabre ayant sa propre anti-répétition) ; bombe touchée deux fois → **une seule pénalité** ; même instance réutilisée et remise à zéro ; 3 parties Hardcore de suite → **25 objets en réserve après chaque partie, 0 actif**.

> Correction au passage : une bombe devait faire disparaître les fruits en l'air (règle documentée), mais le code de la Part 1 cherchait le tag `Sliceable`, que les fruits n'ont pas. C'est corrigé : les fruits non résolus éclatent avec leur jus, sans donner de points, et retournent à la réserve.

## Task 2 — Object Pooling des effets ✅

1. Les **prefabs FX complets** (jus, explosion) sont réutilisés via `EffetPoole` (pas les particules une à une).
2. À chaque déclenchement : position, **couleurs d'origine rétablies**, particules effacées (`Clear`) puis relancées (`Play`), lumière de l'explosion remise à son intensité.
3. Retour au pool quand toutes les particules sont mortes (`IsAlive`) ou après 3 s. Piège trouvé : la teinte du jus **multipliait** la couleur courante ; sur une instance réutilisée elle se serait accumulée (rouge puis vert = noir). Test : vert après rouge sur la **même instance** = vert pur ✅. 20 jus en 10 images : 20/20 joués, tous rendus ensuite. Le jus prend la couleur de chaque fruit (table `CouleursJus`) : les fruits partagent un matériau blanc, leur couleur vient de la texture.
4. **Morceaux** : EzySlice calcule de **nouveaux maillages** à chaque coupe (ils dépendent du coup). On réutilise le **porte-morceau** (`MorceauFruit` : GameObject, Rigidbody, collider) et on **détruit le maillage calculé** au retour. En Part 1, `Destroy(objet)` laissait ces maillages en mémoire jusqu'au changement de scène : **+110 maillages par partie** (Quest, 83 → ~190) ; Part 2 : **+10 à +18** (morceaux en vol).

**Découpe selon le geste** (ajout) : le plan passe par le point de contact et contient l'axe de la lame et son déplacement ; sous 1,5 m/s, rien n'est coupé. Test : 4 directions × 3 emplacements (centre et deux bords), écart d'angle inférieur à 0,5°.

Extras : fumée des canons et sons 3D passés par la même réserve ; anti-répétition du sabre sans coroutine.

## Task 3 — Addressables pour les effets PCVR et Quest ✅ (chargé dans le casque pendant le banc)

1. Package **Addressables 5.0.0** ; groupes **`FX_PCVR`** et **`FX_Quest`** ; adresses `FX/Jus/PCVR`, `FX/Explosion/PCVR`, `FX/Jus/Quest`, `FX/Explosion/Quest` ; labels `fx`, `pcvr`, `quest`.
2. **Plateforme à l'exécution** : `Application.platform == Android` → `Quest`, sinon `PCVR` (`ChargeurEffets`). Chargement **asynchrone** (`LoadAssetAsync`), utilisation seulement après `Succeeded` (~2,6 s dans l'éditeur au premier chargement).
3. Les prefabs chargés **alimentent les pools** (6 jus, 2 explosions préparés).
4. **Libération** : en quittant la scène, les clones (actifs et rangés) sont détruits, puis les handles libérés **après** la fermeture de la scène (`sceneUnloaded`, `LiberationAddressables`) : aucun clone ne survit à sa ressource.
5. **Builds** : `ConstructionBuilds` n'inclut que les groupes de la plateforme et génère le contenu avant chaque build. Contenu vérifié dans les journaux de build : Quest → `fx_quest` (225 Ko) + `sabre_quest` (1,3 Mo) ; Windows → `fx_pcvr` (407 Ko) + `sabre_pcvr` (5,1 Mo). **Échec du chargement** (adresse absente) testé : message « ÉCHEC… », le jeu continue sans effet, score correct ✅. Build Windows testé (banc complet), avec dans le journal du jeu « effets PCVR : FX_Fruit_Jus_PCVR + FX_Bombe_Explosion_PCVR, chargés en 145 ms » et « Sabre_Visuel_PCVR sur 2 sabre(s) » ; APK Quest testé avec le banc complet dans le casque.

## Task 4 — Un autre prefab adapté aux plateformes : le sabre ✅

1. **Choix** : le sabre est **toujours sous les yeux**, à quelques centimètres : c'est l'objet qui mérite le plus de détail sur PC, et dont les textures pèsent le plus sur le Quest.
2. **Variantes** : même maillage (1 072 triangles) et même matériau de reflet des lames ; **PCVR** : shader du pack et textures **2048 px** ; **Quest** : même shader, textures réduites à **1024 px** (couleur, normales, masque). Mesuré dans le casque : URP Lit ne ferait gagner que 0,06 ms pour deux sabres, l'apparence d'origine est donc gardée ([détail](../12-addressables.md#le-sabre-en-deux-versions), [images des variantes](../images/part2/sabre_variantes.jpg)). Logique, collider, sons et reflet inchangés (seul le visuel est chargé, `BladeShine.Relier`).
3. Groupes **`Sabre_PCVR`** / **`Sabre_Quest`**, adresse `Sabre/{variante}` (`ChargeurSabres`).
4. **Inclus ≠ chargé** : le nom d'un groupe ne filtre rien, c'est **Include In Build** qui décide (réglé par le script de build). La galerie de debug demande les **deux** variantes : celle de l'autre plateforme échoue (« non inclus »), ce qui montre le filtrage. Bundle du sabre : **5,1 Mo** (PC) contre **1,3 Mo** (Quest), soit ~4× moins.

## Task 5 — Analyse des performances et de la mémoire ✅

**Protocole** (identique Part 1 / Part 2) : banc automatique, 3 parties Normal de 60 s, graine fixe, coupe au sommet de chaque fruit et d'une bombe sur trois, retour au menu entre les parties ; builds **Development** ; phases chargement / partie / menu séparées.

### PC (RTX 3080, build Windows, scène `Game_ToonScapes`, 1920×1080 **sans VR**, 90 i/s)

| Indicateur (pendant les parties) | Part 1 | Part 2 |
|---|---|---|
| durée d'image moyenne / centile 99 | 11,1 ms / 11,5 ms | 11,1 ms / 11,4–11,6 ms |
| pire image (parties 1 / 2 / 3) | 40 / 12 / 12 ms | 52 / 12 / 12 ms |
| `Instantiate` max par image | 0,75–0,87 ms | **0,26–0,31 ms** |
| objets lancés créés / réutilisés par partie | 58–62 / 0 | **0 / 54–69** |
| effets créés / réutilisés par partie | 53–58 / 0 | **0 / 49–63** |
| maillages, début → fin de partie | 273 → 373–385 | **274 → 288–296** |
| mémoire Unity en fin de partie | 848–849 Mo | 848–849 Mo |
| mémoire allouée | 96–117 Ko/s | 94–120 Ko/s |
| passages du GC par partie | 3–4 | 3–4 |
| temps GPU moyen | 4,4 ms | 4,4–4,5 ms |
| `Instantiate`, total par partie | 41–44 ms | **2,7–2,8 ms** |
| **chargement** : `Instantiate` total (1 / 2 / 3) | 1,2 / 0,2 / 0,2 ms | 22 / 3,4 / 3,1 ms |
| **chargement** : pire image (1 / 2 / 3) | 134 / 14 / 12 ms | 254 / 14 / 13 ms |
| **au menu** (après la partie 1 / 2) : mémoire | 842 / 842 Mo | 842 / 843 Mo |
| **au menu** : objets Unity ; maillages | 10 966 / 10 966 ; 266 / 266 | 10 961 / 10 961 ; 265 / 265 |

![Durée des images](../images/part2/images_partie2.png)
![Allocations et GC](../images/part2/allocations_gc.png)
![Mémoire et maillages](../images/part2/memoire_maillages.png)
![Créations et réutilisations](../images/part2/creations_reutilisations.png)

### Quest 3 (build autonome, scène `Game`, 72 Hz)

| Indicateur (pendant les parties) | Part 1 | Part 2 |
|---|---|---|
| durée d'image moyenne / centile 99 | 13,9 ms / 15,8–16,0 ms | 13,9 ms / 15,5–15,6 ms |
| pire image (parties 1 / 2 / 3) | 25 / 24 / 25 ms | 22 / **116** / 28 ms |
| images de plus de 1,5 fois la durée normale | 7 / 2 / 5 | 2 / 3 / 1 |
| `Instantiate` max par image | 0,61–0,72 ms | **0,31–0,43 ms** |
| objets lancés créés / réutilisés par partie | 58–67 / 0 | **0 / 58–62** |
| effets créés / réutilisés par partie | 53–58 / 0 | **0 / 48–57** |
| maillages, début → fin de partie | 83 → 185–191 | **84 → 100** |
| mémoire allouée | 104–120 Ko/s | 88–108 Ko/s |
| passages du GC par partie | 2–3 | 2–3 |
| temps GPU médian (OVR Metrics) | 9,8 ms | 9,7 ms |
| `Instantiate`, total par partie | 72–80 ms | **4,4–5,1 ms** |
| mémoire Unity en fin de partie | 1 237–1 312 Mo | 1 252–1 326 Mo |
| **chargement** : `Instantiate` total (1 / 2 / 3) | 0,6 / 0,5 / 0,5 ms | 6,1 / 6,5 / 6,7 ms |
| **chargement** : pire image (1 / 2 / 3) | 46 / 45 / 45 ms | 70 / 50 / 48 ms |
| **au menu** (après la partie 1 / 2) : mémoire | 1 234 / 1 236 Mo | 1 254 / 1 257 Mo |
| **au menu** : objets Unity ; maillages | 9 103 / 9 103 ; 71 / 71 | 9 098 / 9 098 ; 70 / 70 |

![Durée des images sur Quest](../images/part2/quest/images_partie2.png)
![Mémoire et maillages sur Quest](../images/part2/quest/memoire_maillages.png)
![Créations et utilisations sur Quest](../images/part2/quest/creations_reutilisations.png)

**Captures du Profiler** (enregistrements faits sur le Quest, ouverts dans l'éditeur). Deux coupes équivalentes, environ 119 Ko alloués chacune : 1,58 ms en Part 1, 1,13 ms en Part 2.

![Une coupe dans le Profiler](../images/part2/quest/profiler_coupe.png)
![Mémoire dans le Profiler](../images/part2/quest/profiler_memoire.png)

### Version rendue, remesurée le 30 décembre

Les tableaux précédents datent du 28 décembre, avant la brume, l'effet pellicule et les effets de coupe. Même banc, mêmes trois parties, sur la version rendue (`7f1be13`) :

| Indicateur (pendant les parties) | Quest 3, Part 1 | Quest 3, Part 2 | GTX 1060, Part 1 | GTX 1060, Part 2 |
|---|---|---|---|---|
| images par seconde | 72 | 72 | 89 | 78–79 |
| durée d'image moyenne / centile 99 | 13,9 / 15,6–15,8 ms | 13,9 / 15,5–15,8 ms | 11,2 / 12,6–13,4 ms | 12,7–12,9 / 14,5–15,5 ms |
| pire image (parties 1 / 2 / 3) | 25 / 24 / 24 ms | 58 / 24 / 19 ms | 23 / 52 / 26 ms | 30 / 87 / 72 ms |
| temps GPU médian | 9,8 ms | 10,7 ms | 11,0 ms | 12,4–12,6 ms |
| `Instantiate`, total par partie | 67–76 ms | **6,1–8,1 ms** | 38–42 ms | **3,0–4,3 ms** |
| objets lancés créés / réutilisés par partie | 56–67 / 0 | **0 / 58–62** | 58–62 / 0 | **0 / 59–62** |
| maillages, début → fin de partie | 83 → 169–197 | **84 → 112–122** | 273 → 373–385 | 431 → 463–469 |
| mémoire Unity en fin de partie | 1 236–1 311 Mo | 1 276–1 348 Mo | 845–847 Mo | 954–956 Mo |

GTX 1060 : PC portable i5-8300H, GTX 1060 6 Go, 32 Go, Windows 11 ; scène `Game_ToonScapes`, 1920×1080, sans casque. Sur Quest, la puce graphique tourne aussi plus vite en Part 2 (545 MHz contre 492) : l'écart réel est donc un peu plus grand que 0,9 ms.

**Avec le casque (Quest 3 et Link, même PC portable)** : le jeu se comporte comme sur Quest, mais il n'est pas très fluide en décor détaillé. Au moment de se fermer, Windows note un plantage dans `UnityPlayer.dll`, à un autre endroit que celui déjà corrigé ; il n'arrive pas sans casque et n'est pas corrigé.

### Lecture

- **Ce que le pooling change** : plus aucun fruit, bombe, jus ou explosion créé en partie, un coût maximal d'`Instantiate` divisé par 1,5 à 3, et une centaine de maillages de moins gardés en mémoire à la fin d'une partie.
- **Le travail est déplacé** : sur Quest, `Instantiate` passe de 72–80 ms à 4–5 ms par partie, contre 6 ms de plus au chargement.
- **Ce qu'il ne change pas ici** : la fluidité moyenne (les deux versions tiennent déjà 72 et 90 i/s) et le nombre de passages du GC. 98 % des allocations viennent des coupes (environ 120 Ko par coupe, les maillages calculés par EzySlice), que le pooling ne touche pas.
- **Compromis** : 12 à 15 Mo de plus sur Quest en fin de partie (environ 1 %). Les objets rangés n'y sont pour rien : au menu, réserves vides, il reste 20 Mo de mémoire native en plus. Hypothèse : le système Addressables lui-même.
- **Rien ne s'accumule** : à chaque retour au menu, exactement le même nombre d'objets et de maillages.
- **À améliorer, 1** : une image de 430 ms à la fin de la première partie sur Quest, dans les deux versions, absente ensuite. Dans le journal du casque, 402 à 416 ms passent entre le retour du fruit START et l'affichage du classement (16 à 24 ms aux parties suivantes). C'est l'endroit où `Classement.Ajouter` demande la date : sur Android, le premier `DateTime.Now` coûte 200 à 500 ms ([ticket Unity](https://issuetracker.unity3d.com/issues/il2cpp-android-calling-datetime-dot-now-for-the-first-time-when-using-il2cpp-is-cpu-intensive-takes-from-200-to-500-ms)). Ce premier appel se fait maintenant au lancement du jeu (`Classement.PreparerDate`) . Confirmé sur la version rendue : 52 ms au pire à cet endroit, contre 449 ms en Part 1.
- **À améliorer, 2** : un stock initial pour les sons et la fumée.
- **Non expliqué** : une image isolée de 116 ms en Part 2 sur Quest, pendant une coupe, sans GC ni création.
- **Première partie sur PC** : une image longue (40 et 52 ms) dans les deux versions, absente ensuite.

> **Erreur de mesure corrigée.** Mes premières mesures donnaient 14 à 21 GC par partie en Part 1 et 35 à 51 en Part 2 sur PC. La cause était la **console d'erreurs des builds Development** : elle s'ouvre dès qu'une erreur est écrite, puis alloue à chaque image. La capture Profiler l'a montré (`GUI.Repaint`). En Part 1, l'erreur venait du tag `Sliceable` absent ; en Part 2, du reflet lancé sur des sabres désactivés (corrigé). Le banc coupe maintenant cette console et les deux versions ont été remesurées.

**Limites** : une seule série par version ; parties proches mais pas identiques (même graine, 58 à 67 objets lancés en Part 1 et 58 à 62 en Part 2 sur Quest) ; graphiques et captures du 28 décembre, avant la brume, l'effet pellicule et les effets de coupe ; manettes éteintes sur Quest, donc sabres non affichés (coût mesuré à part : environ 0,35 ms de GPU) ; PC sans VR.

### Tests séquentiels et visuels

74 vérifications automatiques, **0 échec** (découpe selon le geste, coup donné près de la main, couleur du jus, double comptage, réutilisation, remise à zéro, durée de vie, effets en rafale, teinte, maillages libérés, 3 parties, échec Addressables).

![Vérifications visuelles](../images/part2/tests_visuels.png)

---

## Tâche en plus — La scène high poly face à une GTX 1060

Outil `AnalyseRendu` (*Fruity Ninja → Analyse*) : balayage 360° depuis le joueur, champ d'un casque (96°), LOD choisi selon la distance.

| Scène | Triangles / image VR (2 yeux, max) | Draw calls max (majorant) | Textures | Triangles de la scène (LOD 0) |
|---|---|---|---|---|
| `Game_ToonScapes` (high poly) | ≈ 651 000 | ≈ 474 | 169 Mo | 1 065 250 |
| `Game` (low poly) | ≈ 56 000 | ≈ 492 | 8 Mo | 79 834 |

Mesuré dans le build PC (une seule vue, ombres comprises) : **≈ 1,55 million de triangles par image**, GPU **4,4 ms** sur RTX 3080 en 1920×1080 (2,4 ms en 1280×720).

**Budgets PC VR de Meta (Rift, carte de référence de la classe GTX 970 / 1060)** : 1 à 2 millions de triangles et 500 à 1 000 draw calls par image, 90 Hz (11,1 ms). Une **GTX 1060 6 Go** (1 280 cœurs, 4,4 TFLOPS, 192 Go/s, 6 Go) est environ **2,6 à 3× moins rapide** qu'une RTX 3080.

- **Géométrie** : en VR, la passe d'ombres + deux yeux porte la scène high poly vers **2 à 3 millions de triangles** : au-dessus du budget d'une GTX 1060.
- **Temps GPU estimé** (ordre de grandeur) : entre les deux résolutions, le temps GPU suit environ 0,8 ms + 1,74 ms par million de pixels. Un rendu stéréo au format Link (≈ 7 millions de pixels) donnerait ≈ 13 ms sur la RTX 3080, donc **≈ 34 à 39 ms** sur une GTX 1060 ; au format Rift S (≈ 3,7 millions de pixels), ≈ 19 à 22 ms. Le budget est de 11,1 ms à 90 Hz. Estimation plutôt pessimiste : à 90 i/s, la RTX 3080 n'est pas chargée à fond et tourne peut-être à fréquence réduite.
- **Mémoire** : 169 Mo de textures + ~90 Mo de maillages tiennent dans 6 Go.
- **Conclusion** : le décor détaillé ne tiendrait très probablement pas 90 Hz en VR sur une GTX 1060; l'option **Décor détaillé : Non** (low poly, ~56 000 triangles) est le réglage le plus sûr, ou il faudrait réduire la distance d'ombre (50 m) et le biais de LOD. Estimation par ratio de performances : à confirmer sur une vraie GTX 1060.
- **Vérifié le 30 décembre sur une vraie GTX 1060** : même sans VR, en 1920×1080, le décor détaillé prend 12,5 ms de GPU par image, au-dessus des 11,1 ms de 90 Hz. Le décor low poly en prend 4,9.

Sources : [Meta — PC VR performance guidelines](https://developers.meta.com/horizon/documentation/native/pc/dg-performance-guidelines/), [TechPowerUp — GTX 1060 6 GB](https://www.techpowerup.com/gpu-specs/geforce-gtx-1060-6-gb.c3250), [PassMark — GTX 1060 vs RTX 3080](https://www.videocardbenchmark.net/compare/GeForce-GTX-1060-3GB-vs-GeForce-RTX-3080/3566vs4282).

---

## Livrables

- **Sources** : ce dépôt (Assets + `.meta`, Packages, ProjectSettings), scripts de pooling (`Scripts/Pooling`), configuration Addressables (`Assets/AddressableAssetsData`), variantes (`Prefabs/Sabre`, prefabs FX).
- **Générer le contenu Addressables et les builds** : menu *Fruity Ninja → Builds* (inclut les bons groupes et génère le contenu) ; ou *Window → Asset Management → Addressables → Groups → Build*.
- **Builds** : release GitHub `part2`.
