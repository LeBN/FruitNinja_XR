# 7. Interface

> **En bref** : une interface en **bois et or** accordée au logo, une police cartoon unique (**Lilita One**), des menus cliquables au rayon, un panneau **Paramètres**, un **classement**, un **écran de démarrage** et une **icône** personnalisés.

[← Audio](06-audio.md) · [README](../README.md) · Suivant : [Builds et déploiement →](08-builds-et-deploiement.md)

---

## Sommaire

- [Une direction artistique cohérente](#une-direction-artistique-cohérente)
- [Le menu principal](#le-menu-principal)
- [Le menu Paramètres](#le-menu-paramètres)
- [L'interface en 3D](#linterface-en-3d)
- [Les textes dans le décor](#les-textes-dans-le-décor)
- [Écran de démarrage et icône](#écran-de-démarrage-et-icône)
- [Préparer des éléments d'UI à partir d'une planche JPG](#préparer-des-éléments-dui-à-partir-dune-planche-jpg)

---

## Une direction artistique cohérente

Tout part du **logo** (« Fruity Ninja VR », généré par IA) : lettres épaisses, bois chaud, or, contours bruns. Le reste de l'interface a été **accordé** à ce logo :

| Élément | Choix | Pour s'accorder au logo |
|---|---|---|
| Boutons, planches | pack d'UI en bois et or | même matière ; saturation, contraste et teinte **mesurés sur le logo** puis appliqués aux images |
| Police | **Lilita One** (licence OFL) | lettres épaisses, arrondies, un peu condensées, comme « FRUITY NINJA » |
| Contours de texte | brun foncé | comme le contour des lettres du logo |

---

## Le menu principal

<img src="images/menu-principal.jpg" width="70%" alt="Menu principal">

Un canvas en espace monde, à environ 3 m du joueur : le logo, **Jouer**, **Quitter** et un bouton **engrenage** pour les Paramètres. Les clics se font au rayon des manettes (voir [VR et interactions](03-vr-et-interactions.md#rayons-dans-les-menus-sabres-en-jeu)).

---

## Le menu Paramètres

<img src="images/parametres.jpg" width="70%" alt="Panneau Paramètres sur une planche en bois">

| Ligne | Contrôle | Effet |
|---|---|---|
| Volume général | curseur | tout le son |
| Musique | curseur | musiques et ambiance |
| Effets sonores | curseur | effets 3D et sabres |
| Vibrations | Oui / Non | active ou coupe les vibrations ; une petite vibration confirme le « Oui » |
| Décor détaillé | Oui / Non | décor **High poly** (ToonScapes) ou **Low poly** ; recharge le menu dans le décor choisi et rouvre le panneau |
| Effet pellicule | Oui / Non | couleurs et grain des films des années 80 sur le décor (voir [Rendu](04-rendu-et-shaders.md#leffet-pellicule-des-années-80)) |
| Rotation | Instantanée / Continue | type de rotation au joystick (voir [VR et interactions](03-vr-et-interactions.md#rotation-et-zone-de-jeu)) |
| Debug | bouton | ouvre la **galerie de debug** (voir plus bas), qui a son propre bouton Retour |
| Effacer scores | bouton | vide le classement |
| Retour | bouton | revient à l'accueil |

### Comment marche un curseur en bois ?

Un `Slider` Unity standard, habillé avec trois images du pack :

```text
Curseur_Musique (Slider + ReglageVolume)
├── Fond            Barre_Vide       (la barre vide)
├── Remplissage     Barre_Pleine     (Image en mode Filled horizontal : fillAmount = valeur)
└── Zone_Poignee
    └── Poignee     Poignee_Ronde    (déplacée par le Slider)
```

Le `Slider` gère le glisser au rayon ; `ReglageVolume` met à jour le remplissage et enregistre la valeur dans `Parametres`.

> [!TIP]
> Utiliser une image en mode **Filled** pour le remplissage, plutôt que le `fillRect` du Slider qui étire l'image, garde les segments dorés de la barre **intacts** : ils se dévoilent au lieu de se déformer.

---

## L'interface en 3D

Dans le décor détaillé, le bois, l'or et les lettres des menus sont de **vrais objets en relief**, éclairés par une lumière chaude. Dans le décor low poly, l'interface reste plate.

### Le principe : garder le Canvas, changer son apparence

Refaire tous les menus en 3D aurait demandé de refaire aussi leur mise en page, leurs clics et leurs textes. À la place, `Interface3D` parcourt les Canvas au réveil de la scène :

1. chaque **image connue** (planche, bouton, barre, poignée) reçoit son modèle 3D (`Image3D`) ;
2. chaque **texte** reçoit ses lettres en relief (`Texte3D`), une par caractère, placées là où TextMeshPro les aurait dessinées ;
3. la version plate devient **transparente**, mais elle reçoit toujours le rayon de la manette.

Le Canvas décide donc toujours de tout : change un texte, déplace un bouton, et sa version 3D suit. Un bouton visé change de teinte, un bouton appuyé s'enfonce.

| Pour changer… | Où |
|---|---|
| ajouter une image en 3D | une ligne de plus dans la liste `modeles` du prefab `Prefabs/Interface/Interface_3D` : image plate, maillage, matériau, proportions |
| le brillant du bois, de l'or ou des lettres | matériaux `Materiaux/Interface/Mat_UI_*` |
| revenir à l'interface plate | désactiver l'objet `Interface_3D` de la scène |

> [!NOTE]
> Cette interface ne reçoit ni la brume ni l'effet pellicule : elle reste nette et lisible. Son éclairage appartient à son matériau, il ne dépend pas de la scène.

### Le halo autour des menus

Une lumière rouge et dorée entoure le logo et la planche des Paramètres. C'est une image **ajoutée** au décor (`Aura.shader`), posée derrière le menu : elle ne passe jamais devant un texte. `MainMenuManager` échange les deux halos quand le panneau s'ouvre.

---

## Les textes dans le décor

| Texte | Où | Particularité |
|---|---|---|
| Étiquettes FACILE / NORMAL / HARDCORE / RETOUR | au-dessus des fruits du menu | masquées pendant la partie ; durée affichée à côté du choix |
| Score, Temps, Meilleur score | HUD dans le décor | — |
| « Prêt ? » | devant le joueur au départ | — |
| « −3 » | au-dessus d'une bombe touchée | créé par code (`PenaltyPopup`), monte et s'efface, tourné vers le joueur |
| Classement | planche en bois à droite | dessiné **après** le HUD pour ne jamais être recouvert |

Tous utilisent **Lilita One**, définie aussi comme **police par défaut de TextMeshPro** : un texte créé par code l'utilise automatiquement.

> [!NOTE]
> **Pourquoi le classement passait sous « Meilleur score » ?** Les interfaces transparentes n'écrivent pas dans le tampon de profondeur : c'est l'**ordre de dessin** qui décide de ce qui est devant, pas la position en 3D. Donner au canvas du classement un `sortingOrder` plus élevé le fait dessiner après le HUD.

---

## Écran de démarrage et icône

<img src="images/ecran-demarrage.jpg" width="45%" alt="Écran de démarrage"> <img src="images/icone.png" width="18%" alt="Icône pastèque">

| Élément | Réglage |
|---|---|
| Écran de démarrage Unity | logo du jeu, **sans le logo Unity** (possible avec Unity 6), sur fond **noir** : invisible dans le noir du casque |
| Écran de démarrage en VR | `virtualRealitySplashScreen` = le logo seul sur **fond transparent** |
| Écran de démarrage système du Quest | fonctionnalité Meta Quest d'OpenXR → `systemSplashScreen` = le même logo transparent (affiché par le casque pendant le chargement) |
| Icônes | PC (8 tailles) ; Android **adaptative** (fond dégradé + pastèque dans la zone sûre), **ronde** et **classique**, pour toutes les densités |

> [!NOTE]
> Une image opaque, même sombre, s'affiche dans le casque comme un **panneau carré** flottant dans le noir. Avec un fond transparent, seul le logo apparaît.

---

## La galerie de debug

La scène `Debug_Fruits` permet de **tester toutes les fonctionnalités** du jeu sans lancer de partie.

| Zone | Contenu |
|---|---|
| Galerie (à droite) | 13 socles en arc : les 10 fruits, la bombe, la pomme d'or, le fruit Start. Les objets, agrandis, tournent lentement ; on peut les couper avec le sabre du jeu (main droite), ils réapparaissent ensuite (`SocleDebug`). |
| Devant | deux canons, et deux points d'effets **PC** et **Quest** côte à côte pour comparer les deux versions d'un effet |
| À gauche | la planche du classement, et le grand panneau à onglets |

Le panneau (`GalerieDebug`) a six onglets :

| Onglet | Tests |
|---|---|
| Lancers | fruit au hasard, bombe, pomme d'or, vague de 5, chaque fruit, apparition du Start |
| Effets | jus et explosion PC + Quest, fumée, apparition des canons, reflet des lames, textes de score |
| Sons | chaque effet sonore, musiques, ambiance, vibrations légère / moyenne / forte |
| Pomme d'or | 9 curseurs (teinte, intensité, contraste, lumière minimale, bords, reflet de la lune, netteté), reflet low / high poly, valeurs affichées pour les reporter ensuite |
| Partie | ajouter des scores, remplir ou effacer le classement, remettre les socles, charger chaque scène |
| Réserves | compteurs des réserves d'objets et état des chargements en direct, recharger les effets, simuler un échec de chargement |

Les réglages de la pomme d'or modifient le matériau en direct ; ses valeurs d'origine sont restaurées en quittant la scène.

> [!TIP]
> Les boutons sont **construits par un script d'éditeur** à partir des boutons du panneau Paramètres : même style, et une taille de police calculée pour que chaque libellé tienne dans son bouton.

---

## Préparer des éléments d'UI à partir d'une planche JPG

Les éléments en bois venaient d'une **planche JPG sur fond blanc**. Les découper « à la main » laisse un **liseré blanc** autour de chaque élément, visible dès que l'image est filtrée (de loin, en VR). Le traitement appliqué, par script Python :

1. **Détourage** : le blanc relié au bord de l'image devient transparent ; l'anneau de bord reçoit une transparence progressive.
2. **Décontamination** : on retire mathématiquement le blanc mélangé dans les pixels de bord (`c = (c_observée − (1 − a) × blanc) / a`).
3. **Dilatation** : les pixels transparents prennent la couleur du bord le plus proche, pour que le filtrage mélange du brun avec du brun, et non avec du blanc.
4. **Retouche couleur** identique pour tous les éléments (teinte, saturation et contraste du logo, contour sombre réchauffé).
5. Import en **sprite** avec mipmaps, filtrage trilinéaire et anisotrope.

> [!TIP]
> **À retenir** : un pixel transparent a quand même une couleur, et le filtrage la mélange avec ses voisins. Une image détourée doit avoir des pixels transparents de la **bonne couleur**, pas blancs.

---

[← Audio](06-audio.md) · [README](../README.md) · Suivant : [Builds et déploiement →](08-builds-et-deploiement.md)
