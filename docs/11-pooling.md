# 11 · Réutiliser au lieu de recréer : l'Object Pooling

> **En bref** : en Part 1, chaque fruit, bombe, effet, morceau et son était **créé** puis **détruit**. En Part 2, ils sortent d'une **réserve** (un pool par prefab) et y retournent : les objets lancés et les effets ne sont plus créés ni détruits pendant la partie. Seul le petit texte « -3 » d'une bombe est encore créé puis détruit.

[← Retour au README](../README.md)

---

## Sommaire

- [Que fait « instancier » ?](#que-fait-instancier-)
- [Pourquoi créer et détruire coûte cher](#pourquoi-créer-et-détruire-coûte-cher)
- [Le principe du pool](#le-principe-du-pool)
- [Pourquoi pas une seule instance cachée par objet ?](#pourquoi-pas-une-seule-instance-cachée-par-objet-)
- [Créer un pool dans Unity](#créer-un-pool-dans-unity)
- [L'organisation dans Fruity Ninja VR](#lorganisation-dans-fruity-ninja-vr)
- [Remettre un objet à zéro](#remettre-un-objet-à-zéro)
- [Un fruit ne compte qu'une fois](#un-fruit-ne-compte-quune-fois)
- [Les effets](#les-effets)
- [Les morceaux de fruit](#les-morceaux-de-fruit)
- [Retour au pool ou destruction définitive ?](#retour-au-pool-ou-destruction-définitive-)
- [Les vérifier](#les-vérifier)

---

## Que fait « instancier » ?

Un **prefab** est un modèle d'objet enregistré dans le projet (un fruit avec son maillage, son matériau, son `Rigidbody`, son collider et ses scripts). `Instantiate(prefab)` en fabrique une **copie vivante** dans la scène :

1. Unity alloue, côté moteur (C++), un nouveau `GameObject`, son `Transform` et **chacun de ses composants** ;
2. il les **inscrit** dans les systèmes concernés : la physique (corps rigide, collider), le rendu (renderer à trier et à afficher), l'audio, les particules ;
3. côté C#, il crée un objet pour chaque script (`MonoBehaviour`) : c'est de la **mémoire gérée**, surveillée par le ramasse-miettes ;
4. il appelle `Awake`, `OnEnable`, puis `Start` à l'image suivante.

Le maillage, les textures et les matériaux, eux, **ne sont pas copiés** : toutes les instances partagent les mêmes ressources.

## Pourquoi créer et détruire coûte cher

`Destroy(objet)` fait le chemin inverse à la fin de l'image : désinscription de la physique et du rendu, libération des composants. Les objets C# des scripts deviennent des **déchets** que le **ramasse-miettes** (*garbage collector*, GC) devra parcourir et libérer plus tard. Quand il passe, il peut bloquer le jeu quelques millisecondes : en VR, c'est une **image manquée**, donc une saccade perceptible.

En Part 1, une partie de 60 s en Normal créait et détruisait environ **60 objets lancés et 55 effets** (mesuré), plus les morceaux de chaque coupe et un objet par son joué.

## Le principe du pool

| Sans pool (Part 1) | Avec pool (Part 2) |
|---|---|
| `Instantiate` à chaque lancer | `Get` : une instance **inactive** est réactivée et replacée |
| `Destroy` à la coupe ou après 1,5 s | `Release` : l'objet est **désactivé** et rangé |
| mémoire allouée et libérée en continu | mémoire allouée **une fois**, au chargement |

Activer ou désactiver un objet (`SetActive`) appelle `OnEnable` / `OnDisable` sans refabriquer l'objet ni ses composants.

> [!NOTE]
> Le pool ne fait pas baisser à lui seul le **nombre total** de passages du ramasse-miettes : sur PC, la Part 2 en compte même davantage, à cause d'allocations présentes aussi dans le menu et dont l'origine n'est pas encore prouvée (voir [le rendu](tp/rendu-part2.md)).

## Pourquoi pas une seule instance cachée par objet ?

Parce que plusieurs objets **du même type** peuvent être en jeu **en même temps** : des vagues de 3 à 4 fruits, des fruits qui restent 1,5 s en l'air, plusieurs jus qui se chevauchent quand on coupe vite. Avec une seule instance de réserve, il faudrait **recréer** des objets dès le deuxième, et on perdrait l'intérêt du pool.

La bonne taille de stock, c'est le **pic de besoin simultané**, que le banc de mesure relève (voir [Mesures](13-mesures-performances.md)). Une instance cachée coûte peu : quelques composants et quelques Ko, puisque maillage et textures sont partagés. Si le stock ne suffit pas, le pool **crée** une instance de plus, qui sera ensuite réutilisée : il grandit jusqu'au besoin réel, puis se stabilise.

## Créer un pool dans Unity

Unity fournit `UnityEngine.Pool.ObjectPool<T>`. On lui décrit **quatre actions** :

```csharp
var pool = new ObjectPool<ObjetPoole>(
    createFunc:      () => Creer(),             // nouvelle instance quand aucune n'est libre
    actionOnGet:     o => o.EnReserve = false,  // à la sortie
    actionOnRelease: o => Ranger(o),            // au retour : désactivation
    actionOnDestroy: o => Destroy(o.gameObject),// au-delà de la taille maximale
    collectionCheck: true,                      // erreur si on rend deux fois le même objet
    defaultCapacity: 8,
    maxSize: 48);

var fruit = pool.Get();     // réutilise une instance inactive, ou en crée une
pool.Release(fruit);        // la range pour plus tard
```

On peut aussi écrire son propre pool avec une `Stack<GameObject>` d'objets inactifs : c'est exactement ce que fait `ObjectPool` en interne.

## L'organisation dans Fruity Ninja VR

```mermaid
flowchart LR
    L[FruitSpawnerManager] -- Prendre --> R[(ReserveObjets<br/>un pool par prefab)]
    S[SwordSlicer] -- Rendre --> R
    O[ObjetLance<br/>durée de vie / sortie de zone] -- Rendre --> R
    E[EffetsJeu] -- Prendre --> R
    P[EffetPoole<br/>fin des particules] -- Rendre --> R
    C[ChargeurEffets<br/>Addressables] -- Prechauffer / Vider --> R
```

| Script | Rôle |
|---|---|
| `ReserveObjets` | la réserve de la scène : un `ObjectPool` par prefab, stock initial, statistiques |
| `ObjetPoole` | ajouté à chaque instance : retient l'état d'origine et le rétablit |
| `ObjetLance` | données de jeu d'un fruit, de la pomme d'or ou d'une bombe |
| `EffetPoole` | remise à zéro et relance d'un effet, retour quand les particules sont mortes |
| `MorceauFruit` | porte-morceau réutilisable, maillage de la coupe libéré au retour |
| `SonPoole` | source sonore 3D réutilisable (extra) |

**Stock initial**, préparé pendant le chargement de la scène :

| Prefab | Stock | Justification |
|---|---|---|
| chaque fruit (×10) | 2 | pic mesuré de 3 objets en vol en Normal, 8 au plus en Hardcore, répartis sur 10 types |
| pomme d'or | 2 | 10 % des lancers |
| bombe | 3 | jusqu'à 25 % des lancers en Hardcore |
| jus | 6 | plusieurs coupes en moins d'une seconde, effet d'environ 1 s |
| explosion | 2 | une bombe à la fois en pratique |
| morceau | 12 | 2 par coupe, 8 s de vie |

## Remettre un objet à zéro

Un objet réutilisé ne doit rien garder de sa vie précédente. À chaque sortie de la réserve :

| Élément | Remis à |
|---|---|
| position, rotation | celles demandées |
| échelle | celle du prefab |
| vitesses linéaire et angulaire | zéro (le lanceur applique ensuite sa propre impulsion) |
| `isKinematic`, gravité, interpolation | les réglages du prefab |
| colliders, renderers | activés comme dans le prefab |
| données de jeu (`ObjetLance`) | type, valeur, état « en vol », durée de vie de 1,5 s |
| effet (`EffetPoole`) | couleurs d'origine, particules effacées puis relancées, lumière remise |

## Un fruit ne compte qu'une fois

Chaque sabre a sa propre anti-répétition de 150 ms : deux sabres qui touchent **le même fruit au même instant** le comptaient deux fois en Part 1. `ObjetLance.Resoudre()` marque l'objet comme résolu à la première coupe ou explosion : la seconde est ignorée. Une bombe n'applique donc qu'une seule pénalité.

## Les effets

On réutilise l'**instance complète** du prefab d'effet, pas les particules une à une. Piège rencontré : le jus était teinté en **multipliant** la couleur actuelle du système de particules. Sur une instance réutilisée, la teinte se serait accumulée (rouge, puis rouge × vert = noir). `EffetPoole` retient les couleurs d'origine et recalcule la teinte depuis elles.

## Les morceaux de fruit

EzySlice calcule **de nouveaux maillages** à chaque coupe : ils dépendent de l'angle et de la position du coup (voir [La découpe](02-gameplay.md#la-découpe)), on ne peut pas les réutiliser. En revanche :

- on réutilise le **porte-morceau** (GameObject, `MeshFilter`, `MeshRenderer`, `Rigidbody`, collider) ;
- le maillage calculé est **détruit** quand le morceau retourne dans la réserve. En Part 1, `Destroy(objet)` laissait ces maillages en mémoire jusqu'au changement de scène : le nombre de maillages montait d'environ 120 par partie.

## Retour au pool ou destruction définitive ?

| Événement | Ce qui se passe |
|---|---|
| fruit coupé, bombe explosée, durée de vie écoulée, sortie de zone, fin de partie | **retour au pool** : l'objet est désactivé et réutilisable |
| pool plein (au-delà de 48 instances) | l'instance rendue est **détruite** |
| changement de scène | la réserve est détruite avec la scène, avec toutes ses instances |
| libération des ressources Addressables | les instances du prefab sont **détruites** d'abord, puis le handle est libéré |

## Les vérifier

Les tests automatiques (menu *Fruity Ninja → Tests → Pooling et Addressables*) vérifient : double sabre sur un fruit (+1), double sabre sur une bombe (une pénalité), réutilisation d'une même instance remise à zéro, retour après 1,5 s, 20 jus en rafale, teinte sans accumulation, maillages des morceaux libérés, trois parties de suite sans croissance des réserves, échec de chargement des effets.
