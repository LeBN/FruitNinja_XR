# 12 · Charger la bonne version selon la plateforme : les Addressables

> **En bref** : les effets (jus, explosion) et l'apparence des sabres existent en variante **PCVR** et en variante **Quest**. Ils ne sont plus référencés directement par les scènes : ils sont rangés dans des **groupes Addressables**, et chaque build ne contient que les groupes de sa plateforme. À l'exécution, le jeu détecte la plateforme, charge la bonne variante en asynchrone, s'en sert pour alimenter les pools, puis la libère en quittant la scène.

[← Retour au README](../README.md)

---

## Sommaire

- [Pourquoi pas une simple référence ?](#pourquoi-pas-une-simple-référence-)
- [Groupes, adresses et labels](#groupes-adresses-et-labels)
- [Le nom d'un groupe ne filtre rien](#le-nom-dun-groupe-ne-filtre-rien)
- [Le cycle de vie](#le-cycle-de-vie)
- [Si le chargement échoue](#si-le-chargement-échoue)
- [Le sabre en deux versions](#le-sabre-en-deux-versions)
- [Générer le contenu et les builds](#générer-le-contenu-et-les-builds)

---

## Pourquoi pas une simple référence ?

En Part 1, le sabre référençait **les deux variantes** de chaque effet, et `PlatformFx` choisissait à la compilation. Résultat : **les deux variantes étaient dans les deux builds**. Tout ce qu'une scène référence est embarqué, utilisé ou non.

Avec les Addressables, la scène ne référence plus l'asset : elle demande une **adresse** (une clé texte), et le système charge l'asset depuis un **bundle**, avec ses dépendances (matériaux, textures, maillages).

## Groupes, adresses et labels

| Groupe | Adresse | Labels | Contenu |
|---|---|---|---|
| `FX_PCVR` | `FX/Jus/PCVR`, `FX/Explosion/PCVR` | `fx`, `pcvr` | effets complets |
| `FX_Quest` | `FX/Jus/Quest`, `FX/Explosion/Quest` | `fx`, `quest` | effets allégés |
| `Sabre_PCVR` | `Sabre/PCVR` | `sabre`, `pcvr` | apparence détaillée du sabre |
| `Sabre_Quest` | `Sabre/Quest` | `sabre`, `quest` | apparence allégée du sabre |

À l'exécution, `ChargeurEffets.Variante` vaut `Quest` si `Application.platform == Android`, sinon `PCVR`. Le chargeur demande `FX/Jus/{variante}` et `FX/Explosion/{variante}`.

## Le nom d'un groupe ne filtre rien

Appeler un groupe `FX_Quest` ne l'exclut pas du build Windows : **par défaut, tous les groupes sont inclus dans tous les builds**. Ce qui décide, c'est le réglage **Include In Build** du groupe. `ConstructionBuilds` le règle avant chaque build :

| Build | Groupes inclus | Groupes exclus |
|---|---|---|
| Windows PCVR | `FX_PCVR`, `Sabre_PCVR` | `FX_Quest`, `Sabre_Quest` |
| Meta Quest | `FX_Quest`, `Sabre_Quest` | `FX_PCVR`, `Sabre_PCVR` |

Il faut distinguer deux choses :

- **inclus dans le build** : présent dans les fichiers de l'application (bundles listés par le build) ;
- **chargé en mémoire** : réellement demandé par le jeu à l'exécution.

La galerie de debug demande **les deux** variantes : celle de l'autre plateforme échoue et affiche « non inclus », ce qui montre le filtrage dans le casque.

## Le cycle de vie

```mermaid
sequenceDiagram
    participant Sc as Scène de jeu
    participant C as ChargeurEffets
    participant A as Addressables
    participant R as ReserveObjets
    Sc->>C: Awake
    C->>A: LoadAssetAsync("FX/Jus/Quest")
    A-->>C: Succeeded (prefab + dépendances)
    C->>R: Prechauffer(prefab, 6)
    Note over R: les coupes prennent et rendent des instances
    Sc->>C: OnDestroy (on quitte la scène)
    C->>R: Vider(prefab) : instances détruites
    Sc-->>C: sceneUnloaded
    C->>A: Release(handle)
```

> [!IMPORTANT]
> Un handle reste ouvert **tant que des clones existent**, même inactifs dans un pool. Libérer le handle avant de détruire les clones laisserait des objets sans leurs matériaux ni leurs textures. La libération est faite **après** la fermeture de la scène (`sceneUnloaded`), quand plus aucun clone ne peut exister.

## Si le chargement échoue

Adresse absente du build, contenu non généré, fichier corrompu : le handle passe en `Failed`. Le chargeur l'affiche (état « ÉCHEC… » dans la galerie de debug, erreur dans le journal) et **le jeu continue sans l'effet** : les coupes et le score fonctionnent. Les tests automatiques simulent cet échec avec une adresse inexistante.

## Le sabre en deux versions

Le sabre est **toujours sous les yeux**, à quelques centimètres : c'est l'objet qui mérite le plus de détail sur PC, et celui dont les textures pèsent le plus sur le Quest. La logique (découpe, collider, sons, reflet) reste dans la scène ; seule l'**apparence** vient de la variante chargée. Les deux variantes gardent la même forme, donc les mêmes interactions.

Le détail des différences et leur effet sur la mémoire est dans [Mesures et performances](13-mesures-performances.md).

## Générer le contenu et les builds

1. *Window → Asset Management → Addressables → Groups* : vérifier les quatre groupes.
2. Menu *Fruity Ninja → Builds* : chaque build inclut seulement les groupes de sa plateforme, génère le contenu Addressables (*Build → New Build → Default Build Script*), puis construit l'application.
3. En ligne de commande : voir [Builds et déploiement](08-builds-et-deploiement.md).
