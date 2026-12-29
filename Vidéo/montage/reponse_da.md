# Réponse du monteur à la direction artistique de l'introduction

Réponse à `connaissances/direction_artistique.md`. Essais et images : `exports/_travail/essais_da/`.
Unity est fermé : ce qui en dépend a été lu dans le code, pas essayé. C'est marqué **à tester** (par le testeur-filmeur).

## L'essentiel

**Oui** à l'intention, au toucan sur le ciel, au nouveau style de schéma, aux silhouettes et aux cinq erreurs à corriger.
Quatre réserves changent le projet :

1. **Le sillage crème disparaît sur un ciel clair.** Contraste de 1,1 avec la brume `#DCEBF2`, contre 6,9 avec un bleu soutenu `#2F5673`. Il faut un ciel plus foncé.
2. **Le sillage ne peut pas être une courbe dans un plan moyen.** Dans le cadre actuel, on n'en voit que 3,8 m, une ligne droite. Un battement du jeu fait 26 m : il faut un cadre de 32 m, où le toucan ne mesure plus que 115 px sur 1920.
3. **En plané, une caméra à hauteur de l'oiseau voit l'aile par la tranche** : elle se réduit à un trait. `kEl` entre −8 et 3 convient au battement, pas au plané.
4. **Le mannequin est ce qui risque le plus de paraître amateur.** Je le limiterais aux parties 4, 5 et 8, après un essai.

## Mes essais, jugés honnêtement

| Fichier | Ce qui marche | Ce qui ne marche pas |
|---|---|---|
| `silhouettes.mp4` (2 × 3 s), `planche_silhouettes.png` | Les deux gestes se distinguent tout de suite. Héron : cou replié, pattes qui dépassent, aile qui se plie en remontant. Hirondelle : rafale, virage penché, boucle de lumière. C'est le meilleur emploi du sillage. | Héron : bord des plumes dentelé, ailes un peu étroites, le trait ondule comme un ruban. Hirondelle : trop petite pendant la première seconde. |
| `toucan_ciel_soutenu.png` | Le toucan ressort enfin ; flèches et mots se lisent d'un coup d'œil. | Détourage automatique : pattes perdues, reste de rocher rose sur la queue. Il faut le masque de Unity. |
| `toucan_ciel_clair.png` | Oiseau très lisible. | Le trait s'efface en bas à gauche. |
| `toucan_decor.png` | Le nouveau style tient, même sur ce fond chargé. | Rochers et arbres rouges volent toujours la vedette. |
| `toucan_decor_adouci.png` | La bande grise disparaît presque. | Image délavée, et le gros rocher du premier plan reste : une brume ne suffit pas. |
| `sillage_plan_large.png` | La courbe d'un battement se comprend sans panneau. | Toucan minuscule. Le gris `#B8B8B8` de l'ancien essai est invisible. |

Le héron et l'hirondelle sont calculés par `oiseaux.py` : un petit squelette 3D et des plumes, sans image extérieure.
Ajouter une espèce, c'est surtout changer des proportions et un rythme.

## Temps de rendu

| Travail | Temps | Origine |
|---|---|---|
| Film Unity, 171 s, une passe | 11 min 24 s | mesuré (dates du fichier) |
| Film Unity avec le masque | 15 à 23 min | estimation, à tester |
| Schémas actuels, 171 s, 3 processus | 4 min 45 s | mesuré |
| Nouveau style : sillage, masque, flèches | 1,4 s par image, soit environ 40 min pour 171 s sur 3 processus | mesuré sur une image, puis extrapolé ; le halo peut être calculé en plus petit pour réduire ce temps |
| Silhouettes | environ 1 min 30 s pour 3 s de film | mesuré, deux rendus en parallèle |

La durée finale dépend de la nouvelle voix, pas encore enregistrée.

## Règles communes

| Point | Avis | Raison et solution |
|---|---|---|
| Sillage, fil conducteur | **À adapter** | Projection depuis le CSV vérifiée : elle tombe au dixième de pixel sur le corps. Le garder comme **trait vivant** (parties 1, 9, 10) et comme **courbe** en plan large (6, 7, 8). Ailleurs, un trait court et discret, ou rien. |
| Aucune coupe franche | **À adapter** | Faisable dans Unity. Entre silhouettes et toucan : raccord de silhouette à silhouette. Une coupe sur un battement vaut mieux qu'un déplacement de caméra de 3 s sans raison. |
| Changer d'échelle à chaque partie | **Faisable** | Pistes `kL`, `kAz`, `kEl` déjà prévues. Effort petit. |
| Toucan sur le ciel | **Faisable pour le battement, à adapter pour le plané** | Plané : 15 à 25° sous l'oiseau (`kEl` négatif) ou trois quarts, pour voir la surface des ailes. |
| Liseré de lumière | **À tester** | Le script pose déjà une lumière côté caméra ; en ajouter une derrière est simple. Repli : liseré calculé avec le masque. |
| Pas de gros rochers | **Faisable** | Voir question 4. |
| Bande grise et brume | **À tester** | Voir question 1, « Couleur du ciel ». |
| Couleurs | **À adapter** | Sur un bleu moyen `#5F8CA6`, le rouge du poids tombe à 1,2 de contraste et celui des muscles à 1,1. Garder les teintes, avec un contour `#12222E` sur chaque flèche. Ancien essai : blanc cassé en tirets, avec contour. |
| Force pleine, vitesse au contour | **À adapter** | Bonne idée, mais personne ne la devinera. Ce sont surtout les mots et les symboles qui feront la différence. Contour épais, sinon la flèche fait fil de fer. |
| Trois mots, une équation à la fois | **Faisable** | D'accord sans réserve. Effort petit. |
| Une seconde sans schéma après chaque partie | **À adapter** | Neuf secondes en plus au total. Je la garderais après 2, 4, 7 et 10. |
| Son | **Faisable** | Deux souffles de battement sont repérés dans la prise C (46,43 et 47,83 s, voir `decoupage.md`) ; à réécouter pour vérifier qu'aucun piaillement ne les couvre. Aucun piaillement dans l'introduction. |

## Partie par partie

| # | Avis | Ce que je propose | Effort | Repli |
|---|---|---|---|---|
| 1. Manières de voler | **À adapter** | Quatre oiseaux au lieu de six : passereau, héron, hirondelle, goéland qui plane. Six gestes en une phrase, c'est environ une seconde chacun, trop court pour lire un vol. Le goéland devient le toucan : le toucan 3D, d'abord rempli de noir grâce au masque, retrouve ses couleurs. | moyen | Héron et hirondelle déjà faits, puis toucan |
| 2. Battement, plané | **À adapter** | Flèches et sillage : oui. **Je supprime la rame** : elle fait gadget, et la fiche dit elle-même que l'aile n'est pas une rame ; la voix suffit. Plané vu d'en dessous, avec « altitude » et « distance » en plan large. | moyen | Plan actuel, sans panneau |
| 3. Le corps | **À adapter** | Assombrir et rendre le plumage translucide est simple avec le masque : le fond devient uni, pas besoin de filmer sans l'oiseau. L'anatomie, elle, est le dessin le plus difficile : des ellipses à 60 % de l'image feraient brouillon. Oiseau figé, vrai dessin de profil, un élément à la fois. **Je supprime** les traverses dans l'os. | gros | Oiseau assombri, un os, une réserve et un muscle, en plan moyen |
| 4. Et nous ? | **À adapter** | Mannequin uni et clair, ailes de lumière qui plient, puis manettes. **Je supprime** le sourire (il n'a pas de visage expressif) et le mot « rêver ». Le casque : aucun modèle dans le projet, donc un volume simple, à montrer avant de l'adopter. | gros | Mannequin en silhouette noire, comme les oiseaux |
| 5. Deux mains, quatre forces | **Faisable** | Faire battre le toucan suffit à corriger l'erreur 1. Gros plan sur les mains seulement si l'essai du mannequin est bon. | petit sans mannequin | Toucan seul |
| 6. Premier essai | **À adapter** | Le saut du 8 décembre ne fait que 0,49 m, calculé d'après le code. Cadre d'environ 10 m : la bosse mesure alors une centaine de pixels. Garder le rush dans son cadre. | petit | Courbe dessinée à la même échelle |
| 7. Dosage | **À adapter** | Ancien et nouveau vol à la même échelle : 0,49 m contre 5,15 m, la différence parle d'elle-même. **Je supprime** la table de mixage et les essais intermédiaires sans légende, qui laisseraient croire à de vraies mesures. | moyen | Deux courbes sur le ciel |
| 8. Geste du joueur | **À adapter** | Mannequin et toucan côte à côte, un geste, un effet. **Je supprime** le joueur grand et le joueur petit : un second mannequin pour une demi-phrase. Deuxième battement avant la chute : un simple réglage (`tBatt`). | gros | Toucan seul et deux mains dessinées |
| 9. Tourner | **À adapter** | Quart de tour : 2,25 s à 40° par seconde, un simple réglage. Vue de dos avec sillage courbe et ligne d'horizon. Mannequin au premier plan : non, il cacherait le sillage. Deux points jaunes suffisent pour les mains. | petit | Plan actuel raccourci |
| 10. Le jeu commence | **Faisable** | L'entrée dans la tête existe déjà. Le trait devant nous vient des positions suivantes du CSV. Manettes en bas de l'image : à tester. | petit | Fin actuelle |

## Erreurs relevées

J'accepte les neuf.
- **1, 5, 6, 7, 9** : petites corrections de `forces.py` ou des réglages de tournage.
- **4** : confirmée. À 2:26 dans le CSV, l'oiseau tombe à 8 m/s, la vitesse maximale. Correction par `tBatt`.
- **8** : confirmée. `forces.py` donne toute la poussée d'un coup ; avec la poussée étalée du code du 8 décembre, je trouve 0,49 m.
- **2 et 3** : à refaire avec la partie 3. Il faut exporter la position des os de l'aile, du cou et du bassin ; ils existent dans le modèle.

## Réponses à tes questions

**1. Un masque du toucan ?** Oui d'après le code, **à tester**. Une seconde caméra au même endroit, fond noir, qui ne voit que le toucan placé sur un calque à part. Une seconde vidéo sort en noir et blanc. Limite : elle ignore les objets devant l'oiseau, donc aucun décor ne doit passer devant.
*Couleur du ciel* : la scène utilise le ciel procédural de Unity. Une copie en mémoire permet de changer sa couleur de sol, sa teinte et son exposition pendant le tournage, sans rien enregistrer. Le brouillard est désactivé dans la scène et s'active par le code ; il reste à vérifier que tous les matériaux du décor y réagissent.

**2. `Armature.fbx` ?** Ses os sont accessibles et complets, mains et doigts compris (squelette humanoïde, hiérarchie conservée). On peut donc le poser debout ou assis en tournant les os, animation coupée. **À tester** : épaules bras levés, souvent mal déformées. Oui, son allure de robot me gêne : matériau uni et clair, presque sans reflet. Autre point : le toucan filmé mesure près de 2 m de long. À côté d'un humain, il paraîtra géant ; il faut l'assumer ou le réduire.

**3. Les silhouettes sont-elles assez vivantes ?** Oui pour l'hirondelle. Oui pour le héron après retouche des plumes et du trait. Regarde `silhouettes.mp4`. À vérifier par toi : cou, pattes et rythme.

**4. Un trajet sans rochers ?** Je ne peux pas le chercher sans Unity : le décor est tiré au hasard au lancement. Le plus sûr est de **masquer** pendant le tournage tout ce qui se trouve près de l'oiseau et de la caméra, comme le script le fait déjà pour les vers. Avec la caméra sous l'oiseau, il en restera peu à masquer.

**5. Dix blocs raccordés ?** Oui, autrement : une seule trajectoire calculée d'un bout à l'autre, dont on filme seulement le morceau voulu (`debut` et `duree`). Les raccords sont alors exacts si le décor est identique à chaque lancement, **à tester**. Les horaires sont aujourd'hui écrits en secondes : il faudra les tirer des mots de la nouvelle voix. **Rien ne doit être filmé en entier avant cette voix.**

**6. Aller directement au nid ?** Oui, et je le recommande. « Aujourd'hui, vous êtes un oiseau… » commence sur les deux dernières secondes de vol, puis fondu vers le nid (rush A, 614,9 s). On gagne environ 6,5 s. On perd le menu et le bouton Play : à choisir.

## Ce qui coûte cher pour peu d'effet

1. Joueur grand et joueur petit (partie 8).
2. Casque posé sur le mannequin (partie 4).
3. Traverses dans l'os (partie 3).
4. Table de mixage (partie 7).
5. Fondus de brume entre les parties : un ciel stable du début à la fin suffit.

## Ordre proposé

1. **Essais Unity courts** : ciel foncé, décor masqué, masque du toucan, mannequin uni bras levés. Quatre images fixes décident du reste.
2. **Voix** enregistrée, puis horaires tirés des mots.
3. **Base** : erreurs 1 à 9, toucan sur le ciel, nouveau style, sillage en plan large, fin directe au nid.
4. **Ouverture** : quatre silhouettes, puis le toucan.
5. **Le corps**, avec un dessin validé par toi avant de l'animer.
6. **Mannequin**, seulement si son essai est convaincant.

Les étapes 1 à 4 donnent déjà une introduction nettement meilleure. Les étapes 5 et 6 sont celles où l'on peut perdre en qualité.

## Choix à faire

1. **Ciel** : bleu soutenu et bas doré (mon choix, `toucan_ciel_soutenu.png`) ou ciel clair, avec un sillage peu visible ?
2. **Humain** : mannequin 3D uni, ou silhouette noire dans le style des oiseaux ?
3. **Ouverture** : silhouettes dessinées, ou extraits réels qu'elle fournirait ?
4. **Fin** : aller directement au nid, sans le menu ?
5. **Équations** : les garder toutes les trois, ou seulement celle du battement ?

## Questions à l'expert

1. Quatre espèces au lieu de six : lesquelles garder pour rester fidèle à la phrase ?
2. Sans la rame à l'image, le sens de la partie 2 te convient-il ?
3. Peux-tu décrire un profil anatomique simple (place du poumon, des réserves, du muscle, de l'os) que je dessinerai ?
