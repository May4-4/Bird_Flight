"""Resserre narration/voix_may_vol.mp3 pour l'introduction. L'original n'est jamais modifié.

Usage : python -P scripts/voix_intro.py    (écrit exports/_travail/voix_intro.wav et voix_intro.json)
Chaque passage gardé est coupé au point le plus calme près de l'horaire donné ; les pauses internes sont ramenées à PAUSE.
"""
import json
import subprocess
from pathlib import Path

import numpy as np

from monter import trouver_ffmpeg

RACINE = Path(__file__).resolve().parent.parent
SR, PAUSE, DEBIT = 48000, .24, 1.05                        # débit : 5 % plus vite, hauteur de voix inchangée
# (début, fin, silence après, texte) : horaires dans l'enregistrement d'origine
GARDE = [
    (7.45, 17.9, .45, "Envol soudain… chaque oiseau a sa manière de voler."),
    (25.5, 33.2, .30, "Ils compensent leur poids grâce à une force que l'air exerce vers le haut sur leurs ailes."),
    (36.5, 39.7, .80, "Cette force s'appelle en effet la portance."),
    (41.4, 54.55, .45, "Quand l'aile s'abaisse… comme on ramerait avec des rames dans un bateau."),
    (73.75, 88.9, .80, "Donc quand elle remonte… qui entretient le mouvement."),
    (90.6, 111.0, .80, "Tout son corps sert ce geste. Pour un oiseau, on a une structure squelettique particulière… l'effort de battement."),
    (111.4, 135.95, .45, "Donner des ailes… l'illusion qu'on imite l'oiseau."),
    (136.3, 161.1, .70, "Nos bras se fatiguent… les quatre forces… et bien sûr le poids."),
    (161.8, 168.91, .80, "Dans l'un de nos premiers essais… presque aussitôt."),
    (175.95, 204.65, .60, "Et donc nous avons gardé les deux rôles de l'aile… ce mouvement de vol."),
    (204.75, 214.7, .45, "Abaisser les deux bras… plus ou moins important."),
    (221.9, 235.75, .45, "La gravité est allégée… comme pour un oiseau planeur."),
    (235.8, 242.85, .60, "Une main plus haute que l'autre… la cinétose."),
    (242.9, 250.1, 0, "Donc le geste reste humain… dans notre esprit."),
]


def energie(x, n=480):
    k = len(x) // n
    return 10 * np.log10((x[:k * n].reshape(k, n) ** 2).mean(1) + 1e-12)     # une valeur par 10 ms


def main():
    ff = trouver_ffmpeg()
    x = np.frombuffer(subprocess.run([ff, "-v", "error", "-i", str(RACINE / "narration/voix_may_vol.mp3"), "-ac", "1", "-ar", str(SR),
                                      "-f", "f32le", "-"], capture_output=True, check=True).stdout, np.float32).copy()
    e = np.convolve(energie(x), np.ones(5) / 5, "same")

    def calme(t, marge=.22):
        a, b = int((t - marge) * 100), int((t + marge) * 100)
        return a + int(np.argmin(e[a:b]))
    sortie, plan, pos = [], [], 0.
    for a, b, apres, texte in GARDE:
        i, j = calme(a), calme(b, .06 if b == 168.91 else .22)     # 168.91 : silence très court
        muet = e[i:j] < -42
        garde, n = np.ones(j - i, bool), 0
        for k in range(j - i + 1):                         # raccourcit chaque pause, en gardant ses deux bords
            if k < j - i and muet[k]:
                n += 1
                continue
            bord = k - n == 0 or k == j - i
            cible = 8 if bord else int(PAUSE * 100)
            if n > cible:
                if k - n == 0:
                    garde[:k - cible] = False
                elif k == j - i:
                    garde[k - n + cible:] = False
                else:
                    garde[k - n + cible // 2:k - cible // 2] = False
            n = 0
        blocs, k = [], 0
        while k < j - i:
            if not garde[k]:
                k += 1
                continue
            m = k
            while m < j - i and garde[m]:
                m += 1
            s = x[(i + k) * 480:(i + m) * 480].copy()
            f = min(480, len(s) // 2)                      # fondu de 10 ms à chaque raccord
            s[:f] *= np.linspace(0, 1, f)
            s[-f:] *= np.linspace(1, 0, f)
            blocs.append(s)
            k = m
        s = np.concatenate(blocs)
        plan.append({"t": round(pos / DEBIT, 2), "d": round(len(s) / SR / DEBIT, 2), "de": i / 100, "a": j / 100,
                     "niveaux_coupe": [round(float(e[i]), 1), round(float(e[j]), 1)], "txt": texte})
        sortie += [s, np.zeros(int(apres * SR), np.float32)]
        pos += len(s) / SR + apres
    brut = RACINE / "exports/_travail/voix_intro.wav"
    subprocess.run([ff, "-v", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "-", "-af", f"atempo={DEBIT},loudnorm=I=-17:TP=-2:LRA=7",
                    "-ar", str(SR), str(brut)], input=np.concatenate(sortie).astype(np.float32).tobytes(), check=True)
    (RACINE / "exports/_travail/voix_intro.json").write_text(json.dumps(plan, ensure_ascii=False, indent=1), encoding="utf8")
    for p in plan:
        print(p["t"], p["d"], p["niveaux_coupe"], p["txt"])
    print("durée", round(pos / DEBIT, 2))


if __name__ == "__main__":
    main()
