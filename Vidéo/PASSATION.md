# Passation — session VS Code fermée le 22/12/2026

Ce fichier résume ce que l'autre session a fait et ce qui reste en cours.

## Avant de refaire le montage : remettre les rushs

**Il faut les rushs dans le dossier `rushs/`, sous leur nom exact.** Ils ne sont pas sur GitHub (trop lourds, et certains
contiennent des conversations) : les demander à l'équipe. Sans eux, `scripts/monter.py` ne peut pas refaire la vidéo.

| Fichier dans `rushs/` | Taille | Sert à |
|---|---|---|
| `2026-12-17 12-03-08.mkv` (A) | 926 Mo | démo |
| `2026-12-17 13-14-42.mkv` (E) | 296 Mo | démo |
| `simulation_2026-12-23_partie_continue.mkv` (C) | 477 Mo | démo, et son de fond de l'introduction |
| `2026-12-08 15-04-22.mkv` | 493 Mo | seulement pour redessiner l'introduction (`scripts/intro_v2.py`). |

Les autres rushs ne sont pas utilisés par la version finale. `2026-12-17 12-59-34.mkv` (D) est déclaré dans
`montage/timeline.json`, mais aucun plan ne s'en sert.

Sur GitHub (branche `video-demo`, dossier `Vidéo/`), `rushs/` est vide exprès. Le reste y est, sauf :
- `exports/_travail/sep/` et `exports/_travail/voix/` : sons intermédiaires, recalculés pendant le montage (Demucs nécessaire) ;
- les essais et les anciennes versions (découpages, timelines, journaux) ;
- `exports/_travail/intro/toucan_intro.mp4` (535 Mo) et `intro_annotee.mp4` (358 Mo) : au-dessus des 100 Mo de GitHub.
  Le premier est nécessaire pour redessiner la fin de l'introduction : le demander à l'équipe ;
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
