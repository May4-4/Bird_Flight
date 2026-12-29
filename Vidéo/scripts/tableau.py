"""Animation « tableau noir » du passage de contexte : dessins à la craie calés sur la voix.

Usage seul : python -P scripts/tableau.py            (écrit exports/_travail/tableau.mp4)
             python -P scripts/tableau.py 3.5 9 17   (images de contrôle à ces secondes, dans exports/controle/v4)
Utilisé par monter.py pour un plan de type « tableau ».

Tout est dessiné ici : aucune image extérieure. Les scènes suivent l'horaire des phrases « contexte » de
timeline.json (T[0] à T[4]) ; déplacer une phrase déplace donc son dessin.
"""
import hashlib
import json
import math
import os
import shutil
import subprocess
import sys
from functools import lru_cache
from multiprocessing import Pool
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import polices  # noqa: E402

RACINE = Path(__file__).resolve().parent.parent
SORTIE = RACINE / "exports/_travail/tableau.mp4"
L, H, FPS = 1920, 1080, 30
POLICE = "segoeprb.ttf"  # cherchée par polices.py au moment de dessiner
CRAIES = {"blanc": (238, 238, 230), "jaune": (120, 214, 250), "bleu": (240, 200, 130), "rose": (165, 150, 250)}  # BVR
alea = np.random.default_rng(7)


def flou(a, s):
    return cv2.GaussianBlur(a.astype(np.float32), (0, 0), s)


def ardoise():
    nuage = flou(alea.normal(size=(H, L)), 60)
    trace = cv2.resize(alea.normal(size=(H // 4, 24)).astype(np.float32), (L, H), interpolation=cv2.INTER_CUBIC)
    f = np.array([62, 66, 52], np.float32) + (nuage / nuage.std() * 2.2 + flou(trace, 8) * 3)[..., None]
    y, x = np.mgrid[0:H, 0:L]
    f *= (1 - .28 * (((x - L / 2) / L) ** 2 + ((y - H / 2) / H) ** 2) * 2)[..., None]
    return f


FOND8 = np.clip(ardoise(), 0, 255).astype(np.uint8)
g = flou(alea.normal(size=(H, L)), .9)
GRAIN = np.clip(.86 + .30 * g / g.std() * .75, .30, 1)[..., None].astype(np.float32)


def u(t, debut, duree):
    """Avancement de 0 à 1, adouci."""
    x = min(max((t - debut) / duree, 0), 1)
    return x * x * (3 - 2 * x)


@lru_cache(None)
def ecrire(mot, x, y, corps):
    f = ImageFont.truetype(polices.trouver(POLICE), corps)
    g0, h0, d0, b0 = f.getbbox(mot)
    im = Image.new("L", (L, H))
    ImageDraw.Draw(im).text((x - (g0 + d0) / 2, y - (h0 + b0) / 2), mot, 255, f)
    return np.array(im), g0, d0


class Toile:
    def __init__(self):
        self.m = {}

    def masque(self, c):
        return self.m.setdefault(c, np.zeros((H, L), np.uint8))

    def trait(self, pts, c="blanc", e=8, p=1.0, tirets=None):
        """Ligne tracée jusqu'à la fraction p de sa longueur."""
        if p <= 0:
            return
        q = np.asarray(pts, float)
        d = np.r_[0, np.cumsum(np.hypot(*np.diff(q, axis=0).T))]
        n = max(int(d[-1] * p / 5), 2)
        s = np.linspace(0, d[-1] * p, n)
        x, y = np.interp(s, d, q[:, 0]), np.interp(s, d, q[:, 1])
        x, y = x + 1.3 * np.sin(s / 37 + q[0, 1]), y + 1.3 * np.sin(s / 29 + q[0, 0])  # main levée
        pt = np.round(np.stack([x, y], 1) * 16).astype(np.int32)
        if tirets:
            for i in range(0, n - 1, 2 * tirets):
                cv2.polylines(self.masque(c), [pt[i:i + tirets + 1]], False, 255, e, cv2.LINE_AA, 4)
        else:
            cv2.polylines(self.masque(c), [pt], False, 255, e, cv2.LINE_AA, 4)

    def fleche(self, a, b, c="jaune", e=10, p=1.0, tete=34):
        if p <= 0:
            return
        a, b = np.array(a, float), np.array(b, float)
        k = a + (b - a) * p
        an = math.atan2(*(b - a)[::-1])
        self.trait([a, k], c, e)
        for s in (2.6, -2.6):
            self.trait([k, k + tete * np.array([math.cos(an + s), math.sin(an + s)])], c, e)

    def texte(self, mot, x, y, c="blanc", corps=66, p=1.0):
        """Texte centré en (x, y), écrit de gauche à droite."""
        if p <= 0:
            return
        a, g0, d0 = ecrire(mot, x, y, corps)
        a = a.copy()
        a[:, int(x - (d0 - g0) / 2 - 8 + (d0 - g0 + 16) * p):] = 0
        np.maximum(self.masque(c), a, out=self.masque(c))

    def effacer(self, p, x0=0, x1=L):
        """Coup d'éponge de gauche à droite."""
        if p <= 0:
            return
        r = np.clip((np.arange(L) - (x0 - 120 + (x1 - x0 + 240) * p)) / 120, 0, 1)
        r[:x0] = 1
        r[x1:] = 1
        for k in self.m:
            self.m[k] = (self.m[k] * r).astype(np.uint8)

    def image(self):
        f = FOND8.copy()
        for c, m in self.m.items():
            x, y, l, h = cv2.boundingRect(m)
            if not l:
                continue
            x0, y0, x1, y1 = max(x - 6, 0), max(y - 6, 0), min(x + l + 6, L), min(y + h + 6, H)
            z = np.s_[y0:y1, x0:x1]
            a = flou(m[z], .8)[..., None] * GRAIN[z] * (.95 / 255)
            fond = f[z].astype(np.float32)
            f[z] = fond + (np.array(CRAIES[c], np.float32) - fond) * a
        return f


def arc(cx, cy, rx, ry, a, b, n=60):
    t = np.radians(np.linspace(a, b, n))
    return np.stack([cx + rx * np.cos(t), cy + ry * np.sin(t)], 1)


def courbe(pts, n=80):
    """Courbe lisse passant par les points."""
    q = np.asarray(pts, float)
    q = np.vstack([2 * q[0] - q[1], q, 2 * q[-1] - q[-2]])
    r = []
    for i in range(1, len(q) - 2):
        t = np.linspace(0, 1, n // (len(q) - 3) + 2)[:, None]
        a, b, c, d = q[i - 1:i + 3]
        r.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return np.vstack(r)


def oiseau(T, x, y, s=1.0, angle=0.0, aile=0.6, p=1.0, e=8):
    """Oiseau de profil, vers la droite. aile : 1 en haut, -1 en bas, 0,25 en plané."""
    ca, sa = math.cos(angle), math.sin(angle)

    def pose(q):
        q = np.asarray(q, float) * s
        return np.stack([x + q[:, 0] * ca - q[:, 1] * sa, y + q[:, 0] * sa + q[:, 1] * ca], 1)
    corps = courbe([(-92, -6), (-40, -30), (30, -36), (62, -52), (92, -46), (102, -24), (80, -4), (40, 26), (-20, 28), (-92, -6)], 120)
    T.trait(pose(corps), "blanc", e, p)
    T.trait(pose([(100, -38), (136, -24), (101, -16)]), "jaune", e, p)
    T.trait(pose([(-90, -8), (-150, -30), (-138, -4), (-150, 20), (-82, 4)]), "blanc", e, p)
    T.trait(pose(arc(80, -34, 3, 3, 0, 360, 12)), "blanc", e, p)
    bout = np.array([-58 - 26 * (1 - abs(aile)), -150 * aile - 8])
    haut = courbe([(26, -20), (0, -20 + .62 * bout[1]), bout], 40)
    bas = courbe([bout, (-50, .45 * bout[1]), (-36, -10)], 40)
    T.trait(pose(np.vstack([haut, bas])), "bleu", e, p)


def joueur(T, x, y, bras, s=1.0, p=1.0, e=9):
    """Personne de face, casque sur les yeux, manettes en main. bras : angle en radians (0 = en T, > 0 = levés)."""
    P = lambda *q: [(x + a * s, y + b * s) for a, b in q]
    T.trait(arc(x, y - 170 * s, 50 * s, 56 * s, -90, 270), "blanc", e, p)
    T.trait(P((-56, -192), (56, -192), (56, -150), (-56, -150), (-56, -192)), "bleu", e, p)
    T.trait(P((0, -112), (0, 80)), "blanc", e, p)
    T.trait(P((-62, 230), (0, 80), (62, 230)), "blanc", e, p)
    for c in (-1, 1):
        coude = (c * 92 * math.cos(bras * .8), -76 - 92 * math.sin(bras * .8))
        main = (coude[0] + c * 96 * math.cos(bras), coude[1] - 96 * math.sin(bras))
        T.trait(P((0, -76), coude, main), "blanc", e, p)
        T.trait(arc(x + (main[0] + c * 16) * s, y + main[1] * s, 20 * s, 20 * s, 0, 360, 24), "jaune", e, p)


def vol(k):
    """Trajectoire de la scène 1 : deux bonds en cloche, puis un long plané. Renvoie x, y, angle."""
    def y(x):
        r = (x - 330) / 760
        if r < 1:
            return 800 - 440 * r - 85 * abs(math.sin(math.pi * 2 * r)) * (1 - .15 * r)
        v = (x - 1090) / 560
        return 360 + 150 * v ** 1.25
    x = 330 + 1300 * k
    return x, y(x), math.atan2(y(x + 6) - y(x - 6), 12)


def scene1(T, t):
    a = u(t, .1, .9)
    k = np.clip((t - .9) / 5.6, 0, 1)
    pts = [vol(i)[:2] for i in np.linspace(0, max(k, .001), 150)]
    T.trait(pts, "jaune", 7, 1, tirets=4)
    x, y, an = vol(k)
    monte = x < 1100
    aile = math.sin(t * 9.5) if monte else .95 * math.exp(-(t - 4.2) * 3) + .28
    oiseau(T, x, y - 60, 1.05, an * (.55 if monte else .9), aile, a)
    T.fleche((190, 800), (190, 340), "blanc", 8, u(t, 3.0, .7))
    T.texte("ALTITUDE", 330, 270, "blanc", 66, u(t, 3.4, .6))
    T.fleche((400, 930), (820, 930), "blanc", 8, u(t, 2.3, .7))
    T.texte("VITESSE", 1010, 925, "blanc", 66, u(t, 2.6, .6))
    T.texte("BATTRE", 900, 740, "jaune", 76, u(t, 1.0, .6))
    T.texte("PLANER", 1480, 640, "jaune", 76, u(t, 4.6, .6))


def scene2(T, t):
    x, y = 820, 430
    p = u(t, 0, .8)
    T.trait(courbe([(x - 250, y - 110), (x, y - 128), (x + 250, y - 110), (x + 282, y), (x + 240, y + 118), (x + 95, y + 128),
                    (x, y + 72), (x - 95, y + 128), (x - 240, y + 118), (x - 282, y), (x - 250, y - 110)], 160), "blanc", 10, p)
    T.trait(courbe([(x - 268, y - 80), (x - 190, y - 235), (x, y - 275), (x + 190, y - 235), (x + 268, y - 80)]), "blanc", 9, p)
    for c in (-1, 1):
        T.trait(arc(x + c * 135, y, 66, 58, 0, 360), "bleu", 8, u(t, .4, .6))
        cx, cy = x + c * 330, y + 330
        T.trait(arc(cx, cy - 40, 74, 50, 0, 360), "blanc", 9, u(t, .7, .6))
        T.trait(courbe([(cx - 24, cy + 4), (cx - 24 - c * 14, cy + 90), (cx - c * 26, cy + 150), (cx + 26 - c * 26, cy + 140),
                        (cx + 30 - c * 6, cy + 60), (cx + 26, cy + 4)]), "blanc", 9, u(t, .8, .6))
        T.trait(arc(cx, cy - 36, 14, 10, 0, 360, 20), "jaune", 7, u(t, 1.1, .3))
    q = u(t, 1.0, .7)
    T.trait(courbe([(1390, 330), (1430, 235), (1530, 205), (1625, 260), (1625, 365), (1545, 440), (1515, 520), (1513, 575)]), "jaune", 20, q)
    T.trait(arc(1513, 660, 10, 10, 0, 360, 16), "jaune", 20, u(t, 1.6, .2))
    T.texte("COMMENT VOLER EN VR ?", 960, 975, "blanc", 78, u(t, 1.1, .9))


def forces(T, t, x, y, s, t0):
    oiseau(T, x, y, 1.5 * s, 0, .55, u(t, 0, .8), 9)
    for i, (a, b, mot, m) in enumerate([((0, -150), (0, -290), "PORTANCE", (0, -345)), ((0, 70), (0, 210), "POIDS", (0, 268)),
                                        ((-250, 0), (-400, 0), "TRAÎNÉE", (-330, 72)), ((225, -40), (375, -40), "POUSSÉE", (330, 40))]):
        d = t0 + .5 * i
        T.fleche((x + a[0] * s, y + a[1] * s), (x + b[0] * s, y + b[1] * s), "jaune", 11, u(t, d, .35))
        T.texte(mot, x + m[0] * s, y + m[1] * s, "jaune", 64, u(t, d + .1, .4))


def scene3(T, t, mais):
    forces(T, t, 560, 500, 1.0, .9)
    T.texte("AÉRODYNAMIQUE RÉELLE", 560, 945, "blanc", 66, u(t, 1.4, .9))
    b = t - mais
    if b > 0:
        T.trait([(1080, 130), (1080, 950)], "blanc", 6, u(b, 0, .4), tirets=5)
        bras = .75 * math.sin(b * 11)
        joueur(T, 1500, 480, bras, 1.25, u(b, .1, .7))
        for c in (-1, 1):
            for r in (0, 34):
                T.trait(arc(1500, 400, 285 + r, 285 + r, *((-24, 24) if c > 0 else (156, 204))), "rose", 7, u(b, .9, .4))
            T.trait(courbe([(1500 + c * 92, 200), (1500 + c * 104, 226), (1500 + c * 92, 240), (1500 + c * 80, 226), (1500 + c * 92, 200)], 24),
                    "bleu", 6, u(b, 1.6 + .2 * c, .3))
        T.texte("TROP DE", 1500, 860, "rose", 70, u(b, 1.5, .4))
        T.texte("BATTEMENTS", 1500, 955, "rose", 70, u(b, 1.9, .6))


def scene4(T, t, mots):
    joueur(T, 560, 540, .06 * math.sin(t * 1.6), 1.2, u(t, .1, 1.0))
    ciel = courbe([(120, 190), (330, 120), (560, 128), (770, 185), (900, 198)], 160)
    k = min(max((t - .8) / 8, 0), 1)
    n = max(int(k * (len(ciel) - 2)), 1)
    T.trait(ciel[:n + 1], "jaune", 7, 1, tirets=4)
    oiseau(T, *(ciel[n] - [0, 34]), .62, math.atan2(*(ciel[n + 1] - ciel[n - 1])[::-1]), .28, u(t, .5, .5), 7)
    T.texte("VOL PLUS INTUITIF", 560, 900, "blanc", 68, u(t, mots[0], .8))
    T.texte("MOINS FATIGANT", 560, 1000, "jaune", 68, u(t, mots[1], .8))
    b = t - mots[2]
    if b > 0:
        T.trait([(1080, 130), (1080, 950)], "blanc", 6, u(b, 0, .4), tirets=5)
        k = np.linspace(0, 1, 260)
        noeud = np.stack([1270 + 125 * np.sin(k * 6 * math.pi + .4) * (1 - .25 * np.sin(k * 11)),
                          430 + 135 * np.sin(k * 8.6 * math.pi) * (1 - .2 * np.cos(k * 9))], 1)
        T.trait(noeud, "rose", 6, u(b, .2, .9))
        T.fleche((1450, 430), (1560, 430), "blanc", 9, u(b, 1.1, .3))
        T.trait(courbe([(1610, 520), (1680, 390), (1750, 360), (1820, 400)]), "jaune", 10, u(b, 1.4, .6))
        T.texte("PHYSIQUE", 1500, 690, "blanc", 70, u(b, .3, .5))
        T.texte("SIMPLIFIÉE", 1500, 790, "jaune", 70, u(b, .9, .6))


def dessus(T, x, y, cap, p):
    """Oiseau vu de dessus, tourné vers cap (radians)."""
    ca, sa = math.cos(cap), math.sin(cap)
    P = lambda q: [(x + a * ca - b * sa, y + a * sa + b * ca) for a, b in q]
    T.trait(P(arc(0, 0, 52, 20, 0, 360)), "blanc", 8, p)
    T.trait(P([(50, -9), (76, 0), (50, 9)]), "jaune", 8, p)
    T.trait(P([(-48, 0), (-88, -22), (-80, 0), (-88, 22), (-48, 0)]), "blanc", 8, p)
    for c in (-1, 1):
        T.trait(P(courbe([(24, c * 16), (18, c * 80), (-26, c * 140), (-16, c * 70), (-18, c * 16)])), "bleu", 8, p)


def scene5(T, t, mots):
    T.texte("CINÉTOSE = MAL DES TRANSPORTS", 960, 130, "rose", 70, u(t, mots[0], 1.0))
    b = t - mots[1] + 1.0
    if b > 0:
        chemin = arc(330, 850, 470, 500, -88, -12)
        T.trait(chemin, "jaune", 8, u(b, .2, 1.0), tirets=4)
        k = .12 + .72 * min(max((b - .9) / 7, 0), 1)
        i = int(k * 59)
        cap = math.atan2(*(chemin[i + 1] - chemin[i - 1])[::-1])
        dessus(T, *chemin[i], cap, u(b, .3, .7))
        T.trait(arc(330, 850, 230, 230, -82, -34), "blanc", 9, u(b, 1.1, .5))
        T.trait([(330 + r * math.cos(math.radians(-30)), 850 + r * math.sin(math.radians(-30))) for r in (175, 285)], "rose", 14, u(b, 1.5, .3))
        T.texte("ROTATION PLAFONNÉE", 540, 985, "blanc", 68, u(b, 1.2, .9))
    b = t - mots[2] + .4
    if b > 0:
        x, y = 1470, 540
        T.trait([(1060, 230), (1060, 950)], "blanc", 6, u(b, 0, .4), tirets=5)
        T.trait([(x - 190, y - 100), (x + 90, y - 100), (x + 90, y + 110), (x - 190, y + 110), (x - 190, y - 100)], "blanc", 10, u(b, .1, .7))
        T.trait([(x + 90, y - 30), (x + 190, y - 85), (x + 190, y + 95), (x + 90, y + 40)], "blanc", 10, u(b, .4, .5))
        for c in (-110, 20):
            T.trait(arc(x + c, y - 156, 52, 52, 0, 360), "bleu", 9, u(b, .5, .5))
        T.trait([(x - 330, y + 190), (x + 330, y + 190)], "jaune", 9, u(b, .9, .4))
        T.texte("CAMÉRA STABLE", 1470, 830, "blanc", 68, u(b, 1.0, .7))
        T.texte("SANS TREMBLEMENT", 1480, 985, "blanc", 66, u(b, 1.5, .7))


def horaires(tl, plan):
    ph = [p for p in tl["voix"]["phrases"] if p.get("src") == "contexte"]
    assert len(ph) == 5, "cinq phrases de contexte attendues"

    def quand(i, sec):
        """Seconde du plan où l'on entend la seconde « sec » de l'enregistrement."""
        p = ph[i]
        return p["t"] - (0 if p["plan"] == plan["id"] else 1e9) + sec - p["de"] - sum(
            max(0, min(sec, b) - a - .3) for a, b in p.get("pauses", []) if sec > a)
    return [p["t"] for p in ph], quand


def dessin(t, T0, quand, fin):
    """Image du tableau à la seconde t du plan."""
    T = Toile()
    coupes = [T0[0], T0[1] - .15, T0[2] - .15, T0[3] - .15, T0[4] - .15, fin + 1]
    i = max(k for k in range(5) if t >= coupes[k] or k == 0)
    r = t - coupes[i]
    if i == 0:
        scene1(T, r)
    elif i == 1:
        scene2(T, r)
    elif i == 2:
        scene3(T, r, quand(2, 15.6) - coupes[2])
    elif i == 3:
        scene4(T, r, [quand(3, 23.9) - coupes[3], quand(3, 26.1) - coupes[3], quand(3, 27.6) - coupes[3]])
    else:
        scene5(T, r, [quand(4, 32.4) - coupes[4], quand(4, 35.1) - coupes[4], quand(4, 39.2) - coupes[4]])
    T.effacer(np.clip((t - coupes[i + 1] + .35) / .35, 0, 1))
    return T.image()


def une(a):
    n, tl, plan = a
    T0, quand = horaires(tl, plan)
    return dessin(n / FPS, T0, quand, plan["duree"]).tobytes()


def rendre(tl, plan, ffmpeg):
    """Vidéo du tableau, refaite seulement si le script ou l'horaire change."""
    cle = hashlib.sha256((Path(__file__).read_text(encoding="utf-8") + json.dumps(plan) + json.dumps(
        [p for p in tl["voix"]["phrases"] if p.get("src") == "contexte"])).encode()).hexdigest()
    temoin = SORTIE.with_suffix(".cle")
    if SORTIE.exists() and temoin.exists() and temoin.read_text() == cle:
        return SORTIE
    SORTIE.parent.mkdir(parents=True, exist_ok=True)
    f = subprocess.Popen([ffmpeg, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgr24", "-s", f"{L}x{H}", "-r", str(FPS),
                          "-i", "-", "-c:v", "libx264", "-preset", "fast", "-crf", "14", "-pix_fmt", "yuv420p", str(SORTIE)],
                         stdin=subprocess.PIPE)
    with Pool(min(6, os.cpu_count())) as eq:
        for im in eq.imap(une, ((n, tl, plan) for n in range(round(plan["duree"] * FPS))), chunksize=8):
            f.stdin.write(im)
    f.stdin.close()
    if f.wait():
        raise SystemExit("tableau : échec ffmpeg")
    temoin.write_text(cle)
    return SORTIE


def main():
    tl = json.loads((RACINE / "montage/timeline.json").read_text(encoding="utf-8"))
    plan = next(p for p in tl["plans"] if p["type"] == "tableau")
    if len(sys.argv) > 1:
        T0, quand = horaires(tl, plan)
        d = RACINE / "exports/controle/v4"
        d.mkdir(parents=True, exist_ok=True)
        for s in sys.argv[1:]:
            ok, b = cv2.imencode(".png", dessin(float(s), T0, quand, plan["duree"]))
            b.tofile(str(d / f"tableau_{float(s):05.2f}.png"))
        return
    winget = Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft/WinGet/Packages"
    print(rendre(tl, plan, shutil.which("ffmpeg") or str(next(winget.glob("Gyan.FFmpeg*/*/bin/ffmpeg.exe")))))


if __name__ == "__main__":
    main()
