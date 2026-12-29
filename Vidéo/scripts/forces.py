"""Schémas posés sur le toucan filmé dans Unity : flèches, repère, équations en symboles, courbe, silhouette humaine.

Usage : python -P scripts/forces.py intro            (écrit exports/_travail/intro/intro_annotee.mp4)
        python -P scripts/forces.py intro 12 45.5    (images de contrôle à ces secondes)
        python -P scripts/forces.py essai            (écrit exports/_travail/intro_essai/essai_annote.mp4)
        python -P scripts/forces.py essai 0.8 6.5    (images de contrôle à ces secondes)
Les positions à l'écran et les vitesses viennent du CSV exporté par scripts/unity/FilmeurToucan.cs.
Couleurs constantes : vx et propulsion en bleu, vy et portance en vert, poids en rouge.
"""
import csv
import math
import subprocess
import sys
from functools import lru_cache
from multiprocessing import Pool
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

import polices
from monter import trouver_ffmpeg

RACINE = Path(__file__).resolve().parent.parent
L, H, FPS = 1920, 1080, 30
BLEU, VERT, ROUGE, BLANC = (255, 190, 70), (110, 235, 120), (90, 90, 255), (255, 255, 255)  # BVR
GRAS, ITAL = polices.trouver("segoeuib.ttf"), polices.trouver("cambriaz.ttf")


def u(t, a, d=.4):
    x = min(max((t - a) / d, 0), 1)
    return x * x * (3 - 2 * x)


def entre(t, a, b, d=.4):
    return u(t, a, d) * (1 - u(t, b - d, d))


@lru_cache(None)
def mot(texte, corps, couleur, police, fond):
    f = ImageFont.truetype(police, corps)
    x0, y0, x1, y1 = f.getbbox(texte)
    m = 18 if fond else 6
    im = Image.new("RGBA", (x1 - x0 + 2 * m, y1 - y0 + 2 * m), (30, 30, 30, 190) if fond else (0, 0, 0, 0))
    ImageDraw.Draw(im).text((m - x0, m - y0), texte, font=f, fill=couleur[::-1] + (255,),
                            stroke_width=0 if fond else 4, stroke_fill=(20, 20, 20, 255))
    return np.array(im)[..., [2, 1, 0, 3]]


def ecrire(im, texte, x, y, p=1., corps=46, couleur=BLANC, police=GRAS, fond=False, centre=True):
    """Pose un texte ; (x, y) est son centre, ou son coin haut gauche. Il reste toujours dans l'image."""
    if p <= .01:
        return
    a = mot(texte, corps, couleur, police, fond)
    h, l = a.shape[:2]
    x, y = (int(x - l / 2), int(y - h / 2)) if centre else (int(x), int(y))
    x, y = min(max(x, 20), L - l - 20), min(max(y, 20), H - h - 20)
    k = a[..., 3:] / 255. * p
    im[y:y + h, x:x + l] = im[y:y + h, x:x + l] * (1 - k) + a[..., :3] * k


def calque(im, p, dessin):
    """Dessine sur une copie, puis fond avec l'opacité p."""
    if p <= .01:
        return
    if p >= .99:
        dessin(im)
        return
    c = im.copy()
    dessin(c)
    cv2.addWeighted(c, p, im, 1 - p, 0, im)


def fleche(im, o, v, couleur, p=1., e=13):
    n = math.hypot(*v)
    if n < 14:
        return
    o, v = np.array(o, float), np.array(v, float)
    d, q = v / n, np.array([-v[1], v[0]]) / n
    t = min(44, n * .55)

    def trait(c):
        for coul, g in (((25, 25, 25), 7), (couleur, 0)):
            cv2.line(c, tuple(map(int, o)), tuple(map(int, o + d * (n - t * .8))), coul, e + g, cv2.LINE_AA)
            pts = np.array([o + d * (n + g), o + d * (n - t - g / 2) + q * (t * .55 + g), o + d * (n - t - g / 2) - q * (t * .55 + g)])
            cv2.fillPoly(c, [pts.astype(int)], coul, cv2.LINE_AA)
    calque(im, p, trait)


def lire(chemin):
    lignes = list(csv.DictReader(open(chemin, encoding="utf8"), delimiter=";"))
    return [{k: (v if k == "phase" else float(v)) for k, v in l.items()} for l in lignes]


def lisse(x, s):
    n = int(3 * s)
    k = np.exp(-.5 * (np.arange(-n, n + 1) / s) ** 2)
    return np.convolve(np.pad(x, n, mode="edge"), k / k.sum(), "valid")


def humain(im, d, p, manettes_visibles=True):
    """Silhouette allongée dans le vol : bras sur les ailes, une manette dans chaque main."""
    c, t = np.array([d["corps_px"], d["corps_py"]]), np.array([d["tete_px"], d["tete_py"]])
    ax = (t - c) / np.linalg.norm(t - c)
    pied = c - ax * 330
    ep = c + ax * 75

    def bras(k, m):
        main = np.array([d[m + "_px"], d[m + "_py"]])
        coude = ep + (main - ep) * .5 + (0, -26)
        for coul, g in (((25, 25, 25), 12), ((245, 240, 230), 0)):
            cv2.polylines(k, [np.array([ep, coude, main]).astype(int)], False, coul, 34 + g, cv2.LINE_AA)

    def trace(k):
        bras(k, "aileD")                                   # bras éloigné, derrière le corps
        for coul, g in (((25, 25, 25), 12), ((225, 215, 200), 0)):
            for q in (-20, 20):
                cv2.line(k, tuple(map(int, c - ax * 40)), tuple(map(int, pied + (0, q))), coul, 34 + g, cv2.LINE_AA)
            cv2.line(k, tuple(map(int, c - ax * 40)), tuple(map(int, ep)), coul, 84 + g, cv2.LINE_AA)
            cv2.line(k, tuple(map(int, ep)), tuple(map(int, ep + ax * 90)), coul, 30 + g, cv2.LINE_AA)
            cv2.circle(k, tuple(map(int, ep + ax * 112)), 46 + g // 2, coul, -1, cv2.LINE_AA)
        bras(k, "aileG")                                   # bras proche, devant
    calque(im, p * .92, trace)
    for m in ("aileG", "aileD") if manettes_visibles else ():
        main = (int(d[m + "_px"]), int(d[m + "_py"]))
        calque(im, p, lambda k: (cv2.circle(k, main, 27, (25, 25, 25), -1, cv2.LINE_AA),
                                 cv2.circle(k, main, 21, (60, 200, 255), -1, cv2.LINE_AA)))


def courbe(im, D, i, i0, p):
    """Altitude en fonction du temps, tracée au fur et à mesure."""
    x0, y0, l, h = 1400, 640, 460, 340
    calque(im, p * .78, lambda k: cv2.rectangle(k, (x0 - 30, y0 - 30), (x0 + l + 20, y0 + h + 30), (30, 30, 30), -1))
    calque(im, p, lambda k: (cv2.arrowedLine(k, (x0, y0 + h), (x0 + l, y0 + h), BLANC, 4, cv2.LINE_AA, 0, .04),
                             cv2.arrowedLine(k, (x0, y0 + h), (x0, y0), BLANC, 4, cv2.LINE_AA, 0, .05)))
    y = np.array([d["dist_y"] for d in D[i0:]])
    y = (y - y.min()) / np.ptp(y)
    pts = np.stack([x0 + 6 + np.arange(len(y)) / len(y) * (l - 60), y0 + h - 40 - y * (h - 90)], 1)
    n = max(i - i0 + 1, 2)
    calque(im, p, lambda k: cv2.polylines(k, [pts[:n].astype(int)], False, VERT, 8, cv2.LINE_AA))
    calque(im, p, lambda k: cv2.circle(k, tuple(map(int, pts[n - 1])), 13, BLANC, -1, cv2.LINE_AA))
    ecrire(im, "altitude", x0 + 90, y0 - 2, p, 32)
    ecrire(im, "temps", x0 + l - 60, y0 + h - 26, p, 32)


def essai(D):
    abaisse = lisse(-np.gradient([d["aileG_dy"] for d in D], 1 / FPS), 2.5)
    lent = np.array([d["ralenti"] for d in D])
    actif = lisse(np.clip(abaisse / (2.2 * np.maximum(lent, .05)), 0, 1), 3)      # 1 : l'aile s'abaisse

    def poser(im, i):
        t, d = i / FPS, D[i]
        c = np.array([d["corps_px"], d["corps_py"]])
        ex, ey = np.array([d["axeX_px"], d["axeX_py"]]) - c, np.array([d["axeY_px"], d["axeY_py"]]) - c
        ex, ey = ex / np.linalg.norm(ex), ey / np.linalg.norm(ey)
        # 1. Oiseau : l'aile abaissée porte et propulse
        p = entre(t, .3, 4.6)
        a = actif[i]
        porte, pousse = 110 + 190 * a, 260 * a
        fleche(im, c, ey * porte, VERT, p)
        o = np.array([d["tete_px"], d["tete_py"]]) + ex * 40
        fleche(im, o, ex * pousse, BLEU, p)
        ecrire(im, "portance", *(c + ey * (porte + 45)), p, couleur=VERT)
        ecrire(im, "propulsion", *(o + ex * (pousse / 2 + 60) + (0, 62)), p * u(a, .25, .3), couleur=BLEU)
        ecrire(im, "L'aile s'abaisse : elle porte et propulse", L / 2, 990, p * u(a, .35, .25), fond=True)
        ecrire(im, "Elle remonte : elle porte moins et ne propulse plus", L / 2, 990, p * (1 - u(a, .05, .2)), fond=True)
        # 2. Un humain à la place de l'oiseau
        humain(im, d, entre(t, 5.2, 7.9))
        # 3. Jeu : composantes de la vitesse
        p = u(t, 8.1)
        k = 44
        fleche(im, c, ex * d["vx"] * k, BLEU, p)
        fleche(im, c, ey * d["vy"] * k, VERT, p)
        ecrire(im, "vx", *(c + ex * (d["vx"] * k + 48)), p, 58, BLEU, ITAL)
        ecrire(im, "vy", *(c + ey * (d["vy"] * k + (48 if d["vy"] >= 0 else -48))), p * u(abs(d["vy"]), .4, .5), 58, VERT, ITAL)
        q = max(entre(t, 8.2, 10.1, .3), entre(t, 11.5, 12.9, .3))
        ecrire(im, "Battement :  Δvx = a·F     Δvy = b·F     b > a", 90, 70, q, 50, BLANC, ITAL, True, False)
        q = max(entre(t, 10.0, 11.6, .3), u(t, 12.8, .3))
        ecrire(im, "Entre deux battements :  dvy/dt = −g     dvx/dt = −k·vx", 90, 70, q, 50, BLANC, ITAL, True, False)
        courbe(im, D, i, int(8.3 * FPS), u(t, 8.3))
    return poser


# ---------------------------------------------------------------- introduction complète (171 s)
# Horaires : mots de exports/_travail/voix_intro.wav

def altitude_simulee(ancien, duree=4.5):
    """Hauteur après un battement complet (F = 1). ancien : contrôleur du 8 décembre ; sinon le contrôleur actuel."""
    y, vy, h, dt = 0., 0., [], .005
    for k in range(int(duree / dt)):
        t = k * dt
        if ancien:                                         # Δvy = 3F², puis g = 6
            vy = 3. if k == 0 else max(vy - 6 * dt, -8)
        else:                                              # 30 m/s² pendant 0,3 s, vy ≤ 5, g = 3
            vy = min(vy + 30 * dt, 5) if t < .3 else vy
            vy -= 3 * dt
        y += vy * dt
        h.append(y)
    return np.array(h)


def panneau(im, x, y, l, h, p):
    calque(im, p * .82, lambda k: cv2.rectangle(k, (x, y), (x + l, y + h), (30, 30, 30), -1))


def axes(im, x, y, l, h, p, nx="temps", ny="altitude"):
    calque(im, p, lambda k: (cv2.arrowedLine(k, (x, y + h), (x + l, y + h), BLANC, 4, cv2.LINE_AA, 0, .03),
                             cv2.arrowedLine(k, (x, y + h), (x, y), BLANC, 4, cv2.LINE_AA, 0, .05)))
    ecrire(im, ny, x + 95, y - 4, p, 34)
    ecrire(im, nx, x + l - 50, y + h - 28, p, 34)


def ligne(im, pts, couleur, p, e=8, tirets=False):
    pts = np.asarray(pts).astype(int)
    if len(pts) < 2:
        return

    def trait(k):
        if tirets:
            for a in range(0, len(pts) - 6, 14):
                cv2.polylines(k, [pts[a:a + 8]], False, couleur, e, cv2.LINE_AA)
        else:
            cv2.polylines(k, [pts], False, couleur, e, cv2.LINE_AA)
    calque(im, p, trait)


def repere(d):
    v = lambda n: np.array([d[n + "_px"], d[n + "_py"]])
    c = v("corps")
    ex, ey = v("axeX") - c, v("axeY") - c
    return c, v("tete"), v("aileG"), v("aileD"), ex / (np.linalg.norm(ex) + 1e-6), ey / (np.linalg.norm(ey) + 1e-6)


def legende(im, texte, t, a, b):
    ecrire(im, texte, L / 2, 990, entre(t, a, b), 48, fond=True)


def corps(im, d, t):
    """Os creux, réserves d'air et muscles, posés sur l'oiseau. Schéma, pas une radiographie."""
    c, te, g, dr, _, _ = repere(d)
    ax = (te - c) / np.linalg.norm(te - c)
    n = np.array([-ax[1], ax[0]]) * (1 if ax[0] > 0 else -1)          # vers le ventre
    lt = np.linalg.norm(te - c)
    ep = c + ax * lt * .35
    # os
    p = entre(t, 48.9, 60.2)
    fort = 1 - .6 * u(t, 51.9)
    segments = [(c - ax * lt * .75, te), (ep, ep + (g - ep) * .42 + (0, -12)), (ep + (g - ep) * .42 + (0, -12), ep + (g - ep) * .8),
                (ep, ep + (dr - ep) * .42 + (0, -12)), (ep + (dr - ep) * .42 + (0, -12), ep + (dr - ep) * .8)]

    def os(k):
        for coul, e in (((25, 25, 25), 24), ((225, 240, 250), 18), ((110, 85, 60), 7)):          # tube clair, creux au milieu
            for a, b in segments:
                cv2.line(k, tuple(map(int, a)), tuple(map(int, b)), coul, e, cv2.LINE_AA)
    calque(im, p * fort, os)
    ecrire(im, "os creux, remplis d'air", *(ep + (g - ep) * .5 + (-120, -170)), entre(t, 49.2, 52.2), 46, (225, 240, 250), fond=True)
    # réserves d'air : elles se vident dans les poumons à l'expiration
    p = entre(t, 51.8, 60.2) * (1 - .6 * u(t, 55.9))
    cycle = .5 + .5 * math.cos((t - 53.6) * 2 * math.pi / 3.2)
    poumon = c + ax * lt * .3 - n * 4
    sacs = [c - ax * lt * .38 + n * 12, c + ax * lt * .72 + n * 6]
    angle = math.degrees(math.atan2(ax[1], ax[0]))

    def air(k):
        for q in sacs:
            r = .75 + .25 * cycle
            cv2.ellipse(k, tuple(map(int, q)), (int(lt * .24 * r), int(lt * .15 * r)), angle, 0, 360, (250, 215, 140), -1, cv2.LINE_AA)
        r = 1.1 - .2 * cycle
        cv2.ellipse(k, tuple(map(int, poumon)), (int(lt * .15 * r), int(lt * .1 * r)), angle, 0, 360, (190, 170, 255), -1, cv2.LINE_AA)
    calque(im, p * .8, air)
    for q in sacs:
        for j in range(3):
            f = ((t * .8 + j / 3) % 1)
            z = q + (poumon - q) * f
            calque(im, p * entre(t, 53.6, 60, .5) * math.sin(math.pi * f), lambda k: cv2.circle(k, tuple(map(int, z)), 7, BLANC, -1, cv2.LINE_AA))
    ecrire(im, "réserves d'air", *(sacs[0] + (-60, 165)), entre(t, 52.0, 56.0), 46, (250, 215, 140), fond=True)
    ecrire(im, "poumons", *(poumon + (110, 165)), entre(t, 53.2, 56.0), 46, (200, 185, 255), fond=True)
    # muscles du battement
    p = entre(t, 55.9, 60.2)
    b = 1 + .1 * math.sin(t * 5)
    m = c + ax * lt * .32 + n * lt * .13
    calque(im, p * .85, lambda k: cv2.ellipse(k, tuple(map(int, m)), (int(lt * .36 * b), int(lt * .13 * b)), angle, 0, 360, (85, 85, 235), -1, cv2.LINE_AA))
    ecrire(im, "muscles pectoraux", *(m + (30, 170)), p, 46, (140, 140, 255), fond=True)


def manettes(im, d, p):
    for m in ("aileG", "aileD"):
        q = (int(d[m + "_px"]), int(d[m + "_py"]))
        calque(im, p, lambda k: (cv2.circle(k, q, 27, (25, 25, 25), -1, cv2.LINE_AA), cv2.circle(k, q, 21, (60, 200, 255), -1, cv2.LINE_AA)))


# Rush du 8 décembre, 5:45 à 5:56 : dénivelé lu sur la mini-carte, en mètres sous le nid
RUSH_T = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]
RUSH_Y = [-141, -140, -138, -135, -132, -132, -134, -134, -134, -133, -135, -139]
RUSH_A, RUSH_B = 102.6, 110.0


@lru_cache(1)
def rush():
    """Les 11 secondes autorisées, recadrées sur l'image du jeu, sans son, en mémoire seulement."""
    f = RACINE / "rushs/2026-12-08 15-04-22.mkv"
    n = int((RUSH_B - RUSH_A) * FPS)
    b = subprocess.run([trouver_ffmpeg(), "-v", "error", "-ss", "345", "-t", "11", "-i", str(f), "-an", "-vf",
                        f"crop=538:562:870:125,setpts=PTS*{(RUSH_B - RUSH_A) / 11},fps={FPS},scale=720:752", "-f", "rawvideo", "-pix_fmt", "bgr24", "-"],
                       capture_output=True, check=True).stdout
    v = np.frombuffer(b, np.uint8).reshape(-1, 752, 720, 3)
    return v[:n]


def ancien_essai(im, t):
    p = entre(t, RUSH_A, RUSH_B)
    if p <= .01:
        return
    v = rush()
    f = v[min(max(int((t - RUSH_A) * FPS), 0), len(v) - 1)]
    x, y = 1130, 40
    calque(im, p, lambda k: cv2.rectangle(k, (x - 8, y - 8), (x + 728, y + 760), BLANC, -1, cv2.LINE_AA))
    im[y:y + 752, x:x + 720] = (im[y:y + 752, x:x + 720] * (1 - p) + f * p).astype(np.uint8)
    ecrire(im, "Premier essai", x + 150, y + 46, p, 44, fond=True)
    panneau(im, x - 8, 815, 736, 245, p)
    axes(im, x + 30, 850, 660, 170, p)
    s = np.linspace(0, 11, 300)
    h = lisse(np.interp(s, RUSH_T, RUSH_Y), 6)
    h = (h - h.min()) / np.ptp(h)
    pts = np.stack([x + 36 + s / 11 * 560, 850 + 150 - h * 105], 1)
    n = int(np.clip((t - RUSH_A) / (RUSH_B - RUSH_A), 0, 1) * 299) + 1
    ligne(im, pts[:n], VERT, p)
    calque(im, p, lambda k: cv2.circle(k, tuple(map(int, pts[n - 1])), 12, BLANC, -1, cv2.LINE_AA))


def dosage(im, t):
    """Ce qu'on a gardé (deux rôles) et ce qu'on a changé, puis la comparaison des deux sauts."""
    p = entre(t, 115.6, 125.2)
    panneau(im, 60, 50, 800, 400, p)
    for k, (a, nom, eq, coul) in enumerate(((115.9, "porter", "Δvy = b·F", VERT), (117.0, "propulser", "Δvx = a·F ,   a < b", BLEU),
                                            (118.8, "poids", "dvy/dt = −g ,   g réduit", ROUGE), (120.0, "friction", "dvx/dt = −k·vx", (200, 200, 200)))):
        q = p * u(t, a)
        ecrire(im, nom, 90, 78 + k * 92, q, 42, coul, centre=False)
        ecrire(im, eq, 330, 76 + k * 92, q, 46, BLANC, ITAL, centre=False)
    p = entre(t, 125.4, 133.6)
    panneau(im, 60, 50, 760, 470, p)
    axes(im, 100, 100, 680, 380, p)
    ha, hn = altitude_simulee(True), altitude_simulee(False)
    y = lambda h: np.stack([106 + np.arange(len(h)) / len(h) * 600, 395 - h / hn.max() * 250], 1)
    pa, pn = y(ha), y(hn)
    pa, pn = pa[pa[:, 1] < 470], pn[pn[:, 1] < 470]
    q = u(t, 126, 2.2)
    ligne(im, pa[:max(int(len(pa) * q), 2)][::4], (190, 190, 190), p, 6, True)
    q = u(t, 128, 2.8)
    ligne(im, pn[:max(int(len(pn) * q), 2)], VERT, p)
    ecrire(im, "avant", 285, 432, p * u(t, 127), 38, (190, 190, 190))
    ecrire(im, "après", 640, 120, p * u(t, 129.2), 38, VERT)


def virage(im, d, d0, t):
    """À gauche : hauteur des mains ; à droite : cap vu de dessus. L'horizon reste droit."""
    p = entre(t, 154.4, 161.2)
    if p <= .01:
        return
    panneau(im, 60, 50, 860, 330, p)
    e = 62 * entre(t, 154.7, 161, .8)
    g, r = (120, int(225 - e)), (430, int(225 + e))

    def mains(k):
        cv2.line(k, (110, 225), (440, 225), (150, 150, 150), 3, cv2.LINE_AA)
        cv2.line(k, g, r, BLANC, 10, cv2.LINE_AA)
        for q in (g, r):
            cv2.circle(k, q, 24, (60, 200, 255), -1, cv2.LINE_AA)
    calque(im, p, mains)
    ecrire(im, "mains", 275, 90, p, 40)
    ecrire(im, "horizon droit", 275, 340, p * u(t, 157.3), 40, (170, 220, 255))
    c, a0 = np.array([700, 235]), -math.pi / 2
    a = a0 + math.radians(d["cap_deroule"] - d0["cap_deroule"])
    calque(im, p, lambda k: cv2.circle(k, tuple(map(int, c)), 105, (150, 150, 150), 3, cv2.LINE_AA))
    calque(im, p, lambda k: cv2.ellipse(k, tuple(map(int, c)), (105, 105), 0, math.degrees(a0), math.degrees(a), (90, 220, 255), 12, cv2.LINE_AA))
    fleche(im, c, np.array([math.cos(a), math.sin(a)]) * 92, BLEU, p, 11)
    ecrire(im, "direction", 700, 90, p, 40)


def intro(D):
    cap = np.degrees(np.unwrap(np.radians([d["cap"] for d in D])))
    for d, k in zip(D, cap):
        d["cap_deroule"] = k
    vit = lisse(-np.gradient([d["aileG_dy"] for d in D], 1 / FPS), 2.5)
    maxi = np.array([np.abs(vit[max(i - 75, 0):i + 75]).max() for i in range(len(vit))])
    actif = lisse(np.clip(vit / np.maximum(maxi, .15) * 1.6, 0, 1), 4)                            # 1 : l'aile s'abaisse

    def poser(im, i):
        t, d = i / FPS, D[i]
        c, te, _, _, ex, ey = repere(d)
        # poids et portance, dès la première définition
        p = entre(t, 10.1, 18.7)
        fleche(im, c, -ey * 200 * u(t, 10.1), ROUGE, p)
        ecrire(im, "poids", *(c - ey * 245), p * u(t, 10.3), couleur=ROUGE)
        q = entre(t, 11.4, 18.7)
        fleche(im, c, ey * 200 * u(t, 11.4, 1.2), VERT, q)
        ecrire(im, "portance", *(c + ey * 245), q * u(t, 16.2), 52, VERT)
        # l'aile porte et propulse
        a = actif[i]
        for deb, fin, texte in ((19.2, 34.9, True), (110.9, 117.2, False)):
            p = entre(t, deb, fin)
            if p <= .01:
                continue
            o = te + ex * 40
            fleche(im, c, ey * (110 + 190 * a), VERT, p)
            fleche(im, o, ex * 260 * a, BLEU, p)
            ecrire(im, "portance" if texte else "porter", *(c + ey * (155 + 190 * a)), p, couleur=VERT)
            ecrire(im, "propulsion" if texte else "propulser", *(o + ex * (130 * a + 60) + (0, 62)), p * u(a, .25, .3), couleur=BLEU)
        legende(im, "L'aile s'abaisse : elle porte et propulse", t, 19.5, 24.0)
        legende(im, "Elle remonte : elle porte moins et ne propulse plus", t, 30.8, 35.1)
        # plané : l'altitude se change en distance
        p = entre(t, 35.6, 43.0)
        if p > .01:
            panneau(im, 60, 50, 620, 340, p)
            axes(im, 100, 100, 540, 250, p, "distance")
            ia, ib = int(35.2 * FPS), int(42.6 * FPS)
            x = np.array([D[k]["dist_x"] for k in range(ia, ib)])
            y = np.array([D[k]["dist_y"] for k in range(ia, ib)])
            pts = np.stack([110 + (x - x[0]) / np.ptp(x) * 440, 150 + (y.max() - y) / np.ptp(y) * 150], 1)
            n = int(np.clip(i - ia, 1, ib - ia - 1)) + 1
            ligne(im, pts[:n], VERT, p)
            calque(im, p, lambda k: cv2.circle(k, tuple(map(int, pts[n - 1])), 13, BLANC, -1, cv2.LINE_AA))
        if 48.5 < t < 60.5:
            corps(im, d, t)
        # un humain à la place de l'oiseau, puis seulement ses mains
        if 60.5 < t < 89:
            humain(im, d, entre(t, 61.0, 76.6), manettes_visibles=False)
            manettes(im, d, entre(t, 72.0, 88.2))
            legende(im, "Il reste deux mains, et deux manettes", t, 82.6, 88.2)
        # les quatre forces
        fin = 102.5
        for deb, v, nom, coul, dec in ((97.0, ey, "portance", VERT, (0, 0)), (97.6, ex, "poussée", BLEU, (0, 0)),
                                       (99.2, -ex, "résistance de l'air", (90, 200, 255), (-70, -50)), (101.2, -ey, "poids", ROUGE, (0, 0))):
            p = entre(t, deb, fin, .3)
            o = te + ex * 60 if nom == "poussée" else c - ex * 60 if nom.startswith("rés") else c
            lg = 200 * u(t, deb, .5)
            fleche(im, o, v * lg, coul, p)
            ecrire(im, nom, *(o + v * (lg + (45 if abs(v[1]) > .5 else 130)) + dec), p, 48, coul)
        ancien_essai(im, t)
        dosage(im, t)
        # le jeu : composantes de la vitesse
        p = entre(t, 134.0, 154.2)
        if p > .01:
            k = 44
            fleche(im, c, ex * d["vx"] * k, BLEU, p)
            fleche(im, c, ey * d["vy"] * k, VERT, p)
            ecrire(im, "vx", *(c + ex * (d["vx"] * k + 48)), p, 58, BLEU, ITAL)
            ecrire(im, "vy", *(c + ey * (d["vy"] * k + (48 if d["vy"] >= 0 else -48))), p * u(abs(d["vy"]), .4, .5), 58, VERT, ITAL)
        ecrire(im, "Battement :  Δvx = a·F     Δvy = b·F     b > a", 70, 60, entre(t, 134.6, 141.6), 50, BLANC, ITAL, True, False)
        ecrire(im, "Entre deux battements :  dvy/dt = −g     dvx/dt = −k·vx", 70, 60, entre(t, 142.2, 149.3), 50, BLANC, ITAL, True, False)
        legende(im, "Bras tendus : l'élan se maintient, la descente ralentit", t, 149.5, 154.3)
        virage(im, d, D[int(154.5 * FPS)], t)
    return poser


SEQUENCES = {"essai": ("intro_essai", "toucan_essai", "essai_annote", essai), "intro": ("intro", "toucan_intro", "intro_annotee", intro)}


def images(video, i0, n):
    """Décode n images à partir de l'image i0."""
    p = subprocess.Popen([trouver_ffmpeg(), "-v", "error", "-ss", f"{max(i0 - .5, 0) / FPS:.5f}", "-i", str(video), "-frames:v", str(n),
                          "-f", "rawvideo", "-pix_fmt", "bgr24", "-"], stdout=subprocess.PIPE)
    for i in range(i0, i0 + n):
        b = p.stdout.read(L * H * 3)
        if len(b) != L * H * 3:
            raise SystemExit(f"Image {i} illisible")
        yield i, np.frombuffer(b, np.uint8).reshape(H, L, 3).copy()
    p.stdout.close()
    p.wait()


def tronçon(a):
    nom, i0, n, sortie = a
    cv2.setNumThreads(1)
    dossier, source, _, faire = SEQUENCES[nom]
    dossier = RACINE / "exports/_travail" / dossier
    poser = faire(lire(dossier / f"{source}.csv"))
    ff = subprocess.Popen([trouver_ffmpeg(), "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgr24", "-s", f"{L}x{H}", "-r", str(FPS), "-i", "-",
                           "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-c:v", "libx264", "-crf", "17", "-preset", "veryfast",
                           "-threads", "2", "-g", "30", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", str(sortie)], stdin=subprocess.PIPE)
    for i, im in images(dossier / f"{source}.mp4", i0, n):
        poser(im, i)
        ff.stdin.write(im.tobytes())
    ff.stdin.close()
    if ff.wait():
        raise SystemExit("ffmpeg a échoué")
    return str(sortie)


def main():
    nom = sys.argv[1]
    dossier, source, sortie, faire = SEQUENCES[nom]
    dossier = RACINE / "exports/_travail" / dossier
    D = lire(dossier / f"{source}.csv")
    if sys.argv[2:]:
        poser = faire(D)
        for x in sys.argv[2:]:
            for i, im in images(dossier / f"{source}.mp4", int(float(x) * FPS), 1):
                poser(im, i)
                cv2.imencode(".jpg", im)[1].tofile(dossier / f"controle_{i / FPS:06.2f}.jpg")     # imwrite refuse les accents du chemin
        return
    n, nb = len(D), 3
    bornes = [n * k // nb for k in range(nb + 1)]
    parts = [(nom, bornes[k], bornes[k + 1] - bornes[k], dossier / f"_partie{k}.mp4") for k in range(nb)]
    with Pool(nb) as pool:
        faits = pool.map(tronçon, parts)
    liste = dossier / "_parties.txt"
    liste.write_text("".join(f"file '{Path(f).name}'\n" for f in faits), encoding="utf8")
    subprocess.run([trouver_ffmpeg(), "-v", "error", "-y", "-f", "concat", "-safe", "0", "-i", str(liste), "-c", "copy", "-movflags", "+faststart",
                    str(dossier / f"{sortie}.mp4")], check=True)
    for f in [*faits, liste]:
        Path(f).unlink()


if __name__ == "__main__":
    main()
