"""Nettoie le son d'un plan « rush » : retire paroles et bruits, baisse le vent, garde les sons du jeu.

Usage seul : python -P scripts/nettoyer.py [plans]   (écrit exports/_travail/sep/propre/<plan>.wav)
Utilisé par monter.py via propre(plan, tl).

Principe
  1. L'ambiance de forêt est une boucle que le jeu joue à niveau constant. On retrouve sa position exacte dans le
     rush (corrélation gauche - droite), on la soustrait, puis on la remet telle quelle à la fin : même instant,
     même niveau. Aucun son n'est ajouté, et couper une conversation ne laisse pas de trou.
  2. Dans les fenêtres listées ci-dessous, ce qui dépasse le bruit de fond du moment (vent ou silence) y est ramené.
  3. Le vent est baissé de VENT_DB. Les piaillements (sons étroits et glissants), les « Hi » et les sons du jeu qui
     le dépassent restent à leur niveau.

Champ « son » d'un plan dans timeline.json, en secondes du rush :
  hi    : [[début, fin], ...] vrais « Hi », gardés
  jeu   : [[début, fin], ...] capture, repas, ver malade, victoire : gardés, moins la voix isolée par Demucs
  essai : [[début, fin], ...] « Hi » sans effet à l'écran : retirés, il reste le fond voisin
          (troisième valeur true : un son du jeu sonne pendant l'essai, il n'est pas creusé)
  bas   : [[début, fin], ...] paroles ou bruits graves : retirés sous 2,4 kHz, piaillements intacts au-dessus
  piaf  : [[début, fin], ...] paroles ou bruits larges : tout est retiré sauf les piaillements
  tout  : [[début, fin], ...] tout est retiré (sauf l'ambiance et le vent)
  vent  : false si le plan n'a pas de vent à baisser ; marge : secondes lues autour du plan (0 si la scène change)
  poses : [[instant, durée], ...] arrêt net du vent à la pose, adouci par un fondu qui finit à cet instant
  jeu_db : dB appliqués aux fenêtres « jeu » du plan (sons qui surgissent au-dessus de la voix), sans toucher l'ambiance
  sans_voix : true si la prise ne contient que le son du jeu : Demucs n'est pas lancé, rien n'est soustrait
  demucs: true si la voix isolée par Demucs peut être soustraite dans ces fenêtres (faux si elle contient du vent)
"hi" et "jeu" l'emportent sur les autres fenêtres, sauf sur "essai".
"""
import json
import subprocess
import sys

import numpy as np
import soundfile as sf
from pathlib import Path
from scipy.ndimage import maximum_filter, median_filter, uniform_filter, uniform_filter1d
from scipy.signal import butter, fftconvolve, istft, resample_poly, sosfiltfilt, stft

sys.path.insert(0, str(Path(__file__).resolve().parent))  # « python -P » ne l'ajoute pas
import separer  # noqa: E402
from separer import CACHE, RACINE, SR  # noqa: E402

# Dans le dépôt, Assets/ est à côté de Vidéo/ ; sinon, on cherche le projet Unity dans Documents
BOUCLE = next((f for f in (d / "Assets/Nature - Essentials/Ambiance_Forest_Birds_Loop_Stereo.wav"
                           for d in (RACINE.parent, Path.home() / "Documents/P26/SR10/Bird_Flight")) if f.exists()), None)
VENT_DB = -11.0
NF, PAS = 1024, 256
MARGE = 1.0  # secondes lues avant et après le plan


def boucle():
    a, sr = sf.read(BOUCLE)
    fin = resample_poly(np.concatenate([a, a[:2 * sr]]), 147 * 4, 160, axis=0)
    n = len(a) / sr

    def lire(t):
        p = (t % n) * SR * 4
        i = p.astype(int)
        f = (p - i)[:, None]
        return fin[i] * (1 - f) + fin[i + 1] * f
    return lire, n


def ambiance(x):
    """Part de x due à la boucle d'ambiance (zéros si elle ne joue pas), et description du calage."""
    lire, n = boucle()
    sos = butter(4, [1500, 8000], "band", fs=SR, output="sos")
    cote = lambda q: sosfiltfilt(sos, q[:, 0] - q[:, 1])
    ref = cote(lire(np.arange(int((n + 5) * SR)) / SR))
    som = np.cumsum(np.concatenate([[0], ref ** 2]))
    xs = cote(x)
    bloc = min(4 * SR, len(xs))
    vus = []
    for i in range(0, len(xs) - bloc + 1, SR):
        s = xs[i:i + bloc]
        c = fftconvolve(ref, s[::-1], "valid")
        en = np.sqrt(som[len(s):] - som[:-len(s)])[:len(c)]
        r = c / (en * np.linalg.norm(s) + 1e-9)
        k = int(np.argmax(r))
        vus.append((r[k], (k / SR - i / SR) % n, c[k] / en[k] ** 2))
    pos = max(vus)[1]
    memes = [v for v in vus if abs(v[1] - pos) < 1e-3 and v[0] > 0.5]
    if not memes:
        return np.zeros_like(x), f"pas d'ambiance (r max {max(vus)[0]:.2f})"
    g = float(np.median([v[2] for v in memes]))
    return g * lire(np.arange(len(x)) / SR + pos), f"boucle à {pos:.3f} s, gain {g:.2f}, {len(memes)}/{len(vus)} blocs"


def tfd(x):
    return stft(x, SR, nperseg=NF, noverlap=NF - PAS, axis=0)[2].transpose(1, 0, 2)  # voies, fréquences, trames


def nettoyer(x, v, t0, reg, vent_db=VENT_DB):
    """x, v : son du rush et voix Demucs ; t0 : seconde du rush du premier échantillon."""
    am, texte = ambiance(x)
    reste = x - am
    R = tfd(reste)
    V = tfd(v)
    M = np.abs(R).mean(0)
    nf, nt = M.shape
    freqs = np.arange(nf) * SR / NF
    temps = t0 + np.arange(nt) * PAS / SR
    dans = lambda nom, m=0.0: np.any([(temps >= a - m) & (temps <= b + m) for a, b in reg.get(nom, [])] or
                                     [np.zeros(nt, bool)], axis=0)
    garde = dans("hi") | dans("jeu")

    # piaillement : pic étroit en fréquence et bref à fréquence fixe (il glisse), entre 2,4 et 5,8 kHz
    lisse_f = median_filter(M, (61, 1))
    lisse_t = median_filter(M, (1, 17))
    piaf = (M > 3 * lisse_f) & (lisse_t < 0.45 * M)
    piaf[(freqs < 2400) | (freqs > 5800)] = False
    # il faut un vrai trait, pas des points isolés du bruit
    piaf &= uniform_filter(piaf.astype(float), (9, 5)) > 0.25
    piaf = uniform_filter(maximum_filter(piaf, (7, 3)).astype(float), (5, 3))

    G = np.ones((nf, nt))
    if reg.get("demucs"):
        zone = (dans("bas") | dans("piaf") | dans("tout")) & ~dans("hi")
        k = np.abs(V).mean(0) / (M + 1e-12)
        G[:, zone] = np.clip(1 - k[:, zone], 0, 1)
    if reg.get("jeu"):
        zone = dans("jeu") & ~dans("hi")
        k = np.clip(np.abs(V).mean(0) / (M + 1e-12), 0, 1)
        k[freqs > 2400] = 0
        G[:, zone] = np.where(k[:, zone] > 0.5, 1 - k[:, zone], 1)
    for nom in ("bas", "piaf", "tout"):
        for a, b in reg.get(nom, []):
            z = (temps >= a) & (temps <= b)
            z_net = z & ~garde
            if not z_net.any():
                continue
            fond = (3.5 if reg.get("demucs") and not nom == "tout" else 2.0) * np.percentile(M[:, z_net], 15, axis=1)
            fond = uniform_filter1d(fond, 5)[:, None]
            g = np.minimum(G[:, z_net], fond / (M[:, z_net] + 1e-12))
            if nom == "bas":
                p = np.clip((freqs - 2200) / 400, 0, 1)[:, None]
                g = g * (1 - p) + p
            elif nom == "piaf":
                g = np.maximum(g, piaf[:, z_net])
            G[:, z_net] = np.minimum(g, 1)

    for a, b, *sonne in reg.get("essai", []):
        z = (temps >= a) & (temps <= b)
        if not z.any():
            continue
        voisin = ((temps >= a - 0.25) & (temps < a)) | ((temps > b) & (temps <= b + 0.25))
        fond = 1.2 * np.median(M[:, voisin], axis=1)
        # troisième valeur vraie : un son du jeu sonne pendant l'essai ; le plus fort des deux côtés évite de le creuser
        for cote in () if not any(sonne) else ((temps >= a - 0.12) & (temps < a), (temps > b) & (temps <= b + 0.12)):
            if cote.any():
                fond = np.maximum(fond, np.median(M[:, cote], axis=1))
        fond = fond[:, None]
        G[:, z] = np.minimum(fond / (M[:, z] + 1e-12), 1)
        piaf[:, z] = 0

    # vent : présent quand le fond entre 100 et 700 Hz est élevé
    b = (freqs > 100) & (freqs < 700)
    niveau = 20 * np.log10(np.median(M[b], axis=0) + 1e-9)
    present = uniform_filter1d(np.clip((niveau + 78) / 8, 0, 1), 9)
    fond_t = np.empty_like(M)  # niveau du vent hors « Hi » et sons du jeu
    libre = ~garde
    for i in np.flatnonzero(garde):
        d = np.abs(np.arange(nt) - i)
        pres = np.flatnonzero(libre)[np.argsort(d[libre])[:60]]
        fond_t[:, i] = np.median(M[:, pres], axis=1)
    protege = piaf.copy()
    if garde.any():
        protege[:, garde] = np.maximum(protege[:, garde], np.clip((M[:, garde] / (fond_t[:, garde] + 1e-12) - 2) / 2, 0, 1))
    gv = 10 ** (vent_db / 20) if reg.get("vent", True) else 1.0
    att = 1 - present * (1 - gv)
    G = G * (att[None, :] * (1 - protege) + protege)
    G = uniform_filter(G, (1, 3))
    sortie = istft(R * G, SR, nperseg=NF, noverlap=NF - PAS)[1].T
    n = min(len(sortie), len(x))
    ts = t0 + np.arange(len(sortie)) / SR
    if reg.get("jeu_db"):
        env = np.zeros(len(ts))
        for a, b in reg.get("jeu", []):
            env = np.maximum(env, np.clip(np.minimum((ts - a + 0.02) / 0.02, (b + 0.2 - ts) / 0.2), 0, 1))
        sortie = sortie * (10 ** (reg["jeu_db"] * env / 20))[:, None]
    for fin, d in reg.get("poses", []):
        z = (ts >= fin - d) & (ts < fin)
        sortie[z] *= np.cos(np.pi / 2 * (ts[z] - fin + d) / d)[:, None]
    return sortie[:n] + am[:n], dict(texte=texte, ambiance=am, reste=reste, vent=float(present.mean()))


def propre(p, tl, vent_db=VENT_DB):
    """Son nettoyé du plan, exactement de p['de'] à p['a']."""
    reg = p.get("son", {})
    rush = RACINE / tl["rushs"][p["src"]]
    if reg.get("sans_voix"):
        d0 = max(0, p["de"] - 2)
        brut = subprocess.run([str(separer.ffmpeg_bin() / "ffmpeg"), "-v", "error", "-ss", str(d0), "-t",
                               str(p["a"] + 2 - d0), "-i", str(rush), "-vn", "-ac", "2", "-ar", str(SR), "-f", "f32le", "-"],
                              check=True, capture_output=True).stdout
        x = np.frombuffer(brut, np.float32).reshape(-1, 2).astype(float)
        v = np.zeros_like(x)
    else:
        d, d0 = separer.pistes(p["src"], rush, p["de"], p["a"])
        x, _ = sf.read(d / "orig.wav")
        v, _ = sf.read(d / "vocals.wav")
    m = reg.get("marge", MARGE)
    i0, i1 = round((p["de"] - d0 - m) * SR), round((p["a"] - d0 + m) * SR)
    i0 = max(i0, 0)
    y, info = nettoyer(x[i0:i1], v[i0:i1], d0 + i0 / SR, reg, vent_db)
    j0 = round((p["de"] - d0) * SR) - i0
    n = round((p["a"] - p["de"]) * SR)
    y = y[j0:j0 + n]
    info["avant"] = x[i0:i1][j0:j0 + n]
    return np.pad(y, ((0, n - len(y)), (0, 0))), info


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    tl = json.loads((RACINE / "montage/timeline.json").read_text(encoding="utf-8"))
    choix = {int(i) for a in sys.argv[1:] for i in a.split(",")}
    (CACHE / "propre").mkdir(parents=True, exist_ok=True)
    for p in tl["plans"]:
        if p["type"] == "rush" and (not choix or p["id"] in choix):
            y, info = propre(p, tl)
            sf.write(CACHE / "propre" / f"{p['id']}.wav", y, SR, subtype="FLOAT")
            print(f"plan {p['id']:>2} : {info['texte']} ; vent présent {100 * info['vent']:.0f} %", flush=True)


if __name__ == "__main__":
    main()
