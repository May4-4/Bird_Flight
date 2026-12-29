"""Rendu BirdFlight : rush -> vidéo verticale 1080x1920 montée selon references/style_birdflight.json.

Étapes :
  1. extrait la partie du rush voulue (vidéo 30 i/s constante + audio)
  2. sépare la voix du son du jeu (Demucs), sauf si une voix off est fournie (--voix)
  3. coupe toutes les pauses de la voix de plus de 0,15 s (image et son ensemble)
  4. transcrit la voix coupée avec whisper.cpp -> sous-titres mot à mot (Consolas, bas centre)
  5. recadre en 9:16, ajoute les zooms, le carton titre, la musique, les bruitages
  6. mixe (musique sous la voix, ducking, sons du jeu) et exporte en H.264 dans exports/

Usage :
  python -P scripts/rendu.py <rush> --debut 0 --fin 50 --sortie exports/test.mp4
         [--voix voix_off.wav] [--musique musique.wav] [--titre "Bird Flight"]
         [--sous-titre "May Lajnef & Maryne Comblat"] [--style references/style_birdflight.json]
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

RACINE = Path(__file__).resolve().parent.parent
BIN = Path(r"C:\Users\LAJNEF\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin")
FFMPEG, FFPROBE = str(BIN / "ffmpeg.exe"), str(BIN / "ffprobe.exe")
WHISPER_DIR = Path(os.environ["USERPROFILE"]) / "tools" / "whisper.cpp"
WHISPER = str(WHISPER_DIR / "Release" / "whisper-cli.exe")
MODELE = str(WHISPER_DIR / "ggml-small.bin")
SR = 44100


def run(cmd, cwd=None, env=None):
    print("  $", " ".join(str(c) for c in cmd)[:220])
    r = subprocess.run([str(c) for c in cmd], cwd=cwd, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode != 0:
        print(r.stdout[-3000:], r.stderr[-3000:])
        raise SystemExit(f"échec : {cmd[0]}")
    return r


def duree(path):
    return float(run([FFPROBE, "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path]).stdout.strip())


def db(x):
    return 20 * np.log10(np.maximum(x, 1e-9))


def rms_trames(y, n):
    """RMS par trames de n échantillons (mono)."""
    m = len(y) // n
    return np.sqrt((y[: m * n].reshape(m, n) ** 2).mean(axis=1) + 1e-12)


def lire_stereo(path):
    y, sr = sf.read(path, always_2d=True, dtype="float32")
    assert sr == SR, f"{path} : {sr} Hz"
    if y.shape[1] == 1:
        y = np.repeat(y, 2, axis=1)
    return y


# ------------------------------------------------------------ 3. pauses
def segments_parole(voix_wav, cfg):
    """Garde la parole, enlève les pauses > pause_max_s. Renvoie [(a, b)] calés sur les images."""
    y = lire_stereo(voix_wav).mean(axis=1)
    pas = int(SR * 0.01)  # 10 ms
    d = db(rms_trames(y, pas))
    haut = np.percentile(d, 95)
    seuil = max(-50.0, haut - 28.0)
    actif = d > seuil
    t_pas = 0.01
    c = cfg["coupes"]
    # pauses (inactif) plus longues que pause_max_s
    seg, i, n = [], 0, len(actif)
    debut = None
    while i < n:
        if actif[i]:
            if debut is None:
                debut = i
            i += 1
            continue
        j = i
        while j < n and not actif[j]:
            j += 1
        if (j - i) * t_pas > c["pause_max_s"] or j == n:
            if debut is not None:
                seg.append((debut * t_pas, i * t_pas))
                debut = None
        i = j
    if debut is not None:
        seg.append((debut * t_pas, n * t_pas))
    m = c["marge_mot_s"]
    tot = len(y) / SR
    seg = [(max(0, a - m), min(tot, b + m)) for a, b in seg]
    # fusionner ce qui se chevauche après marges, retirer les bribes
    fus = []
    for a, b in seg:
        if fus and a <= fus[-1][1]:
            fus[-1] = (fus[-1][0], max(b, fus[-1][1]))
        else:
            fus.append((a, b))
    fps = cfg["format"]["fps"]
    cal = []
    for a, b in fus:
        a, b = round(a * fps) / fps, round(b * fps) / fps
        if b - a >= c["segment_min_s"]:
            cal.append((a, b))
    print(f"  seuil voix {seuil:.1f} dBFS, {len(cal)} segments gardés, "
          f"{sum(b - a for a, b in cal):.1f} s sur {tot:.1f} s")
    return cal


def expr_select(seg):
    return "+".join(f"gte(t,{a - 0.001:.3f})*lt(t,{b - 0.001:.3f})" for a, b in seg)


# ------------------------------------------------------------ 4. sous-titres
def couleur_ass(hexa, alpha=0):
    h = hexa.lstrip("#")
    return f"&H{alpha:02X}{h[4:6]}{h[2:4]}{h[0:2]}".upper()


def transcrire_mots(voix_wav, travail, seg):
    """Transcrit la voix AVANT coupe (whisper a besoin du contexte), puis recale chaque mot
    sur la timeline coupée. Les mots tombés dans une pause supprimée sont recollés au plan suivant."""
    w16 = travail / "voix16k.wav"
    run([FFMPEG, "-v", "error", "-y", "-i", voix_wav, "-af", "loudnorm=I=-18", "-ac", "1", "-ar", "16000", w16])
    run([WHISPER, "-m", MODELE, "-f", w16, "-l", "fr", "-ml", "1", "-sow", "-oj", "-of", travail / "mots", "-t", "8", "-np",
         "--prompt", "Bird Flight, jeu en réalité virtuelle : l'oiseau vole, plane, ramasse des vers, nourrit les oisillons au nid."])
    data = json.loads((travail / "mots.json").read_text(encoding="utf-8"))
    debuts, acc = [], 0.0
    for a, b in seg:
        debuts.append(acc); acc += b - a

    def recale(t):
        for (a, b), d in zip(seg, debuts):
            if t < a:
                return d  # dans une pause coupée -> début du plan suivant
            if t <= b:
                return d + (t - a)
        return None

    mots = []
    for s in data["transcription"]:
        txt = s["text"].strip().lstrip("-–— ").strip()
        if not txt or re.search(r"[\[\]\*\(\)♪]", txt):
            continue
        if re.fullmatch(r"[.,!?…;:]+", txt) and mots:  # ponctuation isolée -> mot précédent
            mots[-1] = (mots[-1][0], mots[-1][1], mots[-1][2] + txt)
            continue
        a, b = recale(s["offsets"]["from"] / 1000), recale(s["offsets"]["to"] / 1000)
        if a is None:
            continue
        mots.append((a, max(b if b is not None else a, a + 0.08), txt))
    return mots


def blocs_sous_titres(mots, cfg):
    st = cfg["sous_titres"]
    lmax, nl = st["car_par_ligne_max"], st["lignes_max"]
    blocs, cur = [], []

    def longueur(ws):
        return len(" ".join(w[2] for w in ws))

    for w in mots:
        if cur and (longueur(cur + [w]) > lmax * nl or w[0] - cur[-1][1] > 0.6):
            blocs.append(cur); cur = []
        cur.append(w)
        if re.search(r"[.!?…]$", w[2]):
            blocs.append(cur); cur = []
    if cur:
        blocs.append(cur)
    out = []
    for i, b in enumerate(blocs):
        # couper en lignes de lmax caractères max
        lignes, l = [], ""
        for w in b:
            cand = (l + " " + w[2]).strip()
            if len(cand) > lmax and l:
                lignes.append(l); l = w[2]
            else:
                l = cand
        lignes.append(l)
        debut, fin = b[0][0], b[-1][1]
        if i + 1 < len(blocs):
            fin = min(max(fin, debut + 0.5), blocs[i + 1][0][0])
        texte = "\\N".join(lignes[:nl])
        texte = texte[:1].upper() + texte[1:]
        # phrases fantômes classiques de whisper sur du bruit ou de la musique
        if re.search(r"amara|sous-titr|merci d'avoir regard|abonnez-vous|radio-canada", texte.replace("\\N", " "), re.I):
            continue
        if out and out[-1][2] == texte and debut - out[-1][1] < 1.0:
            # whisper répète parfois la même phrase : on fusionne
            out[-1] = (out[-1][0], fin, texte)
            continue
        out.append((debut, fin, texte))
    return out


def ecrire_ass(blocs, cfg, decalage, path):
    st = cfg["sous_titres"]
    W, H = cfg["format"]["largeur"], cfg["format"]["hauteur"]
    # Consolas : hauteur des majuscules ~0,64 em ; libass : Fontsize ~ 1,17 em (ascent+descent)
    maj = st["hauteur_majuscule_pct_largeur"] / 100 * W
    taille = round(maj / 0.64 * 1.17)
    marge = round(st["marge_bas_pct"] / 100 * H)

    def ts(t):
        t = max(0, t)
        return f"{int(t // 3600)}:{int(t % 3600 // 60):02d}:{t % 60:05.2f}"

    lignes = [
        "[Script Info]", "ScriptType: v4.00+", f"PlayResX: {W}", f"PlayResY: {H}", "WrapStyle: 2",
        "ScaledBorderAndShadow: yes", "",
        "[V4+ Styles]",
        "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, "
        "Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding",
        f"Style: ST,{st['police']},{taille},{couleur_ass(st['couleur'])},{couleur_ass(st['couleur'])},"
        f"{couleur_ass(st['contour'])},{couleur_ass(st['contour'], 0x60)},{-1 if st['gras'] else 0},0,0,0,100,100,0,0,1,"
        f"{st['epaisseur_contour_px']},{st['ombre_px']},2,60,60,{marge},1",
        "", "[Events]", "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text",
    ]
    for a, b, txt in blocs:
        lignes.append(f"Dialogue: 0,{ts(a + decalage)},{ts(b + decalage)},ST,,0,0,0,,{txt}")
    Path(path).write_text("\n".join(lignes) + "\n", encoding="utf-8")
    print(f"  sous-titres : {len(blocs)} blocs, Fontsize {taille}, marge basse {marge}px")


# ------------------------------------------------------------ 5. musique et bruitages
def generer_musique(bpm, dur, path):
    """Boucle douce à `bpm` : pad Am-F-C-G, basse, kick 1 et 3, snare 2 et 4, charleston en croches."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    beat = 60 / bpm
    out = np.zeros((n, 2), np.float32)
    accords = [[57, 60, 64], [53, 57, 60], [48, 52, 55], [55, 59, 62]]  # Am F C G (MIDI)
    f = lambda m: 440 * 2 ** ((m - 69) / 12)
    mesure = 4 * beat
    rng = np.random.default_rng(7)
    sos_pad = signal.butter(2, 1400, "low", fs=SR, output="sos")
    pad = np.zeros(n)
    basse = np.zeros(n)
    for k in range(int(dur / mesure) + 1):
        a = int(k * mesure * SR); b = min(n, int((k + 1) * mesure * SR))
        if a >= n:
            break
        tt = t[a:b] - t[a]
        env = np.minimum(1, tt / 0.4) * np.minimum(1, (mesure - tt) / 0.3)
        ac = accords[k % 4]
        for m in ac:
            ph = 2 * np.pi * f(m) * tt
            pad[a:b] += env * (np.sin(ph) + 0.3 * np.sin(2 * ph) + 0.15 * np.sin(3 * ph)) / 3
        for temps in (0, 2):
            s = a + int(temps * beat * SR); e = min(b, s + int(1.6 * beat * SR))
            if s < n:
                tb = t[s:e] - t[s]
                basse[s:e] += np.sin(2 * np.pi * f(ac[0] - 24) * tb) * np.exp(-tb * 2.2)
    pad = signal.sosfilt(sos_pad, pad)
    perc = np.zeros(n)
    sos_hat = signal.butter(2, 7000, "high", fs=SR, output="sos")
    sos_sn = signal.butter(2, [900, 5000], "band", fs=SR, output="sos")
    for k in range(int(dur / beat * 2) + 1):
        s = int(k * beat / 2 * SR)
        if s >= n:
            break
        temps = k // 2
        if k % 2 == 0 and temps % 2 == 0:  # kick
            L = int(0.3 * SR); tk = np.arange(min(L, n - s)) / SR
            fr = 50 + 70 * np.exp(-tk * 30)
            perc[s:s + len(tk)] += 0.9 * np.sin(2 * np.pi * np.cumsum(fr) / SR) * np.exp(-tk * 9)
        if k % 2 == 0 and temps % 2 == 1:  # snare
            L = int(0.18 * SR); ts_ = np.arange(min(L, n - s)) / SR
            perc[s:s + len(ts_)] += 0.35 * signal.sosfilt(sos_sn, rng.standard_normal(len(ts_))) * np.exp(-ts_ * 22)
        L = int(0.05 * SR); th = np.arange(min(L, n - s)) / SR  # charleston
        perc[s:s + len(th)] += (0.12 if k % 2 else 0.07) * signal.sosfilt(sos_hat, rng.standard_normal(len(th))) * np.exp(-th * 80)
    mono = 0.55 * pad + 0.45 * basse + perc
    g = np.minimum(1, t / 1.0) * np.minimum(1, (dur - t) / 2.0)
    mono *= g
    out[:, 0] = mono * 0.95 + 0.05 * np.roll(mono, 300)
    out[:, 1] = mono * 0.95 + 0.05 * np.roll(mono, 520)
    out /= np.abs(out).max() + 1e-9
    out *= 0.89
    sf.write(path, out, SR)


def generer_whoosh(path, d=0.7):
    rng = np.random.default_rng(3)
    n = int(d * SR); t = np.arange(n) / SR
    bruit = rng.standard_normal(n)
    # balayage : mélange progressif d'un bruit grave vers un bruit aigu
    grave = signal.sosfilt(signal.butter(2, [200, 900], "band", fs=SR, output="sos"), bruit)
    aigu = signal.sosfilt(signal.butter(2, [1500, 6000], "band", fs=SR, output="sos"), bruit)
    x = t / d
    w = (1 - x) * grave + x * aigu
    env = np.where(x < 0.65, (x / 0.65) ** 2, ((1 - x) / 0.35) ** 1.5)
    y = w * env
    y /= np.abs(y).max()
    pan = np.stack([y * (1 - 0.4 * x), y * (0.6 + 0.4 * x)], axis=1).astype(np.float32) * 0.9
    sf.write(path, pan, SR)


def mixer(voix, jeu, musique, whoosh_pos, whoosh, cfg, decalage, total, path):
    s = cfg["son"]
    n = int(total * SR)
    mix = np.zeros((n, 2), np.float32)

    def poser(sig, pos, gain_db):
        a = int(pos * SR); b = min(n, a + len(sig))
        if a < n:
            mix[a:b] += sig[: b - a] * 10 ** (gain_db / 20)

    pas = int(0.05 * SR)
    rv = rms_trames(voix.mean(axis=1), pas)
    actif = db(rv) > np.percentile(db(rv), 95) - 28
    voix_db = db(np.sqrt((rv[actif] ** 2).mean())) if actif.any() else -30
    # voix ramenée à environ voix_lufs_cible (RMS ~ LUFS pour la parole)
    g_voix = s["voix_lufs_cible"] - voix_db
    voix_db_apres = voix_db + g_voix
    poser(voix, decalage, g_voix)
    if jeu is not None and len(jeu):
        rj = rms_trames(jeu.mean(axis=1), pas)
        jeu_db = db(np.sqrt((rj ** 2).mean()))
        poser(jeu, decalage, voix_db_apres + s["jeu_sous_voix_db"] - jeu_db)
    # musique : RMS = voix + musique_sous_voix_db, puis ducking quand la voix parle
    m = musique[:n]
    if len(m) < n:
        m = np.pad(m, ((0, n - len(m)), (0, 0)))
    rm = rms_trames(m.mean(axis=1), pas)
    mus_db = db(np.sqrt((rm[rm > 1e-4] ** 2).mean()))
    g_mus = voix_db_apres + s["musique_sous_voix_db"] - mus_db
    act = np.zeros(n // pas + 1)
    a0 = int(decalage / 0.05)
    act[a0:a0 + len(actif)] = actif[: len(act) - a0]
    # enveloppe lissée (attaque 50 ms, relâche 300 ms)
    env = np.zeros_like(act); e = 0.0
    for i, v in enumerate(act):
        e = e + (v - e) * (1.0 if v > e else 0.17)
        env[i] = e
    duck = np.repeat(10 ** (-s["ducking_db"] * env / 20), pas)[:n]
    mix += (m * duck[:, None] * 10 ** (g_mus / 20)).astype(np.float32)
    for p in whoosh_pos:
        poser(whoosh, p, voix_db_apres + s["bruitages"]["whoosh_niveau_db"] - db(np.sqrt((whoosh ** 2).mean())))
    pk = np.abs(mix).max()
    if pk > 0.98:
        mix *= 0.98 / pk
    sf.write(path, mix, SR)
    print(f"  mix : voix {voix_db:.1f} -> {voix_db_apres:.1f} dBFS, musique {g_mus:+.1f} dB, ducking {s['ducking_db']} dB")


# ------------------------------------------------------------ cadrage et zooms
def zone_utile(src):
    r = subprocess.run([FFMPEG, "-hide_banner", "-i", src, "-vf", "cropdetect=limit=24:round=2:reset=0", "-f", "null", "-"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    vals = re.findall(r"crop=(\d+):(\d+):(\d+):(\d+)", r.stderr)
    if not vals:
        return None
    w, h, x, y = map(int, vals[-1])
    # retirer la barre de titre de la fenêtre capturée : lignes du haut uniformes (écart-type faible)
    import cv2
    cap = cv2.VideoCapture(str(src))
    n = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    def bande(moy, std):
        """Nb de lignes d'une barre d'interface au bord : lignes au profil quasi constant
        d'une image à l'autre, finies par un saut de luminance."""
        b = 0
        for r in range(1, int(len(moy) * 0.08)):
            if abs(moy[r] - moy[r - 1]) > 12 and std[:r].max() < 8:
                b = r
        return b

    hauts, bas = [], []
    profils = []
    for k in (0.15, 0.35, 0.55, 0.75, 0.95):
        cap.set(cv2.CAP_PROP_POS_FRAMES, int(n * k))
        ok, f = cap.read()
        if ok:
            profils.append(cv2.cvtColor(f[y:y + h, x:x + w], cv2.COLOR_BGR2GRAY).astype(np.float32).mean(axis=1))
    cap.release()
    if len(profils) >= 2:
        P = np.array(profils)
        std = P.std(axis=0)  # une barre d'interface ne change pas entre les images
        for p in P:
            hauts.append(bande(p, std))
            bas.append(bande(p[::-1], std[::-1]))
    haut = int(np.median(hauts)) if hauts else 0
    bas_ = int(np.median(bas)) if bas else 0
    haut = (haut + 3) // 2 * 2 if haut else 0
    bas_ = (bas_ + 3) // 2 * 2 if bas_ else 0
    if haut or bas_:
        print(f"  barres d'interface retirées : {haut}px en haut, {bas_}px en bas")
    return w, h - haut - bas_, x, y + haut


def centre_hud(src, zone):
    """Centre horizontal (fraction de la zone) de l'interface du jeu : texte blanc
    ('Nid : … m', 'Oisillons nourris') dans la moitié basse. None si introuvable."""
    import cv2
    w, h, x, y = zone
    cap = cv2.VideoCapture(str(src))
    n = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    centres = []
    for k in np.linspace(0.1, 0.9, 9):
        cap.set(cv2.CAP_PROP_POS_FRAMES, int(n * k))
        ok, f = cap.read()
        if not ok:
            continue
        hsv = cv2.cvtColor(f[y:y + h, x:x + w], cv2.COLOR_BGR2HSV)
        m = (hsv[..., 2] > 235) & (hsv[..., 1] < 25)
        m[: int(0.55 * h)] = False
        xs = np.nonzero(m)[1]
        if len(xs) > 200:
            a, b = np.percentile(xs, 5), np.percentile(xs, 95)
            if b - a < 0.35 * w:  # un bloc compact, pas un ciel blanc
                centres.append((a + b) / 2 / w)
    cap.release()
    return float(np.median(centres)) if len(centres) >= 3 else None


def expr_zoom(debuts, total, cfg):
    z = cfg["zooms"]
    if z["par_10s"] <= 0:
        return "1"
    ecart = 10 / z["par_10s"]
    termes, dernier = [], -1e9
    for i, a in enumerate(debuts):
        fin = debuts[i + 1] if i + 1 < len(debuts) else total
        if a - dernier >= ecart and fin - a >= 0.6:
            termes.append(f"between(t,{a:.3f},{fin - 0.001:.3f})*min(1,(t-{a:.3f})/{z['rampe_s']})")
            dernier = a
    print(f"  zooms : {len(termes)} sur {total:.1f} s ({len(termes) / total * 10:.2f} / 10 s)")
    if not termes:
        return "1"
    return f"1+{z['facteur'] - 1:.4f}*({'+'.join(termes)})"


# ------------------------------------------------------------ main
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rush")
    ap.add_argument("--debut", type=float, default=0)
    ap.add_argument("--fin", type=float)
    ap.add_argument("--sortie", required=True)
    ap.add_argument("--voix")
    ap.add_argument("--musique")
    ap.add_argument("--titre", default="Bird Flight")
    ap.add_argument("--sous-titre", default="May Lajnef & Maryne Comblat")
    ap.add_argument("--centre-x", type=float, help="centre horizontal du recadrage 9:16 (0-1) ; par défaut, suit l'interface du jeu")
    ap.add_argument("--style",default=str(RACINE / "references" / "style_birdflight.json"))
    a = ap.parse_args()

    cfg = json.loads(Path(a.style).read_text(encoding="utf-8"))
    W, H, FPS = cfg["format"]["largeur"], cfg["format"]["hauteur"], cfg["format"]["fps"]
    sortie = Path(a.sortie).resolve()
    travail = sortie.parent / "_travail" / sortie.stem
    travail.mkdir(parents=True, exist_ok=True)
    for police in ("segoeuil.ttf", "consola.ttf", "consolab.ttf"):
        shutil.copy(Path("C:/Windows/Fonts") / police, travail / police)
    env = dict(os.environ, PATH=str(BIN) + os.pathsep + os.environ["PATH"])

    print("1. extrait")
    fin = a.fin if a.fin is not None else duree(a.rush)
    src, src_wav = travail / "src.mp4", travail / "src.wav"
    run([FFMPEG, "-v", "error", "-y", "-ss", a.debut, "-to", fin, "-i", a.rush, "-an", "-vf", f"fps={FPS}",
         "-c:v", "libx264", "-crf", "14", "-preset", "veryfast", src])
    run([FFMPEG, "-v", "error", "-y", "-ss", a.debut, "-to", fin, "-i", a.rush, "-vn", "-ac", "2", "-ar", SR, src_wav])

    print("2. voix / jeu")
    if a.voix:
        voix_wav = travail / "voix.wav"
        run([FFMPEG, "-v", "error", "-y", "-i", a.voix, "-ac", "2", "-ar", SR, voix_wav])
        jeu_wav = src_wav
    else:
        voix_wav = travail / "demucs" / "htdemucs" / "src" / "vocals.wav"
        jeu_wav = travail / "demucs" / "htdemucs" / "src" / "no_vocals.wav"
        repere = travail / "demucs" / "extrait.txt"
        cle = f"{Path(a.rush).resolve()}|{a.debut}|{fin}"
        if not (voix_wav.exists() and repere.exists() and repere.read_text(encoding="utf-8") == cle):
            run([sys.executable, "-P", "-m", "demucs", "--two-stems=vocals", "-n", "htdemucs", "-o", travail / "demucs", src_wav], env=env)
            repere.write_text(cle, encoding="utf-8")

    print("3. pauses > %.2f s" % cfg["coupes"]["pause_max_s"])
    seg = segments_parole(voix_wav, cfg)
    if not seg:
        raise SystemExit("aucune parole détectée dans cet extrait")
    sel = expr_select(seg)
    (travail / "select_v.txt").write_text(f"select='{sel}',setpts=N/FRAME_RATE/TB", encoding="utf-8")
    (travail / "select_a.txt").write_text(f"aselect='{sel}',asetpts=N/SR/TB", encoding="utf-8")
    coupe_v = travail / "coupe.mp4"
    run([FFMPEG, "-v", "error", "-y", "-i", src, "-/vf", travail / "select_v.txt", "-c:v", "libx264", "-crf", "14", "-preset", "veryfast", coupe_v])
    coupe_voix, coupe_jeu = travail / "coupe_voix.wav", travail / "coupe_jeu.wav"
    run([FFMPEG, "-v", "error", "-y", "-i", voix_wav, "-/af", travail / "select_a.txt", "-ar", SR, coupe_voix])
    run([FFMPEG, "-v", "error", "-y", "-i", jeu_wav, "-/af", travail / "select_a.txt", "-ar", SR, coupe_jeu])
    d_coupe = duree(coupe_v)
    debuts, acc = [], 0.0
    for x, y in seg:
        debuts.append(acc); acc += y - x
    print(f"  {len(seg)} plans après coupe, {d_coupe:.1f} s (son {acc:.1f} s)")

    print("4. sous-titres")
    mots = transcrire_mots(voix_wav, travail, seg)
    blocs = blocs_sous_titres(mots, cfg)
    carton = cfg["carton"]["duree_s"] if a.titre else 0.0
    ecrire_ass(blocs, cfg, carton, travail / "st.ass")

    print("5. son")
    musique = travail / "musique.wav"
    total = carton + d_coupe
    if a.musique:
        run([FFMPEG, "-v", "error", "-y", "-stream_loop", "-1", "-i", a.musique, "-t", total, "-ac", "2", "-ar", SR, musique])
    else:
        generer_musique(cfg["son"]["bpm"], total, musique)
    generer_whoosh(travail / "whoosh.wav")
    whoosh_pos = [0.0] if (a.titre and cfg["son"]["bruitages"]["whoosh_cartons"]) else []
    mixer(lire_stereo(coupe_voix), lire_stereo(coupe_jeu), lire_stereo(musique), whoosh_pos,
          lire_stereo(travail / "whoosh.wav"), cfg, carton, total, travail / "mix.wav")

    print("6. image")
    zu = zone_utile(src)
    cw, ch, cx, cy = zu if zu else (1920, 1080, 0, 0)
    cad = cfg["cadrage"]
    bandeau = cad["mode"] == "bandeau_flou"
    # bandeau_flou : image du jeu en 4:5 au centre, fond = même plan flouté (sous-titres hors de l'interface)
    ratio = cad["ratio_image"] if bandeau else W / H
    MH = int(W / ratio) // 2 * 2 if bandeau else H
    if cw / ch > ratio:
        tw, th = int(ch * ratio) // 2 * 2, ch
    else:
        tw, th = cw, int(cw / ratio) // 2 * 2
    if a.centre_x is not None:
        fx = a.centre_x
        print(f"  centre du recadrage imposé : {fx:.2f}")
    else:
        fx = centre_hud(src, (cw, ch, cx, cy)) if cw > tw else None
        print(f"  interface du jeu centrée à {fx:.2f} de la largeur" if fx is not None else "  pas d'interface détectée : recadrage au centre")
        fx = 0.5 if fx is None else fx
    tx = cx + int(min(max(fx * cw - tw / 2, 0), cw - tw)) // 2 * 2
    ty = cy + (ch - th) // 2
    print(f"  zone utile {cw}x{ch}+{cx}+{cy} -> recadrage {tw}x{th}+{tx}+{ty}")
    Z = expr_zoom(debuts, d_coupe, cfg)
    c = cfg["carton"]
    # Segoe UI Light : majuscule = 0,75 em (mesuré sur le rendu : 0,70 donnait 71 px pour 66 visés)
    taille_titre = round(c["hauteur_majuscule_pct_largeur"] / 100 * W / 0.75)
    (travail / "titre.txt").write_text(a.titre or "", encoding="utf-8")
    (travail / "sous_titre.txt").write_text(a.sous_titre or "", encoding="utf-8")
    fd = c["fondu_texte_s"]
    alpha = f"if(lt(t,{fd}),t/{fd},if(gt(t,{carton - fd}),({carton}-t)/{fd},1))"
    fg = []
    zoome = (f"scale=w='2*trunc({W}*({Z})/2)':h='2*trunc({MH}*({Z})/2)':eval=frame:flags=lanczos,"
             f"crop={W}:{MH}:'(iw-{W})/2':'ih-{MH}'")  # zoom ancré en bas : l'interface du jeu reste entière
    if bandeau:
        fg.append(f"[0:v]crop={tw}:{th}:{tx}:{ty},split[img][fond0]")
        fg.append(f"[fond0]scale={W}:{H}:force_original_aspect_ratio=increase,crop={W}:{H},"
                  f"boxblur={cad['flou']}:2,eq=brightness={cad['assombrir']}:saturation=0.8[fond]")
        fg.append(f"[img]{zoome}[img2]")
        # l'image remonte juste assez pour laisser sous elle la marge basse + 2 lignes de sous-titres
        st = cfg["sous_titres"]
        taille_st = round(st["hauteur_majuscule_pct_largeur"] / 100 * W / 0.64 * 1.17)
        bande_bas = st["marge_bas_pct"] / 100 * H + st["lignes_max"] * taille_st * 1.1 + 30
        y_img = int(max(0, min((H - MH) // 2, H - MH - bande_bas))) // 2 * 2
        print(f"  mise en page : image {W}x{MH} à y={y_img}, bande basse {H - MH - y_img}px")
        fg.append(f"[fond][img2]overlay=0:{y_img},setsar=1,fps={FPS},format=yuv420p[main]")
    else:
        fg.append(f"[0:v]crop={tw}:{th}:{tx}:{ty},{zoome},setsar=1,fps={FPS},format=yuv420p[main]")
    if a.titre:
        fg.append(f"color=c=black:s={W}x{H}:r={FPS}:d={carton},"
                  f"drawtext=fontfile=segoeuil.ttf:textfile=titre.txt:fontsize={taille_titre}:fontcolor={c['couleur']}:"
                  f"x=(w-text_w)/2:y=(h/2)-text_h:alpha='{alpha}',"
                  f"drawtext=fontfile=segoeuil.ttf:textfile=sous_titre.txt:fontsize={round(taille_titre * 0.42)}:fontcolor={c['couleur']}:"
                  f"x=(w-text_w)/2:y=(h/2)+{round(taille_titre * 0.5)}:alpha='{alpha}',setsar=1,format=yuv420p[titre]")
        fg.append("[titre][main]concat=n=2:v=1:a=0[cat]")
    else:
        fg.append("[main]null[cat]")
    fd_noir = cfg["coupes"]["fondu_noir_s"]
    fg.append(f"[cat]subtitles=st.ass:fontsdir=.,fade=t=out:st={total - fd_noir:.3f}:d={fd_noir}[v]")
    # loudnorm en deux passes (mesure puis correction linéaire) pour tomber sur la cible
    cible = cfg["son"]["sortie_lufs"]
    r = subprocess.run([FFMPEG, "-hide_banner", "-i", travail / "mix.wav", "-af",
                        f"loudnorm=I={cible}:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace")
    mes = json.loads(r.stderr[r.stderr.rfind("{"):r.stderr.rfind("}") + 1])
    ln = (f"loudnorm=I={cible}:TP=-1.5:LRA=11:measured_I={mes['input_i']}:measured_TP={mes['input_tp']}:"
          f"measured_LRA={mes['input_lra']}:measured_thresh={mes['input_thresh']}:offset={mes['target_offset']}:linear=true")
    fg.append(f"[1:a]{ln},afade=t=out:st={total - fd_noir:.3f}:d={fd_noir},aresample={SR}[a]")
    (travail / "graphe.txt").write_text(";\n".join(fg), encoding="utf-8")
    sortie.parent.mkdir(parents=True, exist_ok=True)
    run([FFMPEG, "-v", "error", "-y", "-i", "coupe.mp4", "-i", "mix.wav", "-/filter_complex", "graphe.txt",
         "-map", "[v]", "-map", "[a]", "-c:v", "libx264", "-crf", "18", "-preset", "medium", "-pix_fmt", "yuv420p",
         "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", "-t", f"{total:.3f}", str(sortie)], cwd=travail)
    print(f"OK -> {sortie}  ({duree(str(sortie)):.1f} s)")


if __name__ == "__main__":
    main()
