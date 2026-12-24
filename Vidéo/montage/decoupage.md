# Découpage de la démo Bird Flight, v13 (6:01,45 ; plafond 6:40)

Source de vérité du contenu. La version exécutable est `montage/timeline.json` : si l'un change, l'autre aussi.

Vidéo de présentation, non évaluée : le but est le plaisir de visionnage (décision de l'utilisatrice, 23/12/2026). Un ver mis
en valeur est attrapé dans la foulée ; ni « Séquence simulée » ni « Autre partie » à l'écran.
La nouvelle introduction (2:27,0) lève la limite de 5:30 (décision de l'utilisatrice, 23/12/2026).
Version précédente : `exports/_travail/timeline_v10.json` et `decoupage_v10.md`.

## Rushs

| Code | Fichier (`rushs/`) | Cadre | Contenu utile |
|---|---|---|---|
| A | `2026-12-17 12-03-08.mkv` | plein écran | menu, nid, envol |
| D | `2026-12-17 12-59-34.mkv` | carré | descente vers le super ver (secours) |
| E | `2026-12-17 13-14-42.mkv` | carré jusqu'à ~140 s, large ensuite | partie presque complète : super ver, retour, nourrissage, victoire |
| C | `simulation_2026-12-23_partie_continue.mkv` | plein écran | partie centrale : vol, trois vers, demi-tour. Jouée par script dans Unity ; son du jeu seul |

À ne pas utiliser :
- `2026-12-08 15-04-22 (1).mkv` : débogage dans l'éditeur, page d'authentification et mails à l'écran. Seul extrait autorisé : l'incrustation
  « Premier essai », déjà dans le film d'introduction.
- `simulation_2026-12-23_partie.mkv` et `simulation_2026-12-22_ver_classique.mkv` : prises simulées non montées (la seconde
  servait jusqu'à la v6).
- `2026-12-17 12-23-17.mkv` (ancien code B) : exploration, remplacée par la prise continue.
- `2026-12-17 12-43-12.mkv` : presque uniquement du ciel ou l'accueil SteamVR.
- A de 198 à 600 s et après 1060 s : menus Windows, éditeur Unity, OBS.

## Plans

Les numéros ne changent pas. Retirés dans la v11 : le tableau à la craie (ancien plan 17) et le carton des commandes (plan 5). Retiré dans la v12 : le menu (plan 2).

| # | Montage | Source | Ce qu'on doit voir et entendre |
|---|---|---|---|
| 1 | 0:00,0 – 0:03,3 | carton | Titre, autrices, UV |
| 17 | 0:03,3 – 2:30,3 | film `exports/_travail/intro/intro_v2.mp4`, 0 – 147,0 | Introduction en dix parties (voir « Introduction ») ; finit en vue à la première personne |
| 3 | 2:30,3 – 2:42,1 | A 614,9 – 626,7 | Les 3 oisillons s'agitent et piaillent ; compteurs |
| 4 | 2:42,1 – 2:57,2 | A 626,7 – 641,8 | Envol, vibrations, vent, minimap. Coupé avant 642,3 : ensuite un ver jamais attrapé apparaît sous les compteurs |
| 22 | 2:57,2 – 3:09,4 | E 328,5 – 340,7 | Vol au casque : virage autour de l'arbre du nid, puis particules. **Score retouché : 0/3 et 0/3** (1/3 et 2/3 dans le rush, voir « retouche » plus bas) |
| 18 | 3:09,4 – 3:23,1 | C 22,5 – 36,2 | Vol, « Ouvrez l'œil ». Placé entre les vers proches ignorés (C 12 – 22,5, puis C 36,5 – 37,6 au bord gauche) ; le ver rouge non attrapé (C 45,8 – 53) reste hors montage |
| 20 | 3:23,1 – 4:17,1 | C 60,8 – 114,8 | Ver classique (0/3 → 1/3, loupe), puis ver malade : son, flou, couleurs |
| 21 | 4:17,1 – 5:05,8 | C 122,8 – 171,5 | Fin de l'effet, score toujours 1/3 (loupe), super ver (3/3, loupe), demi-tour vers le nid |
| 11 | 5:05,8 – 5:15,3 | E 128,5 – 138 | Retour à l'arbre du nid, plein écran (`carre_plein`) |
| 12 | 5:15,3 – 5:32,2 | E 283 – 299,9 | Deux oisillons nourris : 3/3 → 1/3 (loupe) |
| 23 | 5:32,2 – 5:37,9 | E 304,8 – 310,5 | La joueuse quitte le nid et survole les oisillons |
| 13 | 5:37,9 – 5:52,5 | E 400 – 414,6 | Retour, troisième oisillon, 0/3 et 3/3 (loupe à fond foncé) |
| 14 | 5:52,5 – 5:55,5 | E 415,95 – 418,9 | Écran de victoire, dès que le panneau est visible |
| 15 | 5:55,5 – 6:01,5 | carton | Crédits. Ambiance du jeu en fondu |

Aucun plan n'est accéléré, sauf l'incrustation « un des premiers essais » de l'introduction (environ 1,5 fois).

Fondus enchaînés, image et son (`enchaine`, 0,25 à 0,6 s) au début des plans 3, 22, 18, 20, 21, 11, 23 et 13 ; ailleurs, coupes franches.
- 17 → 3 : du vol à la première personne au nid, sans passer par le menu (0,5 s). 21 → 11 et 22 → 18 : 0,25 s, pour que deux affichages ne se superposent pas.
- 18 → 20 : retire les vers ignorés et l'ancien virage.
- 20 → 21 : retire un cycle de couleurs entier (8 s) du ver malade, donc même teinte des deux côtés.
- 12 → 23 : retire 4,9 s d'attente devant le nid, cadrage presque identique.

Un seul « Hi » par action, celui qui précède l'effet (demande de l'utilisatrice). Essais sans effet rendus muets, image intacte,
car une coupe se verrait près du nid : E 288,25, 293,1 et 409,9.
« Hi » de la joueuse ajoutés dans la prise C, qui n'en contient pas (demande de l'utilisatrice, champ `hi_ajoutes`). Voix isolée par
Demucs, posée 0,8 s avant l'effet, le délai du jeu au casque :

| Vidéo | Capture | Source |
|---|---|---|
| 3:41,5 | ver classique | E 286,94 – 287,12 |
| 3:58,0 | ver malade | A 125,355 – 126 |
| 4:51,0 | super ver | E 93,6 – 93,88 |

« Hi » d'origine gardés, vérifiés image par image (`VocalRayCasting.cs` n'allume le viseur que si le mot est reconnu) :

| « Hi » | Viseur | Effet | Preuve |
|---|---|---|---|
| E 287,0 | 287,8 | ~288,5 | Viseur allumé avant le « Hi » de 288,25, qui n'a donc pas causé ce repas |
| E 290,9 | déjà allumé | ~291,8 | Délai de 0,9 s, comme les autres ; le viseur était déjà sur l'oisillon sans effet avant |
| E 408,65 | caché par l'oisillon | 409,5 | Délai de 0,85 s ; seul « Hi » avant l'effet |

Le délai entre chaque « Hi » gardé et son effet n'est pas modifié. Aucun texte ne dit que la reconnaissance marche
du premier coup.

Loupe : agrandissement encadré des pixels du rush au même instant, légendé « Compteur du jeu, agrandi ».
Au plan 13, le fond est foncé (`sombre`), car le ciel blanc cachait les chiffres.
Le score n'est jamais redessiné, sauf dans le plan 22, à la demande de l'utilisatrice (champ `retouche`) : `scripts/retoucher.py` remplace les chiffres « 1 » et « 2 » par les zéros du jeu, pris dans le même rush, et écrit `exports/_travail/plan22/score.mkv`. `monter.py` pose cette petite zone en 1920×1080 avant le cadrage et les fondus. Relancer ce script si les horaires du plan 22 changent ou si le fichier manque. Le curseur de la souris est effacé dans le plan 2 (`masquer`).

## Introduction (plan 17)

- Image : `scripts/intro_v2.py`, 150,2 s à 30 images/s ; la fin après 149,5 sert au fondu vers le plan 3. Le temps du film est celui de la voix.
- Vues du toucan et silhouette humaine : filmées dans Unity en mode édition, fond transparent, scène non modifiée. Partie 3 : `scripts/anatomie.py`.
- Contenu : 1 oiseaux dessinés puis toucan ; 2 battement et plané ; 3 anatomie ; 4 humain ; 5 bras, aile et quatre forces ; 6 un des premiers essais
  (rush du 8 décembre, 11 s autorisées, recadrées, sans son) ; 7 dosage, essais, avant et après à la même échelle (0,49 m et 5,15 m, calculés d'après le code) ;
  8 geste et vol ; 9 virage ; 10 entrée dans le jeu (`toucan_intro.mp4`, 161,2 – 170,5).
- Le tableau de valeurs de la partie 7 est un dessin sans chiffre, pas la feuille réelle.
- Voix : `exports/_travail/voix_intro_v2.wav`, montée par `scripts/voix_intro_v2.py`. Pauses naturelles gardées, +2 dB (`prete`).
- Fond : mêmes extraits de vol qu'avant (rush C), 3 dB plus bas.

## Repères à l'image et au son (secondes du rush)

| Rush | Instant | Événement |
|---|---|---|
| C | 46,43 et 47,83 | Battements (souffle de vent) |
| C | 53 – 60,5 | Virage |
| C | 61 | Le ver classique devient visible |
| C | 74,5 | Pose ; le vent s'arrête net, adouci par 0,45 s de fondu (`poses`), comme à 94,66 et 153,2 |
| C | 80,0 | Viseur vert, 0/3 → 1/3, son de capture |
| C | 96,5 – 124,0 | Ver malade : son, flou et couleurs ; score toujours 1/3 |
| C | 126,6 | Le viseur vert s'éteint |
| C | 135,5 | Le super ver devient visible |
| C | 157,5 | Viseur vert, 1/3 → 3/3, son de capture |
| C | 162 – 171,5 | Demi-tour, envol à 164,6 vers l'arbre du nid |
| A | 614,0 – 614,1 | L'image passe du menu au nid |
| A | 614,2 – 614,65 | Son du ver malade joué par erreur au chargement (spectrogramme) : coupé, entre les plans 2 et 3 |
| A | 626,7 | Vent du premier battement |
| A | 642,5 – 647,5 | Ver rouge sous les compteurs, puis super ver au loin vers 650 : hors montage |
| E | ~124 | Le viseur vert s'éteint |
| E | 287,0, 287,8 puis ~288,5 | « Hi », viseur vert, puis 3/3 → 2/3 |
| E | 288,25 et 293,1 | « Hi » sans effet propre : voix retirée |
| E | 290,9 puis ~291,8 | « Hi », puis 2/3 → 1/3 |
| E | 409,9 | « Hi » de trop, après la victoire : voix retirée |
| E | 408,65 puis 409,5 | « Hi », puis 0/3 et 3/3 nourris, son de victoire |

## Son

Demande : garder les piaillements, l'ambiance de forêt, le vent (plus bas), les sons du jeu et les « Hi » ; retirer
les conversations et les bruits du micro. Fait par `scripts/nettoyer.py`, réglé par le champ `son` de chaque plan.

- Ambiance : la boucle `Ambiance_Forest_Birds_Loop_Stereo.wav` du projet Unity est retrouvée dans le rush au millième
  de seconde, retirée avant le nettoyage, puis remise au même instant et au même niveau. Elle couvre donc les
  passages où une conversation est retirée. Aucun autre son n'est ajouté pendant le jeu.
- Vent : baissé de 11 dB. Les « Hi », les piaillements et les sons du jeu ne le sont pas.
- Niveau : gain fixe sur tout le jeu (`voix.gain_jeu`), sans `loudnorm`, qui remonterait le vent et le fond des passages
  calmes. Plan 3 baissé de 3,5 dB par rapport à la v3 ; un limiteur retient les pointes.
- Plans 18, 20 et 21 : prise sans voix, donc sans Demucs (`sans_voix`). Vent baissé comme ailleurs, +5 dB pour rejoindre l'échelle des
  autres rushs (mesurée sur la boucle d'ambiance). Sons de capture et du ver malade baissés de 4 dB (`jeu_db`).
- Menu (plan 2) et écran de victoire (plan 14) : le jeu n'y joue pas l'ambiance. Le plan 14 est donc muet.
- Crédits (plan 15) : la boucle d'ambiance du jeu reprend là où elle s'est arrêtée à la fin du plan 13, au même niveau,
  avec 1,2 s de fondu d'entrée et 3,5 s de sortie. C'est un habillage sur un carton, pas un son entendu à cet instant du jeu.

Paroles et bruits retirés (secondes du rush) :

| Rush | Instants |
|---|---|
| A | 608,2 – 611,3 ; 614,9 – 615,5 ; 623,1 – 623,7 ; 624,35 – 624,95 |
| E | 303,8 – 306,7 sous les piaillements |
| E | 283,0 – 300,6 sous les piaillements, sauf les « Hi » et les sons de repas |
| E | 407,6 – 414,6 sauf le « Hi » et la victoire ; 415,95 – 418,9 |

## Voix off

Enregistrements de l'utilisatrice, jamais modifiés : `narration/voix_may.mp3` (démo) et `narration/voix_may_vol.mp3`
(introduction). `voix_may_contexte.mp3` ne sert plus depuis la v11. Calage dans le champ `voix` de `timeline.json`, mixage dans `scripts/voix.py`. Vitesse et hauteur inchangées pour la démo ; voix de
l'introduction 5 % plus rapide (`voix_intro.py`).
- Chaque phrase de la démo est ramenée à -16 LUFS ; l'introduction garde son traitement propre.
- Le jeu baisse de 10 dB sous la voix, avec des fondus de 0,3 s. Le rendu s'arrête si une phrase touche un « Hi » ou un son
  de réussite.
- Coupé : « et le vol est perturbé » (faux dans le jeu). « floue » finit par un fondu de 60 ms, et « Et tout ça
  pour aucun ver… » arrive plus loin, pendant l'effet.
- Retirées dans la v11 : la phrase des commandes (ancien carton 5) et celle du virage. La phrase des particules passe du plan 18 au plan 22.

| Vidéo | Plan | Phrase |
|---|---|---|
| 0:00,7 | 1 | Bienvenue dans Bird Flight. |
| 0:03,3 | 17 | Introduction : du vol de l'oiseau au vol en VR (piste montée par scripts/voix_intro_v2.py). |
| 2:28,2 | 17 | Aujourd'hui, vous êtes un oiseau, et ces trois petits oisillons comptent sur vous pour leur trouver de quoi manger. (déborde de 3,4 s sur le plan 3) |
| 2:34,3 | 3 | Vous les entendez ? Ils ont déjà faim. |
| 2:38,7 | 3 | Allez, on déploie ces ailes et on prend son envol. |
| 2:43,3 | 4 | À chaque battement, les manettes vibrent, et le bruit du vent s'intensifie à mesure que vous prenez de la vitesse. |
| 2:52,4 | 4 | Le terrain est plutôt vaste. Heureusement, une mini-carte vous indique où se trouve votre nid. |
| 3:00,2 | 22 | Les petites particules qui défilent autour de vous permettent aussi de mieux ressentir votre vitesse et la circulation de l'air autour de vos ailes. |
| 3:10,7 | 18 | Bon, il ne faudrait pas oublier pourquoi nous sommes partis. Ouvrez l'œil : des vers de terre se cachent un peu partout dans cet environnement et ont été générés aléatoirement dans le décor. |
| 3:29,3 | 20 | Ah, en voilà ! Approchez-vous, visez-le avec votre bec et prononcez le cri de l'oiseau, « Hi », pour l'attraper. |
| 3:44,2 | 20 | Et hop, un premier ver dans le bec. |
| 3:50,9 | 20 | Mais attention, tous les vers ne sont pas bons à manger. |
| 4:01,0 | 20 | Oups, celui-ci était malade. Les couleurs changent, la vision devient floue |
| 4:13,8 | 20 | Et tout ça pour aucun ver à rapporter au nid. |
| 4:30,8 | 21 | Ah bon, cette fois-ci, nous avons trouvé quelque chose de bien plus intéressant : un super ver. |
| 4:37,3 | 21 | Il bouge, il est beaucoup plus gros et, à lui seul, il permet de nourrir les trois oisillons. |
| 4:53,5 | 21 | Jackpot ! |
| 4:54,9 | 21 | Maintenant que notre bec est plein, il est temps de rentrer à la maison. |
| 5:02,3 | 21 | La mini-carte nous indique la direction du nid, mais aussi sa distance et la différence d'altitude. |
| 5:08,3 | 11 | Encore quelques battements d'ailes, nous y sommes presque. |
| 5:11,8 | 11 | À table ! |
| 5:13,0 | 11 | Visez un oisillon et prononcez de nouveau « Hi » pour lui donner un ver. |
| 5:26,4 | 12 | Le compteur s'actualise, et l'oiseau, enfin rassasié, arrête de piailler. |
| 5:33,4 | 23 | Il nous reste un dernier petit affamé à nourrir. Un dernier effort et notre mission sera accomplie. |
| 5:49,8 | 13 | Bon. |
| 5:50,6 | 13 | Et voilà : trois oisillons nourris, un nid bien tranquille, mission accomplie. |

## Ce que le jeu fait vraiment (branche `xr-br`, scène `ground`)

Aucun texte de la vidéo ne doit contredire ce tableau.

| Sujet | Vrai | Faux, à ne pas écrire |
|---|---|---|
| Commande vocale | Le mot reconnu est « Hi ». Le viseur vert reste actif 30 s au plus | « le jeu reconnaît n'importe quel cri » |
| Retour de capture | Un **son** et le score à l'écran | « une voix annonce le score » |
| Viseur vert | L'écoute est active ; portée 10 m | « le viseur est vert parce qu'un ver est visé » |
| Son du ver malade | Il signale le ver malade | « il confirme un gain » |
| Ver classique | +1 | |
| Ver malade | 0 point ; flou et teintes rose, vert, jaune, orange pendant 10 à 30 s | « il fait perdre des points », « il dérègle le vol » |
| Super ver | +3 (3 au plus dans le bec), il rampe en continu | une vitesse chiffrée |
| Nourrir un oisillon | -1 dans le bec, +1 oisillon nourri ; l'oisillon se tait | |
| Virage | Différence de hauteur entre les deux manettes | « on tourne avec la tête » |
| Planer | Bras écartés en T (mode Classique dans `ground`) | « on plane automatiquement » |
| Vibrations | Les deux manettes à chaque battement ; vibration légère en piqué | vibration à la capture d'un ver |
| Vent | Son qui suit la vitesse, bouffée à chaque battement | |
| Particules | Points fixes dans le monde, plus nombreux avec la vitesse | |
| Vignette de confort | Non branchée dans `ground` | toute mention |

Le jeu applique maintenant le maximum de 3 vers dans le bec (`GameManager.maxVers`) : ver classique puis super ver affiche 3/3.

## Plans 18, 20 et 21 : prise continue jouée dans Unity

Aucune capture +1 trouvée dans les rushs au casque (échantillonnés). Le jeu, les vers, le viseur, les sons et le score sont ceux du
jeu ; les mouvements et le mot « Hi » viennent d'un script. Événements : `exports/_travail/simulation/partie_continue.json`.
- Montée sans mention à l'écran, par décision de l'utilisatrice.
- Les trois « Hi » entendus sont ceux de la joueuse, dits au casque à d'autres moments (voir plus haut).

Facultatif : 10 s de la joueuse filmée de face, bras en action. Aucun rush ne montre les gestes, et les vibrations ne peuvent être
montrées que par un texte.
