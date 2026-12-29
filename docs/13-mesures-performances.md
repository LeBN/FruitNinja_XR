# 13 · Mesurer avant et après : protocole, outils et résultats

> **En bref** : la Part 1 et la Part 2 sont mesurées avec **le même banc automatique**, sur le **Quest 3** (build autonome), sur **PC** et dans l'**éditeur**. Le banc joue seul trois parties (même difficulté, même graine aléatoire, même façon de couper), revient au menu entre elles et enregistre chaque image dans un CSV. Les résultats chiffrés sont dans [le rendu de la Part 2](tp/rendu-part2.md).

[← Retour au README](../README.md)

---

## Sommaire

- [Pourquoi un banc automatique ?](#pourquoi-un-banc-automatique-)
- [Le protocole](#le-protocole)
- [Ce qui est mesuré](#ce-qui-est-mesuré)
- [Les outils créés](#les-outils-créés)
- [Reproduire les mesures](#reproduire-les-mesures)
- [Limites](#limites)

---

## Pourquoi un banc automatique ?

Pour comparer deux versions, il faut **la même séquence de jeu**. À la main, deux parties ne sont jamais identiques : nombre de fruits coupés, bombes touchées, moments des coupes. Le banc rejoue une partie très proche à chaque fois :

- difficulté **Normal**, **graine aléatoire fixe** : les deux versions ne tirent pas leurs nombres au hasard exactement dans le même ordre, donc les parties sont proches et pas identiques (58 à 67 objets lancés) ;
- il coupe chaque fruit **au sommet de sa trajectoire** et **une bombe sur trois** (pour mesurer aussi les explosions) ;
- **3 parties de 60 s**, avec un **retour au menu** entre chaque partie (Task 5.3 : la mémoire ne doit pas grandir d'une partie à l'autre).

Le banc n'alloue aucune mémoire pendant les parties : ses mesures vont dans des tableaux préparés à l'avance, écrits dans le CSV à la fin.

## Le protocole

| Élément | Réglage |
|---|---|
| Versions | Part 1 = branche `part1-mesure-bis` (tag `part1-mesure`, Part 1 + instrumentation seule, console coupée) ; Part 2 = branche `main` |
| Builds | **Development** (nécessaire au Profiler et aux compteurs de rendu), identifiants distincts pour que les deux versions coexistent sur le casque |
| Quest 3 | build Android autonome, scène `Game` (décor low poly, celui du Quest par défaut), 72 Hz, casque posé sur le bureau (capteur de port forcé par adb) |
| PC | build Windows, scène `Game_ToonScapes` (décor par défaut du PC), plein écran 1920 × 1080 **sans VR**, cadence calée à 90 images/s |
| Éditeur | mode Play, scène `Game`, cadence calée à 90 images/s |
| Séquence | 3 parties Normal de 60 s, retours au menu, graine 1234 |
| Phases séparées | **chargement** (scène + préparation des réserves et des Addressables), **partie**, **fin**, **menu** |

## Ce qui est mesuré

| Indicateur | Source | Unité |
|---|---|---|
| durée de chaque image | `Time.unscaledDeltaTime` | ms |
| travail CPU : scripts, `GC.Collect`, `Instantiate`, physique | marqueurs du Profiler (`ProfilerRecorder`) | ms par image |
| allocations gérées | compteur `GC Allocated In Frame` | octets par image |
| passages du ramasse-miettes | `GC.CollectionCount(0)` | nombre |
| mémoire Unity totale, gérée, graphique, textures, maillages | compteurs mémoire du Profiler | Mo |
| nombre de maillages, d'objets | compteurs `Mesh Count`, `Object Count` | nombre |
| triangles, SetPass calls | compteurs de rendu | nombre par image |
| objets lancés et effets : actifs, inactifs, créations, réutilisations, destructions | `SuiviVie` posé sur les prefabs | nombre |
| GPU du Quest : utilisation, niveaux, images ratées | **OVR Metrics Tool** (CSV système) | % |

## Les outils créés

| Outil | Où | Rôle |
|---|---|---|
| `BancDeMesure` | `Scripts/Mesure` | joue les parties et enregistre chaque image dans un CSV (+ deux fenêtres du Profiler au format `.raw`) |
| `SuiviVie`, `Statistiques` | `Scripts/Mesure` | compteurs de cycle de vie, identiques en Part 1 et en Part 2 |
| `TestsJeu`, `LanceurTests` | `Scripts/Mesure`, `Scripts/Editor` | tests automatiques du pooling et des Addressables, avec captures |
| `AnalyseRendu` | `Scripts/Editor` | budget de rendu de la scène high poly (triangles, draw calls, textures) vu depuis le joueur |
| scripts d'analyse | hors projet | statistiques par phase et graphiques Part 1 / Part 2 |

## Reproduire les mesures

1. Construire les deux versions en **Development** (variables `FRUITNINJA_DEV=1` et `FRUITNINJA_ID=part1` / `part2`, voir [Builds](08-builds-et-deploiement.md)).
2. **Quest** : installer l'APK, déposer `banc.txt` dans `/sdcard/Android/data/<id>/files/` (contenu : `etiquette=P1`, `parties=3`, `scene=Game`), lancer l'application ; les CSV apparaissent dans le même dossier.
3. **PC** : `FruityNinjaVR.exe -banc -bancEtiquette P1 -bancScene Game_ToonScapes -bancParties 3` ; les CSV sont dans `%USERPROFILE%\AppData\LocalLow\MiniProjetIRV\<nom du produit>`.
4. Les fichiers `.raw` s'ouvrent dans le Profiler de Unity (*Load*). Pour comparer deux coupes, en choisir deux qui allouent autant de mémoire (colonne *GC Alloc*) : une banane (230 triangles) et une pastèque (40) ne donnent pas le même travail.

## Limites

- **Console des builds Development** : elle s'ouvre à la première erreur et alloue à chaque image. Le banc la coupe (`Debug.developerConsoleEnabled = false`), sinon elle fausse les allocations et le GC.
- **Physique** : `pas_physique` est le nombre de calculs de physique faits pendant l'image. 0 : les fruits en vol n'ont pas bougé sur cette image.
- **Classement** : le banc et les tests automatiques remettent le classement et le record du joueur comme avant, une fois finis.
- **Draw calls** : le banc ne les mesure pas (colonne à −1, sur Quest comme sur PC). Ceux de l'analyse GTX 1060 viennent d'`AnalyseRendu`, dans l'éditeur.
- **Sur Quest**, Unity ne fournit pas non plus le temps GPU : il vient d'OVR Metrics Tool.
- **Sur PC**, le banc tourne **sans casque** (aucune session Link possible sans quelqu'un pour l'accepter) : les temps GPU ne sont pas ceux de la VR stéréo, mais la comparaison CPU / mémoire entre Part 1 et Part 2 reste valable.
- Les mesures de l'**éditeur** incluent son propre coût (inspecteurs, mode Play) : elles servent à valider la séquence, pas à conclure.
