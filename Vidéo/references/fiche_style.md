# Fiche de style — BirdFlight

UV RV01, UTC · décembre 2026

Ce document est mon style de montage pour la vidéo BirdFlight (5 min, verticale 1080×1920).
Il part de mesures faites sur deux vidéos de référence (A22 *Kwahka*, A25 *RWALL-E*), puis fixe
mes propres choix. Chaque chiffre « mesuré » vient des scripts de `scripts/` ; les résultats bruts
sont dans `references/mesures/`.

Les réglages appliqués par le script de rendu sont dans `references/style_birdflight.json`.

---

## 1. Coupes

| | A22 Kwahka | A25 RWALL-E | **BirdFlight** |
|---|---|---|---|
| Durée | 130 s | 112 s | 300 s |
| Nombre de plans | 24 | 25 | ~60 |
| Durée moyenne d'un plan | 5,4 s | 4,5 s | **4,9 s** |
| Durée médiane d'un plan | 3,5 s | 2,1 s | ~3 s |
| Plans de moins d'1 s | 5 | 3 | autorisés (jump cuts) |
| Coupes sèches | 30 (13,8 / min) | 23 (12,3 / min) | **coupe sèche par défaut** |
| Fondus au noir | 5 (0,1 à 0,7 s) | 9 (cartons de 0,9 à 5,7 s) | **0,5 s, seulement aux changements de partie** |
| Enchaînés (fondu croisé) | 0 | 0 | **aucun** |
| Coupes calées sur le temps musical | non (au hasard) | non (au hasard) | non imposé |
| Coupes calées sur les pauses de la voix | non (60 % pendant que la voix parle, pour 65 % de temps de voix) | sans voix | les pauses > 0,15 s sont supprimées |

*Mesure : différence d'histogramme image par image (coupe sèche = pic isolé), luminance sous 6/255
(fondu au noir), test de mélange A/B (enchaîné). Les coupes rapides d'A22 vers 87 s et 100 s ont été
vérifiées à l'œil : ce sont de vraies coupes, pas des faux positifs.*

## 2. Image

### Captures (2 par seconde)

| | A22 | A25 | **BirdFlight** |
|---|---|---|---|
| Captures analysées | 261 | 225 | — |
| Luminosité moyenne (0-1) | 0,62 | 0,33 | celle des rushs (jeu clair) |
| Saturation moyenne (0-1) | 0,24 | 0,11 | celle des rushs |
| Captures noires | 1 % | 28 % | ~5 % (cartons + fondus) |
| Palette dominante | `#E1E1D9` `#757C9C` `#425176` `#505135` | `#010101` `#81766D` `#5A5A59` `#3A3F42` | celle du jeu, pas d'étalonnage |

### Mises en page

| | A22 | A25 | **BirdFlight** |
|---|---|---|---|
| Écran partagé | 12 % des captures, 2 ou 3 panneaux côte à côte, de 0,5 à 7,5 s | ~0 % | pas en v1 (vertical : panneaux empilés possibles plus tard) |
| Fond flouté | 15 % des captures, dont 59 % sous du texte | ~1 % | **toujours** : image du jeu en 4:5 (1080×1350) sur le même plan flouté et assombri ; les sous-titres sont dans la bande floue du bas (430 px), sous l'interface du jeu |
| Recadrage | 16:9 plein cadre | 16:9 plein cadre | centré automatiquement sur l'interface du jeu (« Nid », « Oisillons nourris »), barres de fenêtre et de tâches retirées |
| Cartons noirs avec texte | 1 % | 28 %, 0,9 à 5,7 s (médiane ~1,8 s) | **cartons de 1,8 s** pour le titre et les parties |
| Plans de l'avatar à la 3ᵉ personne | 2 plans : avatar à **41 %** puis **25 %** de la hauteur de l'image | aucun | aucun (rushs en vue subjective) |
| Zooms de montage | **0** (0 / 10 s) | **0** (0 / 10 s) | **1 / 10 s, ×1,08, en 1,2 s** (mon choix, voir ci-dessous) |

*Zooms : le premier passage trouvait 5 et 8 « zooms ». Vérifiés image par image, c'étaient des
mouvements dans le jeu (l'oiseau qui s'approche d'une pomme, une tête qui tourne). Avec un détecteur
strict (similitude parfaite, centre fixe), il en reste 0 dans chaque référence.*

**Mon choix pour les zooms.** Les références n'en ont pas, mais elles sont en 16:9. En 9:16,
le recadrage coupe le décor sur les côtés. Un zoom lent ×1,08 au début d'un plan sur deux
(environ 1 toutes les 10 s pour des plans de 5 s) donne du rythme sans cacher le jeu.
Pour copier strictement les références, mettre `"par_10s": 0` dans `style_birdflight.json`.

### Texte et sous-titres

| | A22 | A25 | **BirdFlight** |
|---|---|---|---|
| Police | sans-serif grasse arrondie | sans-serif fine (Light) | **sous-titres : Consolas Bold (mono)** · cartons : Segoe UI Light |
| Couleur | blanc `#FDFEFF`, ombre sombre | gris clair `#CFCFCF` | sous-titres `#FDFEFF` + contour `#111411` · cartons `#CFCFCF` |
| Hauteur des majuscules | 28 px / 720 = 3,9 % de la hauteur (phrases) ; 46 px pour les listes | 78 px / 720 = 10,8 % de la hauteur (cartons) | sous-titres : **3,9 % de la largeur** (42 px) · cartons : 6,1 % de la largeur |
| Position | centré, haut du tiers central (31 à 46 % de la hauteur) ; listes alignées à gauche, marge 10 % | centré au milieu de l'image | **sous-titres en bas, centrés, marge basse 12 %** |
| Fond derrière le texte | image floutée et assombrie | carton noir | bande floutée et assombrie + contour |
| Apparition du texte | coupe | fondu ≈ 0,5 s | sous-titres en coupe, cartons en fondu de 0,5 s |

*Mesure : composantes blanches sur des images choisies, avec une image annotée pour vérifier
(A22 à 15 s et 60 s, A25 à 60,5 s). En vertical, je rapporte les tailles à la largeur, qui
correspond au petit côté des références (720 px → 1080 px).*

## 3. Son

Voix et musique séparées avec Demucs (htdemucs, deux pistes : voix / reste).

| | A22 | A25 | **BirdFlight** |
|---|---|---|---|
| Voix | voix off sur 66 % du temps | **aucune** (texte à l'écran à la place) | voix sur toute la vidéo, pauses > 0,15 s coupées |
| Pauses de la voix | médiane 0,35 s, 90 % sous 1,4 s, 23 pauses > 0,5 s | — | **≤ 0,15 s** |
| Niveau de la voix | −32,8 dBFS RMS | — | −16 LUFS avant mix |
| Musique sous la voix | **−3,7 dB** | (musique seule, −34,8 dBFS) | **−4 dB** |
| Baisse de la musique quand la voix parle | 1,8 dB | — | **2 dB** |
| BPM de la musique | **83,4** (trois méthodes concordantes, très stable) | **136** (suivi des temps et autocorrélation ; médiane locale 123) | **83,4** (vidéo portée par la voix, comme A22) |
| Bruitages de montage | aucun distinct : les 130 attaques fortes sont la batterie (99 sur le temps ; les 31 contre-temps reviennent toutes les 2,88 s = 4 temps) | aucun distinct : 13 attaques, toutes sur le temps, dont une pendant le carton du générique | **un whoosh sur chaque carton**, sons du jeu gardés à −14 dB sous la voix |
| Niveau final | — | — | −14 LUFS (vidéo verticale) |

### Vérifié sur la vidéo test (`exports/test_birdflight.mp4`)

| Réglage | Visé | Mesuré sur le rendu |
|---|---|---|
| Hauteur des majuscules des sous-titres | 42 px | 41 à 43 px |
| Centre horizontal des sous-titres | 50 % | 49,5 à 49,9 % |
| Hauteur des majuscules du titre | 66 px | 66 px |
| Zooms | 1 / 10 s | 0,94 / 10 s |
| Volume final | −14 LUFS | −14,3 LUFS, crête −1,5 dBFS |
| Format | 1080×1920, 30 i/s | 1080×1920, 30 i/s, H.264 + AAC |

## 4. Ce que je garde, ce que je change

- **Je garde** : des plans courts autour de 5 s, presque que des coupes sèches, des cartons noirs à
  texte fin pour annoncer les parties (A25), une voix off avec la musique juste en dessous (A22),
  une musique à 83 BPM.
- **Je change** : le format vertical 1080×1920, des sous-titres mono en bas au centre, les pauses
  coupées à 0,15 s (rythme plus serré que les deux références), un zoom léger toutes les 10 s
  et un whoosh sur les cartons.

## 5. Plan de la vidéo (5 min, d'après la présentation `RV01.pptx`)

Source : [`RV01.pptx`](../RV01.pptx), 8 diapositives en 16:9 (elle remplace l'ancien `RV01.pdf`).

| Partie | Durée | Contenu | Rushs |
|---|---|---|---|
| Titre | 0:00-0:05 | carton « Bird Flight » | — |
| 1. Voler comme un oiseau | 0:05-1:30 | décoller, battre des ailes, planer, freiner, atterrir ; poussée, portance, traînée ; virages par asymétrie des bras | vols en vue subjective |
| 2. Trajectoire en cloche et vol plané | 1:30-2:30 | traînée linéaire, gravité, bras en T ; retours auditifs (vent, souffle), haptiques (vibrations) et visuels (particules) | vols, planés |
| 3. Les vers | 2:30-3:45 | collecter en s'accroupissant, retour sonore, don par inclinaison de la tête et bec ; ver mouvant (3 oisillons), ver malade (vue brouillée) | vers, nid |
| 4. En plus | 3:45-4:35 | mini-map ; oisillons qui s'agitent et piaillent jusqu'à être nourris | nid, HUD |
| Fin | 4:35-5:00 | démo, générique UTC | menu « Bird Flight » |
