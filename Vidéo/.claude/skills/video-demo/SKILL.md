---
name: video-demo
description: Produit la vidéo de démo Bird Flight de 5 minutes en enchaînant l'agent monteur et l'agent video-reviewer jusqu'à validation. À utiliser quand on demande de monter, refaire, corriger ou finaliser la vidéo de démo.
---

# Vidéo de démo Bird Flight

Tu orchestres deux agents : `monteur` fabrique, `video-reviewer` contrôle. Ne monte pas et ne valide pas toi-même.

1. **Préparer.** Lis `montage/decoupage.md`. Compare `rushs/` au tableau des rushs. Pour un nouveau fichier, demande
   au monteur de le regarder et de l'intégrer, en priorité pour un plan `manquant`.
2. **Monter.** Lance `monteur` avec la demande reçue et le numéro de version. Il rend un brouillon.
3. **Relire.** Lance un nouveau `video-reviewer` avec le chemin du brouillon seulement. Ne lui transmets pas
   l'avis du monteur, pour garder un regard neuf.
4. **Corriger.** Enregistre le rapport dans `exports/revue_vN.md` et transmets-le en entier au monteur.
   Recommence à l'étape 2, trois tours au plus.
5. **S'arrêter** avant trois tours si le seul blocage restant est un plan à tourner : montre le brouillon et rappelle
   la section « Plan 8 : à tourner ».
6. **Finaliser.** Après un verdict VALIDÉ, montre le brouillon à l'équipe avec la liste « À écouter ». Quand elle
   donne son accord, demande au monteur le rendu final, puis une dernière relecture de `exports/demo_finale.mp4`.

Ne publie et n'envoie la vidéo nulle part. À la fin, donne le lien du fichier, sa durée, le verdict et ce qui reste
à écouter ou à tourner.
