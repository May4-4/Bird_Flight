# Script de la voix off, partie par partie

Tout ce qui est dit dans la vidéo finale, dans l'ordre, avec les horaires de la vidéo (`demo_bird_flight.mp4`, 6 min 01).
**Le texte ci-dessous est celui de la version finale.** Parties 1 à 10 : introduction. Parties 11 à 20 : partie de jeu.

## Réenregistrer une partie

1. Lire la partie en entier, au calme, avec une seconde de silence avant et après. En cas d'erreur, refaire la phrase entière.
2. Respecter la durée indiquée : l'image est calée sur la voix.
3. Ranger l'enregistrement dans `narration/enregistrements/`, avec le numéro de la partie dans le nom, par exemple `partie_15.m4a`. Ne pas écraser les anciens fichiers.
4. L'intégrer, puis relancer `scripts/monter.py` (rushs nécessaires, voir `PASSATION.md`) :
   - **Parties 1 à 10** : remplacer le morceau dans la liste `MORCEAUX` de `scripts/voix_intro_v2.py`, puis lancer ce script. Si la durée
     change de plus d'une demi-seconde, les dessins de l'introduction ne tombent plus juste : il faut la redessiner.
   - **Accueil et parties 11 à 20** : dans `montage/timeline.json`, champ `voix`, ajouter le fichier dans `fichiers`, puis changer `src`, `de` et `a`
     de la phrase. Le montage s'arrête si une phrase en touche une autre ou couvre un « Hi ».

« Place » : durée à ne pas dépasser avant la phrase suivante, un « Hi » ou un son de réussite.

## Résumé

| Partie | Vidéo | Sujet |
|---|---|---|
| Accueil | 0:00,7 – 0:02,3 | Titre |
| 1 | 0:03,6 – 0:20,4 | Les façons de voler |
| 2 | 0:21,2 – 0:40,1 | Vol battu et vol plané |
| 3 | 0:40,7 – 0:57,7 | Le corps de l'oiseau |
| 4 | 0:58,7 – 1:14,3 | Et l'humain ? |
| 5 | 1:15,2 – 1:29,7 | Nos bras et les quatre forces |
| 6 | 1:30,7 – 1:37,5 | Un des premiers essais |
| 7 | 1:38,4 – 1:55,4 | Trouver le bon dosage |
| 8 | 1:56,4 – 2:20,0 | Battre des bras, planer |
| 9 | 2:20,6 – 2:23,7 | Tourner |
| 10 | 2:24,4 – 2:26,6 | À vous de voler |
| 11 | 2:28,2 – 2:42,0 | Les oisillons ont faim |
| 12 | 2:43,3 – 2:58,3 | Le décollage |
| 13 | 3:00,2 – 3:09,3 | La vitesse |
| 14 | 3:10,7 – 3:22,8 | Chercher des vers |
| 15 | 3:29,3 – 3:46,8 | Le ver classique |
| 16 | 3:50,9 – 4:16,7 | Le ver malade |
| 17 | 4:30,8 – 4:59,1 | Le super ver |
| 18 | 5:02,3 – 5:11,4 | Le retour au nid |
| 19 | 5:11,8 – 5:32,1 | Nourrir les oisillons |
| 20 | 5:33,4 – 5:55,9 | Le dernier oisillon |

## Accueil (voix : `jeu_parties_11_a_20.mp3`)

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 0:00,7 – 0:02,3 | 1,6 s | 3,0 s | 1 | Bienvenue dans Bird Flight. |

## Introduction (plan 17)

### Partie 1 : Les façons de voler

**0:03,6 – 0:20,4** (16,7 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Envol soudain ou petits bonds d'élan, battements rapides ou amples, virages serrés ou longs planés : chaque oiseau a sa manière de voler.

> Mais tous compensent leur poids grâce à la portance, une force que l'air exerce vers le haut, surtout sur leurs ailes.

### Partie 2 : Vol battu et vol plané

**0:21,2 – 0:40,1** (18,8 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Quand l'aile s'abaisse, elle porte l'oiseau et le propulse vers l'avant, un peu comme une rame fait avancer un bateau : c'est le vol ramé, ou battu.

> En vol plané, l'oiseau garde les ailes étendues : il descend en pente douce, entraîné par son poids, soutenu par la portance.

### Partie 3 : Le corps de l'oiseau

**0:40,7 – 0:57,7** (17,0 s), enregistrée dans `intro_partie_3.m4a`

> Tout son corps sert le vol : certains os creux et remplis d'air, des réserves d'air qui alimentent ses poumons même quand il expire, et, à masse égale, des pectoraux mieux oxygénés et plus puissants que les nôtres.

### Partie 4 : Et l'humain ?

**0:58,7 – 1:14,3** (15,6 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Donnez des ailes à un humain : il lui manquerait encore la force pour les battre, et un corps assez léger pour qu'elles le portent.

> Reste le rêve de voler, et la réalité virtuelle pour le vivre. Mais imiter l'oiseau ne suffit pas : il faut donner l'illusion que l'on vole.

### Partie 5 : Nos bras et les quatre forces

**1:15,2 – 1:29,7** (14,5 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Nos bras n'ont ni les plumes ni la courbure d'une aile pour s'appuyer sur l'air. Ils se fatiguent, et chaque main tient une manette.

> Difficile, alors, d'être fidèle aux quatre forces du vol : la portance, la poussée, la résistance de l'air et le poids.

### Partie 6 : Un des premiers essais

**1:30,7 – 1:37,5** (6,8 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Dans l'un de nos premiers essais, chaque battement nous soulevait, puis la gravité effaçait ce gain presque aussitôt.

### Partie 7 : Trouver le bon dosage

**1:38,4 – 1:55,4** (17,0 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Nous avons donc gardé les deux rôles de l'aile, porter et propulser, mais changé leur dosage.

> Pour le trouver, il a fallu mettre et remettre le casque, tester, noter les valeurs dans un tableau, se tromper, et recommencer. Jusqu'à avoir, enfin, l'illusion de voler.

### Partie 8 : Battre des bras, planer

**1:56,4 – 2:20,0** (23,6 s), enregistrée dans `intro_partie_8.m4a`

> Abaisser les deux bras fait prendre de l'altitude, avec un léger élan vers l'avant.

> Au sommet de la courbe, si l'on ne bat plus des bras et que l'on n'ouvre pas ses bras en T, c'est la chute libre. Bras en T, on plane, et la descente ralentit peu à peu.

### Partie 9 : Tourner

**2:20,6 – 2:23,7** (3,1 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Une main plus haute que l'autre, et l'on tourne. L'horizon reste droit, contre le mal des transports.

### Partie 10 : À vous de voler

**2:24,4 – 2:26,6** (2,2 s), enregistrée dans `intro_parties_1_a_10.m4a`

> Et maintenant, à vous de voler.

## Partie de jeu (voix : `jeu_parties_11_a_20.mp3`)

### Partie 11 : Les oisillons ont faim

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 2:28,2 – 2:33,7 | 5,5 s | 6,1 s | 17 | Aujourd'hui, vous êtes un oiseau, et ces trois petits oisillons comptent sur vous pour leur trouver de quoi manger. |
| 2:34,3 – 2:36,2 | 1,9 s | 4,4 s | 3 | Vous les entendez ? Ils ont déjà faim. |
| 2:38,7 – 2:42,0 | 3,3 s | 4,6 s | 3 | Allez, on déploie ces ailes et on prend son envol. |

### Partie 12 : Le décollage

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 2:43,3 – 2:49,7 | 6,3 s | 9,1 s | 4 | À chaque battement, les manettes vibrent, et le bruit du vent s'intensifie à mesure que vous prenez de la vitesse. |
| 2:52,4 – 2:58,3 | 5,8 s | 7,8 s | 4 | Le terrain est plutôt vaste. Heureusement, une mini-carte vous indique où se trouve votre nid. |

### Partie 13 : La vitesse

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 3:00,2 – 3:09,3 | 9,1 s | 10,5 s | 22 | Les petites particules qui défilent autour de vous permettent aussi de mieux ressentir votre vitesse et la circulation de l'air autour de vos ailes. |

### Partie 14 : Chercher des vers

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 3:10,7 – 3:22,8 | 12,1 s | 18,6 s | 18 | Bon, il ne faudrait pas oublier pourquoi nous sommes partis. Ouvrez l'œil : des vers de terre se cachent un peu partout dans cet environnement et ont été générés aléatoirement dans le décor. |

### Partie 15 : Le ver classique

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 3:29,3 – 3:38,4 | 9,1 s | 11,4 s | 20 | Ah, en voilà ! Approchez-vous, visez-le avec votre bec et prononcez le cri de l'oiseau, « Hi », pour l'attraper. |
| 3:44,2 – 3:46,8 | 2,6 s | 6,7 s | 20 | Et hop, un premier ver dans le bec. |

### Partie 16 : Le ver malade

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 3:50,9 – 3:54,0 | 3,1 s | 6,3 s | 20 | Mais attention, tous les vers ne sont pas bons à manger. |
| 4:01,0 – 4:05,5 | 4,5 s | 12,8 s | 20 | Oups, celui-ci était malade. Les couleurs changent, la vision devient floue |
| 4:13,8 – 4:16,7 | 2,9 s | 17,0 s | 20 | Et tout ça pour aucun ver à rapporter au nid. |

### Partie 17 : Le super ver

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 4:30,8 – 4:36,1 | 5,3 s | 6,5 s | 21 | Ah bon, cette fois-ci, nous avons trouvé quelque chose de bien plus intéressant : un super ver. |
| 4:37,3 – 4:43,0 | 5,7 s | 12,9 s | 21 | Il bouge, il est beaucoup plus gros et, à lui seul, il permet de nourrir les trois oisillons. |
| 4:53,5 – 4:54,3 | 0,8 s | 1,4 s | 21 | Jackpot ! |
| 4:54,9 – 4:59,1 | 4,2 s | 7,4 s | 21 | Maintenant que notre bec est plein, il est temps de rentrer à la maison. |

### Partie 18 : Le retour au nid

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 5:02,3 – 5:08,0 | 5,7 s | 6,0 s | 21 | La mini-carte nous indique la direction du nid, mais aussi sa distance et la différence d'altitude. |
| 5:08,3 – 5:11,4 | 3,1 s | 3,5 s | 11 | Encore quelques battements d'ailes, nous y sommes presque. |

### Partie 19 : Nourrir les oisillons

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 5:11,8 – 5:12,5 | 0,7 s | 1,2 s | 11 | À table ! |
| 5:13,0 – 5:18,1 | 5,1 s | 5,4 s | 11 | Visez un oisillon et prononcez de nouveau « Hi » pour lui donner un ver. |
| 5:26,4 – 5:32,1 | 5,7 s | 7,0 s | 12 | Le compteur s'actualise, et l'oiseau, enfin rassasié, arrête de piailler. |

### Partie 20 : Le dernier oisillon

| Vidéo | Durée | Place | Plan | Texte |
|---|---|---|---|---|
| 5:33,4 – 5:41,6 | 8,2 s | 12,2 s | 23 | Il nous reste un dernier petit affamé à nourrir. Un dernier effort et notre mission sera accomplie. |
| 5:49,8 – 5:50,3 | 0,5 s | 0,8 s | 13 | Bon. |
| 5:50,6 – 5:55,9 | 5,4 s | 10,9 s | 13 | Et voilà : trois oisillons nourris, un nid bien tranquille, mission accomplie. |
