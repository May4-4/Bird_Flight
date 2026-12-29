"""Voix de la nouvelle introduction : fichier entier + parties 3 et 8 réenregistrées.

Montage volontairement léger : cinq morceaux, coupés dans les silences, un gain fixe par morceau.
Aucune pause n'est raccourcie à l'intérieur d'un morceau ; le film suit la voix.
"""
import subprocess
from pathlib import Path

import numpy as np

from monter import trouver_ffmpeg

RACINE = Path(__file__).resolve().parent.parent
SR = 48000
# fichier, début, fin (s), tous dans un silence
MORCEAUX = [("intro_parties_1_a_10.m4a", 1.20, 38.30), ("intro_partie_3.m4a", 3.55, 21.20),
            ("intro_parties_1_a_10.m4a", 54.60, 112.60), ("intro_partie_8.m4a", 2.45, 23.75), ("intro_parties_1_a_10.m4a", 131.62, 141.70)]
NIVEAU = -20.0                                             # niveau moyen de la parole, dB


def lire(f):
    r = subprocess.run([trouver_ffmpeg(), "-v", "error", "-i", str(RACINE / "narration/enregistrements" / f), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                       capture_output=True, check=True)
    return np.frombuffer(r.stdout, np.float32).astype(float)


def main():
    sons = {f: lire(f) for f, _, _ in MORCEAUX}
    sortie, pos = [], 0.
    for f, a, b in MORCEAUX:
        s = sons[f][int(a * SR):int(b * SR)].copy()
        e = (s[:len(s) // 960 * 960].reshape(-1, 960) ** 2).mean(1)
        parle = e > np.percentile(e, 95) / 200
        g = 10 ** (NIVEAU / 20) / np.sqrt(e[parle].mean())
        n = int(.03 * SR)
        s[:n] *= np.linspace(0, 1, n)
        s[-n:] *= np.linspace(1, 0, n)
        print(f"{pos:7.2f} s  {f}  gain {20 * np.log10(g):+.1f} dB  bords {20 * np.log10(np.abs(s[n:2 * n]).max() + 1e-9):.0f} / {20 * np.log10(np.abs(s[-2 * n:-n]).max() + 1e-9):.0f} dB")
        sortie.append(s * g)
        pos += len(s) / SR
    x = np.concatenate(sortie)
    but = RACINE / "exports/_travail/voix_intro_v2.wav"
    subprocess.run([trouver_ffmpeg(), "-v", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "-",
                    "-af", "highpass=f=70,alimiter=limit=0.8:attack=3:release=60:level=false", "-c:a", "pcm_s16le", str(but)],
                   input=x.astype(np.float32).tobytes(), check=True)
    print(f"durée {pos:.2f} s -> {but.name}")


if __name__ == "__main__":
    main()
