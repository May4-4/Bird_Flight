"""Mesure le style de montage d'une vidéo de référence.

Usage : python -I scripts/mesure_style.py <video> <sortie.json> [transcription.json]

Mesures :
  - coupes : plans, durée, coupes sèches vs fondus (noir ou enchaîné)
  - image  : couleurs moyennes, palette, luminosité, saturation (captures 2/s)
  - son    : voix (segments whisper), musique (HPSS), BPM, écart voix/musique, bruitages
  - zooms  : changements d'échelle détectés par flot optique (ORB + similitude)
"""
import json
import subprocess
import sys
from pathlib import Path

import cv2
import librosa
import numpy as np

FFMPEG = r"C:\Users\LAJNEF\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin\ffmpeg.exe"


# ---------------------------------------------------------------- vidéo
def lire_frames(path, w=192):
    cap = cv2.VideoCapture(str(path))
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    frames = []
    while True:
        ok, f = cap.read()
        if not ok:
            break
        h = int(f.shape[0] * w / f.shape[1])
        frames.append(cv2.resize(f, (w, h), interpolation=cv2.INTER_AREA))
    cap.release()
    return np.array(frames), fps


def hist(f):
    hsv = cv2.cvtColor(f, cv2.COLOR_BGR2HSV)
    h = cv2.calcHist([hsv], [0, 1, 2], None, [16, 8, 8], [0, 180, 0, 256, 0, 256])
    return cv2.normalize(h, h).flatten()


def detecter_coupes(frames, fps):
    n = len(frames)
    H = [hist(f) for f in frames]
    luma = np.array([cv2.cvtColor(f, cv2.COLOR_BGR2GRAY).mean() for f in frames])
    d1 = np.zeros(n)
    for i in range(1, n):
        d1[i] = cv2.compareHist(H[i - 1], H[i], cv2.HISTCMP_BHATTACHARYYA)

    # Coupe sèche : pic isolé, bien au-dessus du voisinage.
    seches = []
    for i in range(1, n):
        lo, hi = max(1, i - 8), min(n, i + 9)
        voisins = np.delete(d1[lo:hi], i - lo)
        med = np.median(voisins) if len(voisins) else 0
        if d1[i] > 0.35 and d1[i] > 3.5 * med + 0.08:
            if not seches or i - seches[-1] > 4:
                seches.append(i)

    # Fondu au noir / depuis le noir : luminance qui passe sous 6.
    noir = luma < 6
    fondus_noir = []
    i = 0
    while i < n:
        if noir[i]:
            j = i
            while j < n and noir[j]:
                j += 1
            # durée de la rampe avant/après
            a = i
            while a > 0 and luma[a - 1] > luma[a] and luma[a - 1] < 120 and i - a < 60:
                a -= 1
            b = j - 1
            while b < n - 1 and luma[b + 1] > luma[b] and luma[b + 1] < 120 and b - j < 60:
                b += 1
            fondus_noir.append({"debut": round(a / fps, 2), "noir_de": round(i / fps, 2),
                                "noir_a": round(j / fps, 2), "fin": round(b / fps, 2),
                                "rampe_entree_s": round((i - a) / fps, 2),
                                "rampe_sortie_s": round((b - j + 1) / fps, 2)})
            i = j
        else:
            i += 1

    # Enchaîné (cross-fade) : l'image du milieu ressemble au mélange des deux bouts.
    encha = []
    k = 6
    for i in range(k, n - k, 2):
        A, B, M = frames[i - k].astype(np.float32), frames[i + k].astype(np.float32), frames[i].astype(np.float32)
        dAB = np.abs(A - B).mean()
        if dAB < 25:
            continue
        mix = np.abs(M - 0.5 * (A + B)).mean()
        dA, dB = np.abs(M - A).mean(), np.abs(M - B).mean()
        if mix < 0.35 * min(dA, dB) and max(d1[i - k:i + k]) < 0.35 and luma[i] > 10:
            if not encha or i - encha[-1] > 2 * k:
                encha.append(i)

    return seches, fondus_noir, encha, luma, d1


def plans(seches, fondus, encha, n, fps):
    bornes = sorted(set([0] + seches + [int(f["noir_a"] * fps) for f in fondus] + encha + [n]))
    durees = np.diff(bornes) / fps
    durees = durees[durees > 0.2]
    return bornes, durees


# ---------------------------------------------------------------- zooms
def zooms(path, pas=3):
    """Échelle frame à frame (similitude ORB), 1 frame sur `pas`."""
    cap = cv2.VideoCapture(str(path))
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    orb = cv2.ORB_create(600)
    bf = cv2.BFMatcher(cv2.NORM_HAMMING, crossCheck=True)
    prev = None
    echelles, t = [], []
    idx = 0
    while True:
        ok, f = cap.read()
        if not ok:
            break
        if idx % pas == 0:
            g = cv2.cvtColor(cv2.resize(f, (480, int(f.shape[0] * 480 / f.shape[1]))), cv2.COLOR_BGR2GRAY)
            kp, des = orb.detectAndCompute(g, None)
            s, ratio = 1.0, 0.0
            if prev is not None and des is not None and prev[1] is not None and len(kp) > 30:
                m = bf.match(prev[1], des)
                if len(m) > 30:
                    p0 = np.float32([prev[0][x.queryIdx].pt for x in m])
                    p1 = np.float32([kp[x.trainIdx].pt for x in m])
                    M, inl = cv2.estimateAffinePartial2D(p0, p1, method=cv2.RANSAC, ransacReprojThreshold=1.0)
                    if M is not None:
                        ratio = inl.mean()
                        # Zoom de montage = similitude quasi parfaite (pas de parallaxe 3D),
                        # centre fixe (translation faible). Sinon : mouvement de tête / déplacement en jeu.
                        tx, ty = M[0, 2], M[1, 2]
                        sc = float(np.hypot(M[0, 0], M[1, 0]))
                        cx, cy = g.shape[1] / 2, g.shape[0] / 2
                        # déplacement du centre de l'image
                        dc = np.hypot(M[0, 0] * cx - M[1, 0] * cy + tx - cx, M[1, 0] * cx + M[0, 0] * cy + ty - cy)
                        if ratio > 0.85 and dc < 6:
                            s = sc
            echelles.append(s)
            t.append(idx / fps)
            prev = (kp, des)
        idx += 1
    cap.release()
    return np.array(t), np.array(echelles)


def evenements_zoom(t, s, seuil=0.06, min_s=0.4):
    """Zoom = suite de pas d'échelle de même signe dont le cumul dépasse `seuil`."""
    ls = np.log(np.clip(s, 0.5, 2))
    ev, i = [], 0
    while i < len(ls):
        sg = np.sign(ls[i]) if abs(ls[i]) > 0.003 else 0
        if sg == 0:
            i += 1
            continue
        j, cum = i, 0.0
        while j < len(ls) and np.sign(ls[j]) == sg and abs(ls[j]) > 0.002:
            cum += ls[j]
            j += 1
        if abs(cum) > np.log(1 + seuil) and t[min(j, len(t) - 1)] - t[i] >= min_s:
            ev.append({"debut": round(float(t[i]), 2), "fin": round(float(t[min(j, len(t) - 1)]), 2),
                       "sens": "avant" if sg > 0 else "arriere", "facteur": round(float(np.exp(cum)), 3)})
        i = max(j, i + 1)
    return ev


# ---------------------------------------------------------------- image
def couleurs(path):
    cap = cv2.VideoCapture(str(path))
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    pas = int(round(fps / 2))  # 2 captures par seconde
    pix, lum, sat = [], [], []
    i = 0
    while True:
        ok, f = cap.read()
        if not ok:
            break
        if i % pas == 0:
            small = cv2.resize(f, (64, 36))
            hsv = cv2.cvtColor(small, cv2.COLOR_BGR2HSV)
            lum.append(hsv[..., 2].mean() / 255)
            sat.append(hsv[..., 1].mean() / 255)
            pix.append(small.reshape(-1, 3))
        i += 1
    cap.release()
    P = np.concatenate(pix).astype(np.float32)
    crit = (cv2.TERM_CRITERIA_EPS + cv2.TERM_CRITERIA_MAX_ITER, 30, 0.5)
    _, lab, cen = cv2.kmeans(P, 6, None, crit, 3, cv2.KMEANS_PP_CENTERS)
    parts = np.bincount(lab.flatten(), minlength=6) / len(lab)
    ordre = np.argsort(-parts)
    palette = [{"hex": "#%02X%02X%02X" % tuple(int(c) for c in cen[k][::-1]), "part": round(float(parts[k]), 3)}
               for k in ordre]
    return {"captures": len(lum), "luminosite_moy": round(float(np.mean(lum)), 3),
            "saturation_moy": round(float(np.mean(sat)), 3), "palette": palette,
            "part_captures_noires": round(float(np.mean(np.array(lum) < 0.05)), 3)}


# ---------------------------------------------------------------- son
def son(path, segments_voix):
    tmp = Path(path).with_suffix(".mesure.wav")
    subprocess.run([FFMPEG, "-v", "error", "-y", "-i", str(path), "-ac", "1", "-ar", "22050", str(tmp)], check=True)
    y, sr = librosa.load(str(tmp), sr=22050)
    tmp.unlink()
    dur = len(y) / sr
    hop = 512
    rms = librosa.feature.rms(y=y, hop_length=hop)[0]
    tt = librosa.frames_to_time(np.arange(len(rms)), sr=sr, hop_length=hop)
    db = 20 * np.log10(rms + 1e-9)

    voix = np.zeros_like(tt, dtype=bool)
    for a, b in segments_voix:
        voix |= (tt >= a) & (tt <= b)

    harm, perc = librosa.effects.hpss(y)
    # BPM sur la partie percussive, hors voix si possible
    tempo, beats = librosa.beat.beat_track(y=perc if np.abs(perc).mean() > 1e-4 else y, sr=sr, hop_length=hop)
    tempo = float(np.atleast_1d(tempo)[0])
    # stabilité du tempo : tempogramme local
    oenv = librosa.onset.onset_strength(y=y, sr=sr, hop_length=hop)
    tloc = librosa.feature.tempo(onset_envelope=oenv, sr=sr, hop_length=hop, aggregate=None)

    actif = db > (db.max() - 50)
    res = {"duree_s": round(dur, 2), "bpm": round(tempo, 1),
           "bpm_local_mediane": round(float(np.median(tloc)), 1),
           "bpm_local_p10_p90": [round(float(np.percentile(tloc, 10)), 1), round(float(np.percentile(tloc, 90)), 1)],
           "niveau_moyen_dbfs": round(float(np.mean(db[actif])), 1),
           "part_temps_voix": round(float(voix.mean()), 3),
           "part_temps_silence": round(float(np.mean(db < db.max() - 45)), 3)}
    if voix.any() and (~voix & actif).any():
        res["niveau_pendant_voix_db"] = round(float(np.median(db[voix & actif])), 1)
        res["niveau_hors_voix_db"] = round(float(np.median(db[~voix & actif])), 1)
        res["musique_sous_voix_db"] = round(res["niveau_hors_voix_db"] - res["niveau_pendant_voix_db"], 1)

    # Bruitages : attaques fortes et brèves, hors grille rythmique
    on = librosa.onset.onset_detect(onset_envelope=oenv, sr=sr, hop_length=hop, units="frames")
    beat_t = librosa.frames_to_time(beats, sr=sr, hop_length=hop)
    seuil = np.median(oenv) + 4 * np.std(oenv)
    sfx = []
    for f in on:
        if oenv[f] < seuil:
            continue
        tf = float(librosa.frames_to_time(f, sr=sr, hop_length=hop))
        sur_temps = len(beat_t) and np.min(np.abs(beat_t - tf)) < 0.06
        sfx.append({"t": round(tf, 2), "force": round(float(oenv[f] / np.median(oenv)), 1),
                    "sur_le_temps": bool(sur_temps)})
    res["attaques_fortes"] = sfx
    # spectre : centroïde moyen (aigu/grave)
    res["centroide_hz"] = round(float(librosa.feature.spectral_centroid(y=y, sr=sr).mean()), 0)
    res["part_energie_percussive"] = round(float((perc ** 2).sum() / ((harm ** 2).sum() + (perc ** 2).sum())), 3)
    return res


# ---------------------------------------------------------------- main
def main():
    video, sortie = Path(sys.argv[1]), Path(sys.argv[2])
    segs = []
    if len(sys.argv) > 3 and Path(sys.argv[3]).exists():
        tr = json.loads(Path(sys.argv[3]).read_text(encoding="utf-8"))
        for s in tr.get("transcription", []):
            a, b = s["offsets"]["from"] / 1000, s["offsets"]["to"] / 1000
            if s["text"].strip() and not s["text"].strip().startswith(("[", "(")):
                segs.append((a, b))

    frames, fps = lire_frames(video)
    n = len(frames)
    seches, fondus, encha, luma, d1 = detecter_coupes(frames, fps)
    bornes, durees = plans(seches, fondus, encha, n, fps)

    t, s = zooms(video)
    ev = evenements_zoom(t, s)
    duree = n / fps
    par10 = np.histogram([e["debut"] for e in ev], bins=np.arange(0, duree + 10, 10))[0]

    out = {
        "video": video.name, "duree_s": round(duree, 2), "fps": fps,
        "coupes": {
            "nb_plans": int(len(durees)),
            "duree_plan_moy_s": round(float(durees.mean()), 2),
            "duree_plan_mediane_s": round(float(np.median(durees)), 2),
            "duree_plan_min_max_s": [round(float(durees.min()), 2), round(float(durees.max()), 2)],
            "coupes_seches": [round(i / fps, 2) for i in seches],
            "fondus_noir": fondus,
            "enchaines": [round(i / fps, 2) for i in encha],
            "nb_coupes_seches": len(seches), "nb_fondus_noir": len(fondus), "nb_enchaines": len(encha),
            "durees_plans_s": [round(float(x), 2) for x in durees],
        },
        "image": couleurs(video),
        "zooms": {"evenements": ev, "nb": len(ev), "par_tranche_10s": par10.tolist(),
                  "moy_par_10s": round(float(par10.mean()), 2) if len(par10) else 0},
        "son": son(video, segs),
        "voix_segments": [[round(a, 2), round(b, 2)] for a, b in segs],
    }
    sortie.write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
    c = out["coupes"]
    print(f"{video.name}: {c['nb_plans']} plans, moy {c['duree_plan_moy_s']}s, "
          f"{c['nb_coupes_seches']} sèches / {c['nb_fondus_noir']} fondus noir / {c['nb_enchaines']} enchaînés; "
          f"zooms {out['zooms']['nb']} ({out['zooms']['moy_par_10s']}/10s); BPM {out['son']['bpm']}")


if __name__ == "__main__":
    main()
