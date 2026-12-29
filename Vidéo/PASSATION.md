# Passation — session VS Code fermée le 22/12/2026

Ce fichier résume ce que l'autre session a fait et ce qui reste en cours.

## Avant de refaire le montage : remettre les rushs

**Il faut les rushs dans le dossier `rushs/`, sous leur nom exact.** Ils ne sont pas sur GitHub (trop lourds, et certains
contiennent des conversations) : les demander à l'équipe. Sans eux, `scripts/monter.py` ne peut pas refaire la vidéo.

**`git pull` ne les apporte pas : les ajouter à la main.** Les 5 rushs du 17/12 filmés au casque ne suffisent pas : il faut aussi la
simulation `partie_continue`, et le rush du 8/12 pour redessiner l'introduction. Seuls les fichiers ci-dessous sont utilisés.

| Fichier dans `rushs/` | Taille | Sert à |
|---|---|---|
| `2026-12-17 12-03-08.mkv` (A) | 926 Mo | démo |
| `2026-12-17 13-14-42.mkv` (E) | 296 Mo | démo |
| `simulation_2026-12-23_partie_continue.mkv` (C) | 477 Mo | **indispensable** : démo de 3:09 à 5:06, et son de fond de l'introduction |
| `2026-12-08 15-04-22.mkv` | 493 Mo | seulement pour redessiner l'introduction (`scripts/intro_v2.py`). |

**Pourquoi la simulation `partie_continue` est indispensable :** elle fournit presque 2 minutes de la vidéo, le vol et les trois vers
(plans 18, 20 et 21), et le son du jeu sous toute l'introduction (plan 17). Sans elle, `scripts/monter.py` s'arrête. Pour s'en
passer, il faudrait refilmer ces plans et choisir un autre fond sonore dans `montage/timeline.json`.

Les deux autres simulations (`simulation_2026-12-22_ver_classique.mkv`, `simulation_2026-12-23_partie.mkv`) et les autres
rushs ne sont pas utilisés par la version finale. `2026-12-17 12-59-34.mkv` (D) est déclaré dans
`montage/timeline.json`, mais aucun plan ne s'en sert.

### Logiciels à installer

- **FFmpeg** (avec libass) : `winget install Gyan.FFmpeg`
- **Python** 3.11 ou plus récent, puis `pip install numpy scipy soundfile opencv-python pillow demucs`
- **Demucs** sépare les voix du son du jeu. Il sert au premier montage : les sons séparés ne sont pas sur GitHub, il les recalcule.
- **Windows ou Linux.** La vidéo a été faite sous Windows, avec ses polices (Segoe UI, Cambria). Sous Linux (montage complet pas encore testé) :
  - installer FFmpeg et les polices proches, par exemple sous Ubuntu ou Debian : `sudo apt install ffmpeg fontconfig fonts-open-sans fonts-crosextra-caladea` ;
  - remplacer `python` par `python3` dans les commandes, de préférence dans un environnement virtuel (`python3 -m venv`) ;
  - les scripts prennent alors la police la plus proche : l'aspect et la largeur des textes changent un peu, à vérifier à l'image.
    Pour garder exactement le même rendu, faire le montage final sous Windows ;
  - `scripts/rendu.py` et `scripts/mesure_style.py` ne marchent que sous Windows, mais ne servent pas à la vidéo finale.

### Raccourcir la vidéo

Il faut les rushs A, E et C, et les logiciels ci-dessus. Changer `de` et `a` des plans dans `montage/timeline.json`, puis lancer
`scripts/monter.py` (mode d'emploi en tête du fichier). L'introduction est le plan 17 : elle se coupe de la même façon, sans la
redessiner. La voix off est calée sur la vidéo : après une coupe, vérifier les horaires des phrases (champ `voix`).

### Réenregistrer la voix off

Tout est dans `narration/script_voix_off.md` : le texte de chaque partie (1 à 20), ses horaires dans la vidéo, la durée à respecter et la
marche à suivre.

### Redessiner l'introduction (seulement pour changer ses dessins)

Trois éléments en plus, absents de GitHub car trop lourds, à demander à l'équipe :

| Fichier | Taille | Où le mettre |
|---|---|---|
| `images_unity.zip` | 328 Mo | à décompresser dans `exports/_travail/intro/` |
| `toucan_intro.mp4` | 535 Mo | `exports/_travail/intro/` |
| `2026-12-08 15-04-22.mkv` | 493 Mo | `rushs/` |

`images_unity.zip` contient les images du toucan et du joueur filmées dans Unity sur fond transparent (`vues/`) et celles de
l'anatomie (`anatomie/`). **Ce ne sont pas les simulations**, qui sont des parties de jeu filmées.

```
python -X utf8 -P scripts/intro_v2.py images exports/_travail/intro/images_unity/vues exports/_travail/intro/images_unity/anatomie SORTIE 0 4506
ffmpeg -framerate 30 -i SORTIE/v%05d.jpg -vf "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p" -c:v libx264 -preset veryfast -crf 16 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv exports/_travail/intro/intro_v2.mp4
```

`SORTIE` est un dossier vide à créer avant. Les images sont numérotées à 30 par seconde.

### Ce qui n'est pas sur GitHub

Sur GitHub (branche `video-demo`, dossier `Vidéo/`), `rushs/` est vide exprès. Le reste y est, sauf :
- `exports/_travail/sep/` et `exports/_travail/voix/` : sons intermédiaires, recalculés pendant le montage (Demucs nécessaire) ;
- les essais et les anciennes versions (découpages, timelines, journaux) ;
- `images_unity.zip` et `toucan_intro.mp4` (voir plus haut), et `intro_annotee.mp4`, une ancienne introduction ;
- les vidéos d'inspiration (projets d'autres étudiants), tous les brouillons, `exports/controle/` et les voix de synthèse.

Version finale : `exports/demo_finale.mp4` (6 min 01, 24/12/2026). Sur GitHub, c'est
`demo_bird_flight.mp4`, en version allégée.

## Dossier `references/` : sources d'inspiration

Ce dossier contient les **vidéos modèles** dont on s'est inspiré pour le style de la nôtre. Rien n'en est repris dans le montage.

- `A22 Kwahka.mp4` et `A25 RWALL-E.mp4` : vidéos modèles, projets d'autres étudiants. Absentes de GitHub.
- `fiche_style.md` et `style_birdflight.json` : le style retenu, tiré de ces deux modèles.
- `mesures/` : mesures faites sur les deux modèles (rythme, mise en page, son).

## Outils installés (testés)

| Outil | Emplacement / usage |
|---|---|
| FFmpeg 9.1 (avec libass) | `%USERPROFILE%\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin\` |
| whisper.cpp b5907 (binaires précompilés) | `%USERPROFILE%\tools\whisper.cpp\Release\whisper-cli.exe`, modèles `ggml-base.bin` et `ggml-small.bin` (small, meilleur en français) |
| Demucs (htdemucs, CPU) | `python -P -m demucs --two-stems=vocals -n htdemucs -o <dossier> <wav>`, avec le dossier bin de FFmpeg en tête du PATH |
| Python | librosa, soundfile, opencv, scipy dans le site utilisateur : lancer avec `python -P`, jamais `-I` |
| treg 1.3.3 | `~/.local/bin/treg.exe` (un autre `treg` le précède dans le PATH), 1 $ de crédit, MCP `https://treg.to/mcp/` enregistré. Le token est dans la config de treg : ne pas le recopier. |

Pièges de whisper :
- Sur la musique ou le bruit, il invente des phrases (« Sous-titres réalisés par… Amara.org », phrases répétées).
- Il faut transcrire la voix avant de couper les pauses, puis recaler les mots sur la timeline coupée.

## Travail de cette session

- **Fiche de style mesurée** : `references/fiche_style.md`. Réglages dans `references/style_birdflight.json`, mesures brutes dans `references/mesures/`, scripts `scripts/mesure_*.py`.
- **Rendu vertical 1080×1920** : `scripts/rendu.py`. Il coupe les pauses de plus de 0,15 s, met les sous-titres en Consolas en bas au centre, ajoute les zooms, une musique générée à 83 BPM et un whoosh, et recadre sur l'interface du jeu avec un fond flouté. Le test se trouve dans `exports/test_birdflight.mp4` (23 s, vérifié).
- **Format à trancher** : la demande d'origine était un export 1080×1920 vertical, alors que la démo de `montage/` est en 16:9.

## Historique (22/12, terminé depuis) : correction du son

Citation : « Enlève les bruits de fond parasites, ne laisse que le son des oisillons, l'audioclip des bruits d'ambiance, garde le bruit du vent mais atténue son intensité, mais enlève les bavardages et bruits parasites non attribuables au jeu ou à la commande vocale "hi". »

J'ai lancé un agent `monteur` pour un brouillon v2 : cette correction du son, plus les 7 points IMPORTANT de `exports/revue_v1.md`. Je l'ai arrêté au bout de quelques minutes. Ce qu'il a laissé, **non relu** :
- `montage/timeline.json` (22:03), `montage/decoupage.md` et `scripts/monter.py` (22:06) modifiés ;
- `scripts/separer.py` créé : séparation Demucs avec un cache dans `exports/_travail/sep/` ;
- `exports/brouillon_v2.mp4`, produit par un rendu resté actif après l'arrêt de l'agent. Il vient d'un travail partiel : à vérifier ou à refaire, pas à prendre pour un v2 abouti.

Le plan 8 (ver classique, 0/3 → 1/3) a été filmé depuis.
