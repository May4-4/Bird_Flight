"""Voix off de la démo : prépare la voix, la cale sur les plans et baisse le jeu dessous.

Utilisé par monter.py via mixer(jeu, plans, tl). Réglages dans timeline.json, champ « voix » :
  fichiers   : {nom: {chemin, clics, timbre}} ; originaux jamais modifiés ; clics : bruits de bouche coupés (secondes du
               fichier) ; prete : voix déjà montée, seulement multipliée par ce gain en dB, ni filtrée, ni recalée ; timbre : égalisation qui rapproche les enregistrements entre eux
  baisse_db  : baisse du jeu sous la voix ; fondu : durée des fondus en secondes
  gain_jeu   : dB appliqués à tout le son du jeu (vent compris, donc équilibre du jeu inchangé)
  phrases    : [{plan, src (« demo » par défaut), t, de, a, txt, pauses, sortie}], t en secondes depuis le début du plan, de/a dans le fichier ;
               pauses : [[début, fin], ...] silences raccourcis à 0,3 s ;
               sortie : fondu de fin en secondes (0,03 par défaut), pour une phrase coupée au ras d'un mot
La vitesse et la hauteur de la voix ne changent jamais. Une phrase qui touche un « Hi » ou un son de réussite
(fenêtres « hi » et « jeu » du plan) arrête le rendu.
"""
import subprocess
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy.signal import lfilter

RACINE = Path(__file__).resolve().parent.parent
SR = 48000
CIBLE = -16.0  # LUFS de chaque phrase
CHAINE = ("highpass=f=80,afftdn=nr=6:nf=-62,"
          "acompressor=threshold=-26dB:ratio=2:attack=12:release=180:knee=6:makeup=1")


def lufs(x):
    """Niveau intégré BS.1770 (portes à -70 LUFS et -10 LU)."""
    x = x if x.ndim == 2 else np.stack([x, x], 1)
    y = lfilter([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585], x, axis=0)
    y = lfilter([1, -2, 1], [1, -1.99004745483398, 0.99007225036621], y, axis=0)
    c = np.cumsum(np.vstack([np.zeros((1, 2)), y ** 2]), axis=0)
    n, pas = int(.4 * SR), int(.1 * SR)
    if len(x) < n:
        e = np.array([(c[-1] / len(x)).sum()])
    else:
        i = np.arange(0, len(x) - n + 1, pas)
        e = ((c[i + n] - c[i]) / n).sum(1)
    e = e[e > 10 ** ((-70 + .691) / 10)]
    e = e[e > e.mean() * .1]
    return -.691 + 10 * np.log10(e.mean())


def preparer(nom, v, ffmpeg):
    """Voix traitée (cache dans exports/_travail/voix)."""
    dossier = RACINE / "exports/_travail/voix"
    dossier.mkdir(parents=True, exist_ok=True)
    sortie = dossier / f"{nom}_traitee.wav"
    if "prete" in v:
        x, sr = sf.read(RACINE / v["chemin"])
        assert sr == SR, f"{v['chemin']} : {sr} Hz"
        return x if x.ndim == 1 else x.mean(1)
    subprocess.run([ffmpeg, "-v", "error", "-y", "-i", str(RACINE / v["chemin"]),
                    "-af", CHAINE.replace("acomp", v["timbre"] + ",acomp") if v.get("timbre") else CHAINE, "-ac", "1",
                    "-ar", str(SR), "-c:a", "pcm_f32le", str(sortie)], check=True)
    x = sf.read(sortie)[0]
    for a, b in v.get("clics", []):
        x[int(a * SR):int(b * SR)] = 0
    return x


def fondre(x, entree=.012, sortie=.03):
    x = x.copy()
    n, m = int(entree * SR), int(sortie * SR)
    x[:n] *= np.linspace(0, 1, n)
    x[-m:] *= np.linspace(1, 0, m)
    return x


def phrase(x, p, prete=None):
    if prete is not None:
        return x[round(p["de"] * SR):round(p["a"] * SR)] * 10 ** (prete / 20)
    bornes = [p["de"]]
    for a, b in p.get("pauses", []):
        bornes += [a + .15, b - .15]
    bornes.append(p["a"])
    y = np.concatenate([fondre(x[int(a * SR):int(b * SR)]) for a, b in zip(bornes[::2], bornes[1::2])])
    if p.get("sortie"):
        y = fondre(y, sortie=p["sortie"])
    return y * 10 ** ((CIBLE - lufs(y)) / 20)


def mixer(jeu, plans, tl, ffmpeg):
    v = tl["voix"]
    sons = {nom: preparer(nom, f, ffmpeg) for nom, f in v["fichiers"].items()}
    debut, t = {}, 0.0
    garde = []
    for p in plans:
        debut[p["id"]] = t
        for nom in ("hi", "jeu"):
            garde += [(t + a - p["de"], t + b - p["de"], nom, p["id"]) for a, b in p.get("son", {}).get(nom, [])]
        garde += [(t + h["t"], t + h["t"] + h["a"] - h["de"], "hi", p["id"]) for h in p.get("hi_ajoutes", [])]
        t += p["a"] - p["de"] if "de" in p else p["duree"]
    piste = np.zeros(len(jeu))
    zones = []
    for ph in v["phrases"]:
        if ph["plan"] not in debut:
            continue
        y = phrase(sons[ph.get("src", "demo")], ph, v["fichiers"][ph.get("src", "demo")].get("prete"))
        a = debut[ph["plan"]] + ph["t"]
        b = a + len(y) / SR
        for c, d, nom, k in garde:
            if a < d + (.2 if nom == "hi" else 0) and b > c - (.8 if nom == "hi" else 0):
                raise SystemExit(f"voix sur un son protégé ({nom}, plan {k}, {c:.2f}-{d:.2f}) : {ph['txt']}")
        if zones and a < zones[-1][1]:
            raise SystemExit(f"deux phrases se chevauchent : {ph['txt']}")
        i = round(a * SR)
        y = y[:len(piste) - i]
        piste[i:i + len(y)] += y
        zones.append((a, b))
        print(f"  voix {int(a // 60)}:{a % 60:05.2f} - {int(b // 60)}:{b % 60:05.2f}  plan {ph['plan']:>2}  {ph['txt']}")
    # courbe de baisse : tenue pendant la voix et dans les trous courts, fondus avant et après
    f = v["fondu"]
    temps = np.arange(len(jeu)) / SR
    bas = np.zeros(len(jeu))
    joints = []
    for a, b in zones:
        if joints and a - joints[-1][1] < 2 * f + .2:
            joints[-1][1] = b
        else:
            joints.append([a, b])
    for a, b in joints:
        i, j = max(0, int((a - f) * SR)), int((b + f) * SR)
        bas[i:j] = np.maximum(bas[i:j], np.clip(np.minimum((temps[i:j] - a + f) / f, (b + f - temps[i:j]) / f), 0, 1))
    g = 10 ** ((v["gain_jeu"] - v["baisse_db"] * bas) / 20)
    return jeu * g[:, None] + piste[:, None]
