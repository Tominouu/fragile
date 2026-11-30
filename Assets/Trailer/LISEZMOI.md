# Trailer (intro du jeu)

**Ouverture** : plan serré sur la télé vu depuis le tabouret, en contre-plongée (7,5 s, on regarde le match), puis la
caméra recule vite (2,5 s) le long du regard jusqu'aux yeux du joueur. Pendant ce plan la vue
est conduite (travelling), mais **jamais orientée** : le joueur peut tourner la tête à tout moment.

Le joueur est assis au comptoir du bar et regarde la fin d'un match à la télé, les mains posées sur le comptoir.
Son équipe (FRA) touche le poteau, l'adversaire marque (1-2), coup de sifflet final… et **le personnage pète un câble**.
Le joueur ne contrôle plus que **sa tête** : ses mains (celles du personnage) agissent seules.
1. Les poings se serrent et tremblent, puis tapent sur le comptoir (les verres sautent).
2. Il attrape ce qui traîne devant lui (verre, bouteille) et le jette dans la télé (deux fois si possible) : l'écran explose et le son du match se coupe.
3. Il se lève et balaie le comptoir d'un revers de la main gauche.
   Les télés restent **accrochées** pendant l'intro (fissurées, jamais décrochées) ; en jeu, toutes redeviennent
   cassables jusqu'au bout.
4. **À mains nues uniquement** (aucune arme pendant l'intro : armes à feu et batte sont cachées) : il saisit une
   bouteille et la fracasse sur le marbre, enchaîne les coups de poing dans ce qui reste debout, puis abat ses deux
   poings joints sur le comptoir… **coupure au noir** à l'impact.
5. Le Bar est rendu au joueur **dans l'état où la crise l'a laissé** (télé cassée, verres brisés, débris) : pas de
   rupture entre l'intro et le jeu. Les clients sont partis, les armes sont revenues à leur place, les écrans encore
   entiers reprennent la vidéo du bar. (Décocher « Keep Wrecked Bar » pour recharger un Bar intact.)

Pendant le match, le **bar est plein** : clients au comptoir, aux tables, dans le salon, au mange-debout, un barman.
Au sifflet final, tout le monde se tourne vers le personnage ; au premier coup de poing, **ils s'enfuient tous** par la
porte de sortie (elle s'ouvre). Quand le joueur prend la main, il n'y a plus personne. Aucune arme pendant l'intro
(elles sont toutes dans le jeu, à leur place). Le joueur reprend la main **là où la cinématique s'arrête** (un pas en
arrière du tabouret).

Cœur qui s'emballe, souffle, bord de vision rouge (le centre reste dégagé pour voir la casse) et vibrations des manettes
accompagnent la crise. A / X (ou Espace dans l'éditeur) : passer l'intro.

## Le « break » du coup final
À l'impact des deux poings : fracas net, éclair rouge, noir. Au même instant tout le son du bar s'étouffe (filtre sur les
oreilles du joueur, télé baissée), le cœur s'arrête, et il ne reste qu'un choc sourd et un sifflement d'oreille
(`TrailerSynth.Stun`). Quand la vue revient, au début du jeu, le son se rouvre en 1,4 s.

## La chaîne de télé (`TrailerTvFeed`)
Si `Assets/Trailer/Resources/TrailerVideo/intro.mp4` existe (ou si une vidéo est glissée dans « Tv Clip »), elle est
diffusée **avec son son** sur toutes les télés, de la première image de l'intro jusqu'à l'outro, et remplace le faux
match et la vidéo d'ambiance du bar. La télé cassée **pendant l'intro** garde son image sous les fissures (et son son)
jusqu'à ce que le joueur la décroche : elle s'éteint alors. Une télé cassée par le joueur s'éteint, et le son baisse à
chaque télé perdue.
- **L'intro dure exactement « Intro Length » (25 s)** : le joueur prend la main à la 25e seconde de la vidéo. Les
  poings se serrent au but (« Video Goal At », 10,7 s), la crise démarre à « Video Rage At » (11,4 s) et le coup final
  est calé sur l'heure : la crise saute des gestes si elle est en retard, martèle le comptoir si elle est en avance.
- Intro passée (Espace) : la chaîne saute à la 25e seconde, le jeu commence toujours au même moment de la vidéo.
- Les deux vidéos (`intro.mp4` 720p, `outro.mp4` 540p) contiennent des extraits sous droits : elles sont **ignorées par
  Git** (dépôt public). À copier à la main chez chaque développeur ; sans elles, le Trailer retombe sur le faux match
  et le téléphone reste éteint. Conversion utilisée : `ffmpeg -i source.mp4 -vf scale=1280:720 -crf 25 -c:a aac intro.mp4`.

## L'outro (`TrailerOutro`)
Deux minutes après que le Bar a été rendu au joueur (réglage « Gameplay Duration » du `TrailerDirector`, 0 = pas d'outro),
le joueur ne contrôle plus ses déplacements ni ses mains ; **sa tête reste libre** (aucune vue imposée, nulle part
dans le Trailer) :
1. ce qu'il tenait tombe, les bras retombent ;
2. le téléphone vibre deux fois dans la poche, la main droite va le chercher ;
3. la main le lève **devant le regard** : le corps suit la tête, le téléphone reste devant le joueur où qu'il regarde ;
4. l'écran joue son animation pendant « Phone Duration » (8 s par défaut ; une vidéo plus longue est jouée en entier),
   tenu à bout de bras (52 cm : plus près, il est flou dans le casque) ;
5. fondu au noir, **fin du jeu** (l'application se ferme ; décocher « Quit At End » pour rester sur le noir).

- Le téléphone est généré par le code (coque à coins arrondis + écran 16:9), tenu **en paysage**. Il joue
  `Resources/TrailerVideo/outro.mp4` avec son son (ou la vidéo glissée dans « Phone Video », ou l'image « Phone Screen ») ;
  le son des télés s'efface quand l'outro commence.
- L'outro vit dans un objet persistant (`[Trailer] Outro`), créé à la fin de l'intro : rien n'est ajouté à `Bar.unity`.
  Le Bar lancé seul (sans passer par la scène Trailer) n'a donc pas d'outro.
- Dans l'éditeur : touche **0** (zéro, la touche « à » sans Maj sur un clavier Mac français) ou **O** pendant le jeu
  pour la déclencher sans attendre.
- À régler à l'œil : pose de la main derrière le téléphone (`HoldRot`, `PhoneFromPalm`), cadrage (`PhoneAt`, `PushIn`),
  regard vers la poche (`LookPocket`), dans `TrailerOutro`.

## Le personnage (`TrailerGhost`)
Il joue la **vraie** partie, avec les systèmes de Tom :
- il déplace les manettes virtuelles (le TrackedPoseDriver est coupé pendant l'intro) et pilote les doigts (`ControllerHandPose.ApplyPose`) ;
- il saisit avec XRI (`StartManualInteraction`) : la main se referme sur l'objet comme en jeu ;
- lancers et bouteilles fracassées cassent avec la physique et les règles normales (`Breakable`, `TvBreakable`) ; une
  sécurité casse l'objet s'il a raté. Coups de poing : `Breakable.Shot` sur la cible touchée.

Tout est placé à partir du tabouret choisi : dessus du comptoir trouvé par rayons, verres et bouteilles à portée de main,
Les gestes sont décrits dans `TrailerGhost` (positions en mètres dans le repère du corps : x droite, y haut, z vers le comptoir).

## Les clients (`TrailerCrowd`, `BarClient`)
- **Modèles** : `Assets/Trailer/Clients` (12 clients + barman, ~13 k triangles chacun, textures 1024 / 512 sur Quest),
  générés par `Tools/Blender/generate_clients.py` avec MPFB (MakeHuman pour Blender). Assets **CC0** uniquement
  (voir `Clients/CREDITS.txt`). Pour en refaire : installer MPFB + les packs CC0, modifier la liste `CLIENTS`, puis
  `blender -b --python Tools/Blender/generate_clients.py -- Assets/Trailer/Clients`.
- **Qualité vérifiée à la génération** : squelette calé sur le corps (hanches, coude plié), mâchoire et yeux fixés à la
  tête, et personnage complet (yeux, sourcils, cils, cheveux, textures), sinon il n'est pas exporté. Dans Unity,
  **Fragile > Trailer > Diagnostiquer les clients** anime chacun hors scène (7 animations) et vérifie membres, sens et
  matériaux (rendus et rapport dans `Temp/TrailerDiag`). Les matériaux sont construits par `TrailerClientsImport`.
- **Animations** : `Assets/Trailer/Animations` (Quaternius Universal Animation Library, CC0), retargetées par Unity
  (Humanoid). **Fragile > Trailer > Préparer les clients du bar** choisit les clips par mots-clés (idle, sit, talk,
  sprint…), construit `Clients/Clients.controller` (passe IK pour les regards) et le branche dans la scène Trailer.
- **Places** retrouvées par le nom des meubles du Bar : `Tabouret` (sauf celui du joueur), `Fauteuil`, `Fauteuil lounge`,
  `Canapé`, `Banc`, `Tonneau mange-debout`, `Cible de fléchettes`, barman dans le `Comptoir`. Les plus proches du joueur
  sont remplies d'abord (18 clients par défaut, réglage « Max Clients »).
- **Fuite** : grille du sol (25 cm) + champ de distances depuis la `Porte de sortie` (évite meubles et joueur), chemins
  lissés, séparation entre fuyards, départs en vagues. Le battant (statique dans le Bar) est caché et remplacé par une
  copie qui pivote ; un couloir sombre est posé derrière.
- **Physique** : chaque client a un ragdoll (Rigidbody + CharacterJoint sur 11 os) qui suit l'animation ; en courant ils
  bousculent verres et bouteilles ; touchés par un objet lancé assez vite ou par la batte, ils s'effondrent pour de vrai.

## Pourquoi le Trailer reste synchronisé avec le Bar
- `Assets/Scenes/Trailer.unity` ne contient **qu'un seul objet** (`Trailer`, composant `TrailerDirector`).
  Il n'y a **aucune copie du bar** dedans.
- Au lancement, il charge la **vraie** scène `Bar` en plus (chargement additif). Tout ce que Tom change dans
  `Bar.unity` (meubles, éclairage, casse, sons…) apparaît donc tout seul dans le Trailer.
- Les points d'accroche sont retrouvés **par leur nom** à chaque lancement (`TrailerAnchors`) :
  - le `XR Origin` du bar ;
  - l'objet `Télés` (ou le composant `TvVideo`) et ses renderers `Écran` ;
  - les objets `Tabouret`. Le meilleur tabouret est choisi automatiquement : écran de face, rien devant, à environ 2,6 m.
- Le Trailer **ne modifie jamais** le fichier `Bar.unity` : il casse le bar en cours de partie, comme le joueur.
- Tous les fichiers du Trailer sont à part (`Assets/Trailer`, `Assets/Scripts/Trailer`, `Scripts/Editor/TrailerTools.cs`,
  `Scenes/Trailer.unity`) : fusionner `main` dans la branche `trailer` ne crée pas de conflit.

Ce qui casserait le lien : renommer `Télés`, `Écran` ou `Tabouret`, ou supprimer le XR Origin. Dans ce cas, le Trailer
écrit un avertissement et lance directement le Bar. Sans batte ou sans comptoir devant le tabouret, la crise est
raccourcie (coups de poing seulement).

## Récupérer les modifications de Tom
```
git checkout trailer
git pull origin main        # ou : git fetch && git merge origin/main
```
Puis dans Unity : **Fragile > Trailer > Vérifier la synchro avec le Bar**. Le résultat s'affiche dans la Console
(place choisie, nombre d'écrans, avertissements).

## Menus « Fragile > Trailer »
| Menu | Rôle |
|---|---|
| Installer la scène Trailer | crée ou répare `Scenes/Trailer.unity` et la met **en premier** dans le build (Bar juste après) |
| Vérifier la synchro avec le Bar | ouvre le Bar à côté, retrouve les points d'accroche, écrit le rapport, referme le Bar |
| Aperçu de la place du joueur | cadre la vue de scène depuis les yeux du joueur assis (Bar laissé ouvert : **ne pas l'enregistrer**) |
| Jouer le Trailer | ouvre la scène Trailer et lance le mode Play |

## Réglages (objet `Trailer`, composant `TrailerDirector`)
- **View Point** : force la place des yeux (un Transform placé dans la scène Trailer). Vide = choix automatique.
- **Ouverture** : case à décocher pour la supprimer, serrage du plan (« Close Up »), durée du plan serré, du recul et
  du passage à la vue libre. Le match continue pendant l'ouverture (l'occasion à 5 s tombe pendant le recul).
- **Match** : noms et couleurs des équipes.
- **Déroulé** : moments clés (occasion 5 s, but 12 s, sifflet 17 s, noir final 1,5 s…). La crise dure le temps de ses gestes (environ 15 s).
- **Sons** : vides = générés par le code (`TrailerSynth`). On peut y glisser de vrais fichiers (droits vérifiés).

## Le faux match (`FakeMatch`)
Petit stade généré très loin sous la scène (y = −2000, hors de vue), filmé par une caméra « réalisateur télé » dans une
RenderTexture 640×360 affichée sur les 4 écrans. Terrain, foule et panneaux sont des textures générées. Les joueurs sont
des capsules : 4-4-2, passes, pressing et interceptions simples. Les temps forts sont scriptés. Score, chrono
et bandeaux (BUT !, TERMINÉ) en TextMeshPro. Aucune image ni vidéo sous droits.

## À régler après les premiers essais au casque
- Orientation des mains (`PalmRoll`, angles des poings) : dépend de la pose des manettes Quest, à ajuster à l'œil.
- Trajectoires des coups (`BareHands`, `Punch`, `SmashOnCounter`) selon la hauteur réelle du comptoir.
- Pas encore de titre « FRAGILE » sur le noir final.
- Hauteur des clients assis (dépend du clip « assis » choisi) et orientation sur le canapé / les bancs.
- Coût sur Quest : 18 clients ≈ 240 k triangles en plus pendant l'intro (baisser « Max Clients » si besoin).
