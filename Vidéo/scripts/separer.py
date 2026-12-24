"""Sépare voix humaines et son du jeu dans un extrait de rush (Demucs htdemucs, CPU), avec cache.

Usage seul : python -P scripts/separer.py      (prépare le cache de tous les plans « rush » de timeline.json)
Utilisé par monter.py via pistes(src, chemin_rush, de, a).

L'extrait couvre [de - 2, a + 2] arrondi à 10 s, pour que de petits changements de coupe réutilisent le cache.
Sorties dans exports/_travail/sep/<code>_<debut>_<fin>/ :
  orig.wav       son du rush, 44,1 kHz stéréo
  vocals.wav     voix humaines (paroles de l'équipe, « Hi »), avec un peu de fuite des piaillements aigus
  no_vocals.wav  orig - vocals (« minus ») : son du jeu ; la somme des deux redonne exactement le rush
Les rushs ne sont jamais modifiés.
"""
import json
import math
import os
import shutil
import subprocess
import sys
from pathlib import Path

RACINE = Path(__file__).resolve().parent.parent
CACHE = RACINE / "exports/_travail/sep"
SR = 44100


def ffmpeg_bin():
    trouve = shutil.which("ffmpeg")
    if trouve:
        return Path(trouve).parent
    winget = Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft/WinGet/Packages"
    return next(winget.glob("Gyan.FFmpeg*/*/bin"))


def fenetre(de, a):
    return max(0, math.floor((de - 2) / 10) * 10), math.ceil((a + 2) / 10) * 10


def pistes(code, rush, de, a):
    """Renvoie (dossier, début de l'extrait en secondes du rush). Lance Demucs si le cache manque."""
    # un extrait déjà séparé qui couvre le plan à 1 s près suffit
    for d in sorted(CACHE.glob(f"{code}_*_*")):
        u, w = map(int, d.name.split("_")[1:])
        if u <= de - 1 and w >= a + 1 and (d / "no_vocals.wav").exists() and (d / "vocals.wav").exists():
            return d, u
    d0, d1 = fenetre(de, a)
    dossier = CACHE / f"{code}_{d0}_{d1}"
    if (dossier / "no_vocals.wav").exists() and (dossier / "vocals.wav").exists():
        return dossier, d0
    dossier.mkdir(parents=True, exist_ok=True)
    binaire = ffmpeg_bin()
    env = dict(os.environ, PATH=str(binaire) + os.pathsep + os.environ.get("PATH", ""))
    orig = dossier / "orig.wav"
    subprocess.run([str(binaire / "ffmpeg"), "-v", "error", "-y", "-ss", str(d0), "-t", str(d1 - d0), "-i", str(rush),
                    "-vn", "-ac", "2", "-ar", str(SR), "-c:a", "pcm_f32le", str(orig)], check=True)
    print(f"  demucs {dossier.name} ...", flush=True)
    subprocess.run([sys.executable, "-P", "-m", "demucs", "--two-stems=vocals", "--other-method", "minus",
                    "-n", "htdemucs", "--float32", "--clip-mode", "none", "-d", "cpu",
                    "-o", str(dossier / "_demucs"), "--filename", "{stem}.{ext}", str(orig)],
                   check=True, env=env, capture_output=True)
    for stem, nom in (("vocals", "vocals"), ("minus_vocals", "no_vocals")):
        shutil.move(str(dossier / "_demucs/htdemucs" / f"{stem}.wav"), str(dossier / f"{nom}.wav"))
    shutil.rmtree(dossier / "_demucs", ignore_errors=True)
    return dossier, d0


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    tl = json.loads((RACINE / "montage/timeline.json").read_text(encoding="utf-8"))
    for p in tl["plans"]:
        if p["type"] == "rush":
            d, d0 = pistes(p["src"], RACINE / tl["rushs"][p["src"]], p["de"], p["a"])
            print(f"plan {p['id']:>2} : {d.name}")


if __name__ == "__main__":
    main()
