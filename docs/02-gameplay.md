# 2. Gameplay

> **En bref** : tu choisis une difficulté en coupant un fruit, des canons tirent des fruits et des bombes vers le ciel, tu les coupes avant qu'ils retombent.
> Ce document explique chaque mécanique et **où la régler**.

[← Architecture](01-architecture.md) · [README](../README.md) · Suivant : [VR et interactions →](03-vr-et-interactions.md)

---

## Sommaire

- [Choisir la difficulté en coupant un fruit](#choisir-la-difficulté-en-coupant-un-fruit)
- [Les trois difficultés](#les-trois-difficultés)
- [Le départ : fruit START, « Prêt ? » et reflet des lames](#le-départ--fruit-start--prêt--et-reflet-des-lames)
- [Les canons lanceurs](#les-canons-lanceurs)
- [La découpe](#la-découpe)
- [Score, bombes et pomme d'or](#score-bombes-et-pomme-dor)
- [Des fruits à ta hauteur](#des-fruits-à-ta-hauteur)
- [Le classement](#le-classement)
- [Le fruit Retour](#le-fruit-retour)

---

## Choisir la difficulté en coupant un fruit

<img src="images/selection-difficulte.jpg" width="70%" alt="Fraise Facile (choisie, en fantôme), pomme Normal, bombe Hardcore">

Plutôt qu'un menu à boutons, la difficulté se choisit **avec le geste du jeu** : on coupe le fruit qui la représente.

1. La **fraise** = Facile, la **pomme** = Normal, la **bombe** = Hardcore.
2. Le fruit coupé tombe en deux morceaux, puis laisse un **fantôme** translucide à sa place : tu vois ce que tu as choisi.
3. Si tu changes d'avis, coupe un autre fruit : l'ancien réapparaît, le nouveau devient fantôme.
4. La **durée** de la difficulté choisie s'affiche à côté de son nom (« FACILE · 90 s », sur une seule ligne grâce à des espaces insécables) et sur le chrono.
5. Chaque étiquette a sa couleur : **Facile vert**, **Normal orange**, **Hardcore rouge**, **Start cyan**, Retour jaune.

Côté code :

- `DifficultyFruit` (sur chaque fruit) sait se montrer, se cacher ou passer en fantôme, et affiche sa durée.
- `DifficultySelector` reçoit le choix (`Select`) et **applique les réglages** au spawner et au `GameManager`.

> [!NOTE]
> Les morceaux coupés apparaissent bien **à la place** du fruit. Ce n'était pas le cas au début : EzySlice recopiait la position *locale* du fruit sur des objets créés à la racine de la scène, et comme les fruits de difficulté sont rangés dans un parent, leurs morceaux tombaient 3,5 m derrière le joueur. `SwordSlicer` recopie maintenant la position et l'échelle **monde** (`PlaceLikeOriginal`).

---

## Les trois difficultés

Elles sont définies dans le tableau `settings` du `DifficultySelector` (modifiable dans l'inspecteur) :

| | Facile | Normal | Hardcore |
|---|---|---|---|
| Durée de la partie | 90 s | 60 s | 45 s |
| Intervalle moyen entre deux vagues | 1,9 s | 1,5 s | 1,0 s |
| Objets par vague | 1 à 2 | 1 à 3 | 2 à 4 |
| Probabilité de bombe | 8 % | 15 % | 25 % |
| Force de tir | 5,5 | 6 | 7 |

En plus de ces réglages, chaque objet lancé a **10 % de chances** d'être une pomme d'or.

---

## Le départ : fruit START, « Prêt ? » et reflet des lames

Après le choix de la difficulté, un fruit **START** apparaît à ta droite (`ApparitionMagique`) :

1. un « whoosh » monte pendant 0,65 s, sans rien à l'image ;
2. à l'impact du son : un halo blanc qui grandit et s'éteint en 0,3 s, une gerbe d'étincelles (moitié moins sur Quest), le « pop » élastique du fruit, un carillon et une petite vibration ;
3. le fruit ne peut être coupé qu'une fois apparu.

Le son est synthétisé pour l'occasion et calé sur l'animation. L'intensité lumineuse du halo et des étincelles vient de leurs **matériaux** (couleurs HDR) et non des couleurs de sommets, limitées entre 0 et 1 : c'est ce qui permet au bloom de les faire briller.

Le couper appelle `GameManager.StartGame()`, qui lance une petite séquence :

```mermaid
sequenceDiagram
    participant GM as GameManager
    GM->>GM: masque le menu de difficulté et le fruit Retour
    GM->>GM: musique : stinger « En Garde » puis musique de combat
    GM->>GM: affiche « Prêt ? » (1,2 s)
    GM->>GM: reflet sur les deux lames (BladeShine) + son + vibration (0,8 s)
    GM->>GM: lance le chrono et les vagues de fruits
```

C'est un petit rituel qui laisse le temps de se mettre en place et qui donne une identité au jeu.

---

## Les canons lanceurs

<img src="images/canons.jpg" width="70%" alt="Deux canons surgissent dans la fumée">

Dix points de lancement (`Lanceur_01` à `Lanceur_10`) sont placés devant le joueur. Sur chacun, un `LanceurCanon` contrôle un canon cartoon caché au repos.

Quand le spawner veut lancer un fruit depuis un lanceur :

1. **Apparition** : le canon surgit du sol avec une animation de **ressort** (« boing »), dans un nuage de fumée et avec un son.
2. **Tir** : après 0,18 s, le fruit part de la **bouche du canon**, avec un « pop » et une bouffée de fumée. Le canon n'a un petit recul que s'il est déjà complètement sorti (tirs suivants).
3. **Disparition** : 0,5 s après le dernier tir, le canon s'écrase puis s'étire en rétrécissant, dans un dernier « pouf ».

### Comment marche l'animation « boing » ?

Pas d'Animator ni de clips : l'échelle du canon suit une **formule de ressort amorti**.

```csharp
// 0 → dépasse 1 → rebondit → se stabilise à 1
static float Ressort(float t) => 1f - Mathf.Cos(t * Mathf.PI * 2.5f) * Mathf.Exp(-5f * t);
```

- `cos(...)` fait **osciller** la valeur autour de 1 ;
- `exp(-5t)` **amortit** l'oscillation, qui s'éteint en douceur.

Pour le côté cartoon, on ajoute de l'**étirement et de l'écrasement** (*squash & stretch*) : quand l'échelle monte vite, le canon s'étire en hauteur et s'amincit ; quand elle redescend, il s'écrase et s'élargit. C'est un des 12 principes de l'animation Disney, et il ne coûte que trois lignes de code.

> [!TIP]
> Les durées (`dureeApparition`, `delaiAvantLancer`, `resteApresLancer`…) sont réglables dans l'inspecteur de chaque `LanceurCanon`.

---

## La découpe

Chaque sabre porte un `SwordSlicer`. À chaque image, il trace un **segment** entre deux points de la lame (`startSlicePoint` → `endSlicePoint`) et regarde s'il traverse un objet du calque **Sliceable**. Une lame rapide avance de plusieurs centimètres entre deux images : le segment est donc testé à plusieurs positions intermédiaires (jusqu'à 8), pour ne pas passer à travers un fruit sans le toucher.

```mermaid
flowchart TD
    L[Rayon le long de la lame] -->|touche un objet Sliceable| V{Lame à 1,5 m/s<br/>ou plus au contact ?}
    V -->|non| N[rien n'est coupé]
    V -->|oui| T{Quel objet ?}
    T -->|fruit START| S[lance la partie + jus]
    T -->|bombe| B[explosion + -3 points + texte « -3 » + vibration + les fruits en l'air éclatent]
    T -->|fruit de difficulté| D[coupé en deux + sélection]
    T -->|fruit Retour| R[coupé en deux + retour au menu]
    T -->|fruit normal ou pomme d'or| F[coupé en deux + jus + +1 point]
```

La coupe elle-même utilise **EzySlice** : le maillage est réellement coupé par un plan, ce qui produit deux nouveaux maillages avec une face de coupe (`crossSectionMaterial`). La lame écarte les deux moitiés et les entraîne un peu dans son sens : le geste se lit dans leur chute.

Chaque moitié (`MorceauFruit`) a une **collision à sa vraie forme**, simplifiée : elle bascule et se pose sur sa face plate, au lieu de rouler comme une bille.

### Le plan de coupe suit le geste

Un plan est défini par un point et une **normale** (la direction perpendiculaire au plan) :

- le **point** est celui où la lame touche le fruit : on peut donc couper au centre ou sur un bord ;
- le plan contient deux directions : l'**axe de la lame** et son **déplacement** au point de contact. Leur produit vectoriel donne la normale.

```csharp
Vector3 normale = Vector3.Cross(axeLame.normalized, deplacement.normalized);
```

Le point de contact et le déplacement seuls ne donneraient qu'une **droite**, et une infinité de plans passent par une droite : c'est l'axe de la lame qui fixe le bon. Pour un coup d'estoc (déplacement dans l'axe de la lame), le produit vectoriel est presque nul : la coupe se fait alors à l'horizontale.

La **vitesse minimale** (`Vitesse Min Coupe`, 1,5 m/s) évite qu'une lame simplement posée sur un fruit le coupe. Elle vaut pour tout ce que la lame touche, bombes et fruits de menu compris.

> [!NOTE]
> Une **anti-répétition** (150 ms) évite de couper deux fois le même objet pendant le passage de la lame.

---

## Score, bombes et pomme d'or

| Objet | Effet |
|---|---|
| Fruit | **+1** point, jus à la couleur du fruit au point de contact |
| Pomme d'or | **+1** point, en or métallique pour être repérée de loin |
| Bombe | **−3** points, explosion, texte « −3 » qui flotte, vibration des deux manettes, et **tous les fruits en l'air éclatent** avec leur jus, sans donner de points |

Le score ne descend jamais sous 0. Les fruits non coupés retournent dans la réserve 1,5 s après leur tir (voir [Pooling](11-pooling.md)).

> [!NOTE]
> La pomme d'or rapporte pour l'instant autant qu'un fruit normal (comportement hérité du S7). C'est une piste d'amélioration simple : un bonus de points ou de temps.

---

## Des fruits à ta hauteur

Un joueur debout de 1,85 m et un joueur assis n'ont pas les yeux à la même hauteur. Placer les fruits à une hauteur fixe, c'est forcément les mettre trop haut pour l'un ou trop bas pour l'autre. C'était le cas du fruit de départ, à 1,93 m du sol.

`HauteurJoueur` lit la hauteur des yeux (la caméra du rig XR) par rapport au sol (l'origine du rig) :

| Objet | Placement |
|---|---|
| Fruit START | 35 cm **sous tes yeux**, entre 0,9 et 1,6 m du sol |
| Menu de difficulté | 45 cm sous tes yeux, entre 0,9 et 1,5 m du sol |

Tant que le casque n'est pas suivi (premières images, casque posé), on garde la position de la scène. `PlacementSelonJoueur` attend jusqu'à 3 s que le suivi soit valide, puis réajuste à chaque réapparition du menu.

---

## Le classement

<img src="images/classement.jpg" width="70%" alt="Planche du classement à droite du joueur">

À la fin de chaque partie, `Classement.Ajouter(score, difficulté)` :

1. lit la liste sauvegardée (JSON dans les PlayerPrefs) ;
2. ajoute le nouveau score avec sa difficulté et la date ;
3. trie, garde les **20 meilleurs**, sauvegarde ;
4. prévient l'affichage, qui surligne le **dernier score en doré**.

L'affichage (`AffichageClassement`) utilise les balises `<pos=…%>` de TextMeshPro pour aligner les colonnes (rang, score, difficulté, date) sans tableau d'UI compliqué. Le bouton **Effacer scores** des Paramètres vide le classement.

**Défilement automatique** : la planche affiche environ 6 lignes. Comme il n'y a pas de rayon en partie, la liste défile toute seule dans une fenêtre masquée (`RectMask2D`) : pause en haut, descente lente, pause en bas, remontée. Après une partie, elle se place d'abord sur ton **nouveau score** (surligné en doré) pendant quelques secondes.

> [!NOTE]
> Le classement est sauvegardé dans les `PlayerPrefs` : il survit aux mises à jour du jeu (registre Windows sur PC, données de l'application sur Quest, tant que l'APK est signé avec la même clé, voir [Builds](08-builds-et-deploiement.md)).

---

## Le fruit Retour

La banane « RETOUR », à gauche du menu de difficulté, ramène au menu principal du décor choisi. Elle est **masquée pendant la partie** pour éviter de quitter par erreur d'un coup de sabre. Après la coupe, un délai de 0,7 s laisse voir les morceaux tomber avant de changer de scène.

---

[← Architecture](01-architecture.md) · [README](../README.md) · Suivant : [VR et interactions →](03-vr-et-interactions.md)

## Coups de sabre : ce qui se passe au contact

Code : `GesteLame` (mouvement), `PhysiqueCoupe` (calcul), `SwordSlicer` (décision), `FruitsSurLame` (fruit pris). Réglages : `Resources/ReglagesSabre`.

```mermaid
flowchart TD
    C[La lame touche un objet] --> A{Tranchant en avant ?<br/>écart de 60° au plus, 1,5 m/s au moins}
    A -- non : dos, plat ou trop lent --> R[Rebond + son selon la matière]
    A -- oui, bombe --> B[Explosion]
    A -- oui, fruit --> E{entame = énergie / travail}
    E -- moins de 25 % --> R
    E -- 100 % ou plus --> K[Coupé, compté]
    E -- entre les deux --> P[Pris sur la lame, pas compté]
    P -- accélération vers le tranchant --> K
    P -- arrêt sec, coup en arrière, force centrifuge --> L[Lancé, de nouveau en vol]
```

- **Énergie disponible** : ½·µ·v², avec v la vitesse dans le sens du tranchant et µ = m·M/(m+M) la masse réduite. Un fruit léger et libre recule au lieu de se laisser couper.
- **Travail pour trancher** : énergie par m² × section, réduit (au plus de moitié) si la lame glisse en même temps.
- **Coupe nette** : de 1,7 m/s (banane) à 3,5 m/s (avocat). Masses, sections et énergies sont des **ordres de grandeur choisis**, pas des mesures.
- **Rebond** : le fruit repart à peu près à la vitesse de la lame, sans être catapulté. Il attend que la lame touche vraiment le modèle (la zone de contact, elle, est plus large que le fruit, pour couper facilement). Le son dépend de la matière : mou, ferme, coque ou métal.
- **Fruit pris** : il subit la pesanteur moins l'accélération de la lame, comparée à la résistance de sa chair. Il est entaillé pour de vrai (`Entaille`) : ses deux moitiés s'entrouvrent et la chair, lumineuse, n'apparaît que là où la lame est déjà passée.
- **Selon la vitesse** : intérieur plus sombre que la peau pour une coupe lente, de plus en plus lumineux jusqu'à 10 m/s, grande flamme rouge au milieu de la face au-dessus de 7 m/s, traînée en croissant et vent de 6 à 14 m/s à la pointe (voir [Rendu](04-rendu-et-shaders.md#la-flamme-et-la-traînée) et [Audio](06-audio.md#le-vent-de-la-lame)).

Tout se règle dans `Resources/ReglagesSabre`, sans toucher au code.

## Point de départ

`DepartJoueur` place la **tête** du joueur au point de départ, face aux menus, dès que le casque est suivi et à chaque recentrage. Avant, la position dépendait du centre de la zone de jeu de la pièce.

Le bouton A ne fait plus sauter le joueur : il sert seulement à faire revenir le fruit START.

---

## Des fruits fluides : un calcul de physique par image

Unity calcule la physique 50 fois par seconde, alors que le Quest affiche 72 images : un fruit en vol restait immobile sur environ 3 images sur 10, puis rattrapait son retard. `CadencePhysique` (sur le joueur) demande au casque sa fréquence et fait un calcul par image.

Les images n'ont pas toutes exactement la même durée : le script garde le calcul au milieu de l'image, en changeant un peu son pas de temps. En simulation, avec les durées d'images relevées sur le Quest, les images sans mouvement passent de 31 % à 0,1 % ou moins, pour environ 0,14 ms de plus par image. À confirmer dans le casque : la colonne `pas_physique` du banc de mesure donne le nombre de calculs de chaque image.
