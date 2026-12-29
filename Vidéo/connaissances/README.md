# Base de connaissances de la vidéo Bird Flight

- `faits.json` : un fait par fiche, avec sa source, son horaire, ses limites et son statut.
- `tracabilite.json` : chaque phrase de `narration/script_voix_off.md`, ses faits, un avis et, s'il le faut, une proposition.
- `direction_artistique.md` : comment montrer chaque partie du texte, pour le `monteur`.
- Contrôle : `python -X utf8 -P scripts/sources.py`, depuis le dossier `Vidéo`.

## Sources parcourues

| Source | Parcouru | Reste |
|---|---|---|
| CERIMES, [Le Vol des oiseaux](https://www.canal-u.tv/chaines/cerimes/animaux/le-vol-des-oiseaux) (1974) | Commentaire entier, transcrit automatiquement, horaires à ±2 s | Images non vérifiées plan par plan |
| CURIO, [vidéo sur le vol](https://www.youtube.com/watch?v=aGf_JK1-EKA) | Sous-titres entiers | Les autres vidéos de la chaîne : aucune trouvée |
| JEU, `XRBirdControllerV2.cs` et scène `ground` | Contrôleur, réglages, version du 8 décembre | Aucun essai en jeu |
| PUBLICATION, code ajouté pour les articles et dictionnaires | Résumés de recherche seulement | Lire les articles |

## Points contestés

- **Os remplis d'air** : CURIO (0:17 – 0:46) généralise. Une partie des os seulement, selon l'espèce ; très peu chez des plongeurs.
- **Squelette plus léger** : à ne pas affirmer. À masse égale, celui de petits oiseaux pèse autant que celui de rongeurs (Dumont, 2010).
- **Air plus rapide « parce que le chemin est plus long »** (CURIO, 4:01) : faux, rejeté. Le CERIMES (3:59 – 4:20) s'en tient à la différence de pression, plus solide.
- **Aile qui remonte** : le CERIMES (9:50) dit qu'elle ne propulse pas. Vrai en vol de croisière, pas pour tous les oiseaux ni à basse vitesse.
- **Ailes seules à porter** : la queue et le corps y contribuent (CERIMES, 15:41, pour la queue).
- **« Ramage »** : c'est le chant des oiseaux. Pour le mouvement, on dit « vol ramé ».

## Le jeu, le 8 décembre et aujourd'hui

| Réglage | 8 décembre (`TestVol2`) | Aujourd'hui (`ground`, mode Classique) |
|---|---|---|
| Poussée vers le haut / vers l'avant | 20 / 20 m/s² | 30 / 10 m/s² |
| Gravité | 6 m/s² | 3 m/s² |
| Un battement maximal, calculé d'après le code | monte de 0,5 m, reperdu en moins de 1 s | monte de 5 m, reperdus en près de 4 s |
| Bras écartés | avance à 6 m/s, descente à 0,8 m/s | identique |

## Reste à voir

- Chaîne CURIO : la page de consentement de YouTube est bloquée. Une liste de titres et de liens permettrait de continuer.
- Publications : lire les articles cités, connus ici par des résumés.
