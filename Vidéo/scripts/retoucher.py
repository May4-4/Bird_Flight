"""Retouche du score du plan 22 : « 1/3 » et « 2/3 » deviennent « 0/3 » et « 0/3 » (demande de l'utilisatrice).

Usage : python -P scripts/retoucher.py
Écrit exports/_travail/plan22/score.mkv : seulement la petite zone des deux chiffres, sans perte, image par image.
monter.py la repose sur le rush avant le cadrage et les fondus (champ « retouche » du plan). Le rush n'est jamais modifié.

Le compteur est fixe à l'écran. Les zéros sont ceux du jeu, pris dans le même rush à la même place : E 409,6 pour la
première ligne (fond noir), E 283 pour la seconde (fond uni). On en tire la transparence de chaque chiffre, on efface
l'ancien en reconstruisant le décor autour, puis on pose le zéro. Hors des chiffres, les pixels restent identiques.
"""
import json
import subprocess
import sys
from pathlib import Path

import cv2
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from separer import RACINE, ffmpeg_bin  # noqa: E402

FF = str(ffmpeg_bin() / "ffmpeg")
X, Y, L, H = 650, 926, 76, 62  # zone du rush, coordonnées paires
SORTIE = RACINE / "exports/_travail/plan22/score.mkv"
LIGNES = ((slice(4, 30), slice(2, 28)), (slice(28, 56), slice(44, 69)))  # chiffre de chaque ligne, dans la zone


def lire(rush, t, d):
    """Images de la zone en YUV 4:2:0 : liste de (Y, U, V)."""
    brut = subprocess.run([FF, "-v", "error", "-ss", str(t), "-t", str(d), "-i", str(rush), "-vf",
                           f"crop={L}:{H}:{X}:{Y}", "-f", "rawvideo", "-pix_fmt", "yuv420p", "-"],
                          check=True, capture_output=True).stdout
    n = L * H * 3 // 2
    im = np.frombuffer(brut, np.uint8).reshape(-1, n)
    a, b = L * H, L * H + L * H // 4
    return im[:, :a].reshape(-1, H, L), im[:, a:b].reshape(-1, H // 2, L // 2), im[:, b:].reshape(-1, H // 2, L // 2)


def alpha(rush, t, d, zone):
    """Transparence du chiffre de la zone, sur fond uni, moyennée dans le temps."""
    y = lire(rush, t, d)[0][:, zone[0], zone[1]].astype(float)
    fond = np.percentile(y, 25, axis=(1, 2), keepdims=True)
    blanc = np.percentile(y, 99, axis=(1, 2), keepdims=True)
    a = ((y - fond) / (blanc - fond)).mean(0).clip(0, 1)
    a[a < 0.04] = 0
    plein = np.zeros((H, L))
    plein[zone] = a
    return plein


def demi(a):
    return a.reshape(H // 2, 2, L // 2, 2).mean((1, 3))


def main():
    tl = json.loads((RACINE / "montage/timeline.json").read_text(encoding="utf-8"))
    p = next(q for q in tl["plans"] if q["id"] == 22)
    rush = RACINE / tl["rushs"]["E"]
    neuf = np.maximum(alpha(rush, 409.6, 0.3, LIGNES[0]), alpha(rush, 283.2, 3, LIGNES[1]))
    vieux = np.maximum(alpha(rush, 408.6, 0.6, LIGNES[0]), alpha(rush, 408.6, 0.6, LIGNES[1]))
    # tout le texte voisin (barres, « 3 », deux-points), pour ne pas étaler son blanc dans le fond reconstruit
    texte = alpha(rush, 409.6, 0.3, (slice(0, H), slice(0, L)))
    autres = texte.copy()
    for z in LIGNES:
        autres[z] = 0
    SORTIE.parent.mkdir(parents=True, exist_ok=True)
    # imencode : cv2.imwrite n'accepte pas l'accent du chemin
    grand = cv2.resize((np.hstack([vieux, neuf]) * 255).astype(np.uint8), None, fx=8, fy=8, interpolation=0)
    cv2.imencode(".png", grand)[1].tofile(SORTIE.with_name("alphas.png"))
    ys, us, vs = lire(rush, p["de"], p["a"] - p["de"] + 0.8)  # 0,8 s de plus pour le fondu suivant
    rond = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3, 3))
    masque = cv2.dilate((np.maximum(vieux, autres) > 0.03).astype(np.uint8), rond)
    masque2 = cv2.dilate((demi(np.maximum(vieux, autres)) > 0.02).astype(np.uint8), rond)
    # zone repeinte : l'ancien chiffre et le nouveau, bord adouci ; ailleurs, l'image d'origine
    zone = cv2.dilate((np.maximum(vieux, neuf) > 0.03).astype(np.uint8), rond).astype(float)
    zone = np.maximum(zone, cv2.GaussianBlur(zone, (0, 0), 0.7))
    final = np.maximum(neuf, autres)
    ecrire = subprocess.Popen([FF, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "yuv420p", "-s", f"{L}x{H}", "-r", "30",
                               "-i", "-", "-vf", "setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
                               "-c:v", "ffv1", "-g", "1",
                               str(SORTIE)], stdin=subprocess.PIPE)
    zone2, final2 = demi(zone), demi(final)
    for y, u, v in zip(ys, us, vs):
        plans = []
        for c, m, z, t, blanc in ((y, masque, zone, final, np.percentile(y, 99.5)),
                                  (u, masque2, zone2, final2, 128), (v, masque2, zone2, final2, 128)):
            fond = cv2.inpaint(c, m, 3, cv2.INPAINT_TELEA)
            plans.append(c * (1 - z) + (fond * (1 - t) + blanc * t) * z)
        for q in plans:
            ecrire.stdin.write(np.rint(q).clip(0, 255).astype(np.uint8).tobytes())
    ecrire.stdin.close()
    if ecrire.wait():
        raise SystemExit("écriture impossible")
    print("écrit :", SORTIE, len(ys), "images")


if __name__ == "__main__":
    main()
