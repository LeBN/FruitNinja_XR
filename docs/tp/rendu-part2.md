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
2. **Réutilisation en priorité** : `Prendre` sort une instance inactive ; création seulement si aucune n'est libre. **Stock initial** préparé pendant le chargement : 2 par fruit, 2 pommes d'or, 3 bombes. Justification : pic mesuré de **3 objets en vol** en Normal (8 au plus en Hardcore), répartis sur 10 types. Résultat : **aucun fruit, pomme d'or ou bombe créé pendant les parties** (Part 2, PC : 56 à 65 réutilisations par partie). Le texte « -3 » d'une bombe (`PenaltyPopup`) est encore créé puis détruit.
3. **Réinitialisation** (`ObjetPoole` + `ObjetLance`) : position, rotation, échelle du prefab, vitesses linéaire et angulaire, `isKinematic`/gravité/interpolation, colliders et renderers, type, valeur, état (*en vol*, *coupé*, *explosé*, *sorti*), durée de vie de 1,5 s.
4. **Retour au pool** après coupe, explosion, durée de vie écoulée ou sortie de zone (chute 3 m sous le point de départ), et en fin de partie. **Destruction définitive** distincte : pool plein (48), `Vider` (libération Addressables), fermeture de la scène.
5. **Vérifications** (tests automatiques, *Fruity Ninja → Tests*) : fruit touché par les deux sabres dans la même image → **+1** (en Part 1 : +2, chaque sabre ayant sa propre anti-répétition) ; bombe touchée deux fois → **une seule pénalité** ; même instance réutilisée et remise à zéro ; 3 parties Hardcore de suite → **25 objets en réserve après chaque partie, 0 actif**.

> Correction au passage : une bombe devait faire disparaître les fruits en l'air (règle documentée), mais le code de la Part 1 cherchait le tag `Sliceable`, que les fruits n'ont pas. C'est corrigé : les fruits non résolus éclatent avec leur jus, sans donner de points, et retournent à la réserve.

## Task 2 — Object Pooling des effets ✅

1. Les **prefabs FX complets** (jus, explosion) sont réutilisés via `EffetPoole` (pas les particules une à une).
2. À chaque déclenchement : position, **couleurs d'origine rétablies**, particules effacées (`Clear`) puis relancées (`Play`), lumière de l'explosion remise à son intensité.
3. Retour au pool quand toutes les particules sont mortes (`IsAlive`) ou après 3 s. Piège trouvé : la teinte du jus **multipliait** la couleur courante ; sur une instance réutilisée elle se serait accumulée (rouge puis vert = noir). Test : vert après rouge sur la **même instance** = vert pur ✅. 20 jus en 10 images : 20/20 joués, tous rendus ensuite.
4. **Morceaux** : EzySlice calcule de **nouveaux maillages** à chaque coupe (ils dépendent du coup). On réutilise le **porte-morceau** (`MorceauFruit` : GameObject, Rigidbody, collider) et on **détruit le maillage calculé** au retour. En Part 1, `Destroy(objet)` laissait ces maillages en mémoire jusqu'au changement de scène : **+110 maillages par partie** (Quest, 83 → ~190) ; Part 2 : **+10 à +18** (morceaux en vol).

**Découpe selon le geste** (ajout) : le plan passe par le point de contact et contient l'axe de la lame et son déplacement ; sous 1,5 m/s, rien n'est coupé. Test : 4 directions × 3 emplacements (centre et deux bords), écart d'angle inférieur à 0,5°.

Extras : fumée des canons et sons 3D passés par la même réserve ; anti-répétition du sabre sans coroutine.

## Task 3 — Addressables pour les effets PCVR et Quest ✅ (⏳ test dans le casque)

1. Package **Addressables 5.0.0** ; groupes **`FX_PCVR`** et **`FX_Quest`** ; adresses `FX/Jus/PCVR`, `FX/Explosion/PCVR`, `FX/Jus/Quest`, `FX/Explosion/Quest` ; labels `fx`, `pcvr`, `quest`.
2. **Plateforme à l'exécution** : `Application.platform == Android` → `Quest`, sinon `PCVR` (`ChargeurEffets`). Chargement **asynchrone** (`LoadAssetAsync`), utilisation seulement après `Succeeded` (~2,6 s dans l'éditeur au premier chargement).
3. Les prefabs chargés **alimentent les pools** (6 jus, 2 explosions préparés).
4. **Libération** : en quittant la scène, les clones (actifs et rangés) sont détruits, puis les handles libérés **après** la fermeture de la scène (`sceneUnloaded`, `LiberationAddressables`) : aucun clone ne survit à sa ressource.
5. **Builds** : `ConstructionBuilds` n'inclut que les groupes de la plateforme et génère le contenu avant chaque build. Contenu vérifié dans les journaux de build : Quest → `fx_quest` (225 Ko) + `sabre_quest` (1,3 Mo) ; Windows → `fx_pcvr` (407 Ko) + `sabre_pcvr` (5,1 Mo). **Échec du chargement** (adresse absente) testé : message « ÉCHEC… », le jeu continue sans effet, score correct ✅. Build Windows testé (banc complet) ; APK Quest construit, test dans le casque ⏳.

## Task 4 — Un autre prefab adapté aux plateformes : le sabre ✅ (⏳ apparence dans le casque)

1. **Choix** : le sabre est **toujours sous les yeux**, à quelques centimètres : c'est l'objet qui mérite le plus de détail sur PC, et dont les textures pèsent le plus sur le Quest.
2. **Variantes** : même maillage (1 072 triangles) et même matériau de reflet des lames ; **PCVR** : shader du pack et textures **2048 px** ; **Quest** : même shader, textures réduites à **1024 px** (couleur, normales, masque). Mesuré dans le casque : URP Lit ne ferait gagner que 0,06 ms pour deux sabres, l'apparence d'origine est donc gardée ([détail](../12-addressables.md#le-sabre-en-deux-versions)). Logique, collider, sons et reflet inchangés (seul le visuel est chargé, `BladeShine.Relier`).
3. Groupes **`Sabre_PCVR`** / **`Sabre_Quest`**, adresse `Sabre/{variante}` (`ChargeurSabres`).
4. **Inclus ≠ chargé** : le nom d'un groupe ne filtre rien, c'est **Include In Build** qui décide (réglé par le script de build). La galerie de debug demande les **deux** variantes : celle de l'autre plateforme échoue (« non inclus »), ce qui montre le filtrage. Bundle du sabre : **5,1 Mo** (PC) contre **1,3 Mo** (Quest), soit ~4× moins.

## Task 5 — Analyse des performances et de la mémoire 🟡

**Protocole** (identique Part 1 / Part 2) : banc automatique, 3 parties Normal de 60 s, graine fixe, coupe au sommet de chaque fruit et d'une bombe sur trois, retour au menu entre les parties ; builds **Development** ; phases chargement / partie / menu séparées.

### PC (RTX 3080, build Windows, scène `Game_ToonScapes`, 1280×720 **sans VR**, 90 i/s) — à refaire avec la version finale

| Indicateur (pendant les parties) | Part 1 | Part 2 |
|---|---|---|
| durée d'image moyenne / centile 99 | 11,15 ms / 11,5–12,9 ms | 11,13 ms / 11,5–11,6 ms |
| **pire image** (parties 1 / 2 / 3) | **74 / 22 / 23 ms** | **56 / 15 / 13 ms** |
| `Instantiate` max par image | 2,40 ms | **0,44 ms** |
| physique max par image | 19,7 ms | **2,6 ms** |
| objets lancés créés / détruits par partie | 60–67 / 60–67 | **0 / 0** (56–65 réutilisés) |
| effets créés / détruits par partie | 53–62 / 52–60 | **0 / 0** (48–56 réutilisés) |
| maillages en fin de partie (début 273) | 373–391 | **284–292** |
| mémoire Unity en fin de partie | 779–781 Mo | 779–781 Mo |
| allocations : surplus dû au jeu (partie − menu) | +1,0 Ko/image | **≈ 0** |
| allocations totales | 0,37–0,57 Mo/s (14–21 GC/partie) | 1,0–1,4 Mo/s (35–51 GC/partie) |

**Lecture** : le pooling supprime les créations/destructions, les allocations **dues au jeu** et la fuite de maillages, et lisse les pics (pire image 23 → 13 ms en régime établi). En revanche la Part 2 montre un **surcoût constant d'environ 11 Ko par image, présent aussi dans le menu** (sans aucun objet de jeu) : il ne vient pas du pooling mais d'un composant global, peut-être l'exécution des Addressables en build Development (non prouvé). Les passages du GC sont plus nombreux, et le plus long est aussi plus long (`GC.Collect` max : 2,7–3,0 ms en Part 1, 5,0–5,5 ms en Part 2). **À confirmer** avec une capture Profiler d'une build de mesure (fichiers `.raw` prévus par le banc), et à comparer dans une build non-Development.

![Durée des images](../images/part2/images_partie2.png)
![Allocations et GC](../images/part2/allocations_gc.png)
![Mémoire et maillages](../images/part2/memoire_maillages.png)
![Créations et réutilisations](../images/part2/creations_reutilisations.png)

### Quest 3 (build autonome, scène `Game`, 72 Hz)

| Indicateur (pendant les parties) | Part 1 | Part 2 |
|---|---|---|
| durée d'image moyenne / centile 99 | 13,9 ms / 15,9–16,0 ms | ⏳ |
| pire image | 254 ms (partie 1), 25 ms ensuite | ⏳ |
| allocations / passages du GC | 315–340 Ko/s / 7–8 par partie | ⏳ |
| objets lancés créés / détruits | 57–67 par partie | ⏳ |
| maillages | 83 → ~190 par partie | ⏳ |

La mesure Part 2 sur Quest est en cours.

### Tests séquentiels et visuels

19 tests automatiques, **0 échec** (double comptage, réutilisation, remise à zéro, durée de vie, effets en rafale, teinte, maillages libérés, 3 parties, échec Addressables).

![Vérifications visuelles](../images/part2/tests_visuels.png)

---

## Tâche en plus — La scène high poly face à une GTX 1060

Outil `AnalyseRendu` (*Fruity Ninja → Analyse*) : balayage 360° depuis le joueur, champ d'un casque (96°), LOD choisi selon la distance.

| Scène | Triangles / image VR (2 yeux, max) | Draw calls max (majorant) | Textures | Triangles de la scène (LOD 0) |
|---|---|---|---|---|
| `Game_ToonScapes` (high poly) | ≈ 651 000 | ≈ 474 | 169 Mo | 1 065 250 |
| `Game` (low poly) | ≈ 56 000 | ≈ 492 | 8 Mo | 79 834 |

Mesuré dans le build PC (une seule vue, ombres comprises) : **≈ 1,55 million de triangles par image**, GPU **2,4 ms** sur RTX 3080 en 1280×720.

**Budgets PC VR de Meta (Rift, carte de référence de la classe GTX 970 / 1060)** : 1 à 2 millions de triangles et 500 à 1 000 draw calls par image, 90 Hz (11,1 ms). Une **GTX 1060 6 Go** (1 280 cœurs, 4,4 TFLOPS, 192 Go/s, 6 Go) est environ **2,6 à 3× moins rapide** qu'une RTX 3080.

- **Géométrie** : en VR, la passe d'ombres + deux yeux porte la scène high poly vers **2 à 3 millions de triangles** : au-dessus du budget d'une GTX 1060.
- **Temps GPU estimé** : ⏳ à recalculer. La première estimation partait d'une mesure notée 1920×1080 alors qu'elle était en 1280×720.
- **Mémoire** : 169 Mo de textures + ~90 Mo de maillages tiennent dans 6 Go.
- **Conclusion provisoire** (sur la géométrie seulement) : le décor détaillé dépasse le budget conseillé pour une GTX 1060 ; l'option **Décor détaillé : Non** (low poly, ~56 000 triangles) est le réglage le plus sûr, ou il faudrait réduire la distance d'ombre (50 m) et le biais de LOD. Estimation par ratio de performances : à confirmer sur une vraie GTX 1060.

Sources : [Meta — PC VR performance guidelines](https://developers.meta.com/horizon/documentation/native/pc/dg-performance-guidelines/), [TechPowerUp — GTX 1060 6 GB](https://www.techpowerup.com/gpu-specs/geforce-gtx-1060-6-gb.c3250), [PassMark — GTX 1060 vs RTX 3080](https://www.videocardbenchmark.net/compare/GeForce-GTX-1060-3GB-vs-GeForce-RTX-3080/3566vs4282).

---

## Livrables

- **Sources** : ce dépôt (Assets + `.meta`, Packages, ProjectSettings), scripts de pooling (`Scripts/Pooling`), configuration Addressables (`Assets/AddressableAssetsData`), variantes (`Prefabs/Sabre`, prefabs FX).
- **Générer le contenu Addressables et les builds** : menu *Fruity Ninja → Builds* (inclut les bons groupes et génère le contenu) ; ou *Window → Asset Management → Addressables → Groups → Build*.
- **Builds** : release GitHub `part2`.
