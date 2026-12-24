#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/*
 * Outil temporaire : plan-séquence sur le toucan 3D (introduction, 171 s).
 * 0 à 133,9 s : mise en scène, décrite par des pistes de clés (altitude, cap, ralenti, ailes, caméra).
 * Après 133,9 s : rien n'est joué, la trajectoire reprend les formules d'XRBirdControllerV2 (mode Classique :
 * ApplyPoussee, Chuter, Planer, Turn) avec les valeurs lues dans la scène ; les ailes viennent des
 * clips du prefab, échantillonnés image par image. Tout est calculé avant le tournage.
 * Config en JSON dans SessionState "FilmeurToucan.config", puis mode Play.
 */
public class FilmeurToucan : MonoBehaviour
{
    [Serializable]
    public class Config
    {
        public string scenario = "sonde";          // sonde (reste en Play, on lance avec Lancer) | film
        public string nom = "toucan_intro", dossier = "", ffmpeg = "";
        public int graine = 1, pas = 1;            // pas > 1 : essai rapide, une image sur "pas"
        public int largeur = 1920, hauteur = 1080;
        public float duree = 171f, debut = 0f;
        public float ox = 0f, oy = 60f, oz = 0f, cap = 60f;   // départ et direction du vol
        public float echelle = 1.75f;              // comme ToucanAvatar
        public float fov = 40f, fovFin = 60f;
        public float sigXZ = 0.35f, sigY = 0.3f, sigCap = 0.9f;   // lissage de la caméra (s)
        // Pistes "t, valeur, t, valeur..." : raccord quintique entre deux clés (vitesse et accélération nulles aux clés)
        public float[] kVy, kRal, kCap, kPlane;    // m/s, facteur de ralenti, ° ajoutés au cap, part de la pose de plané
        public float[] kU;                         // tours d'aile depuis « aile haute », raccord monotone
        public float[] kL, kAz, kEl, kDx, kDy;     // cadre (m), azimut (°), élévation (°), décalage de la visée (m)
        public float tJeu = 133.9f, tT = 149.3f, tVirage = 154.5f, tFinVirage = 160.8f;
        public float[] tBatt = { 135.2f, 138.4f, 141.8f };
        public float bancVirage = 0.45f, balancement = 1.2f;
        public float tTete = 161.4f, tDansTete = 168.6f, seuilTete = 0.35f;
        public float oeilHaut = 0.14f, oeilAvant = 0.04f, regardFin = 6f;   // œil : comme ToucanAvatar ; ° sous l'horizon
        public float lumiere = 0f, porteeLumiere = 12f;
        public float rayonVers = 80f;
    }
    const string Cle = "FilmeurToucan.config", CleEtat = "FilmeurToucan.etat";
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static void Etat(string s) { SessionState.SetString(CleEtat, s); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Demarrer()
    {
        string j = SessionState.GetString(Cle, ""); if (j == "") return;
        SessionState.SetString(Cle, "");
        var c = JsonUtility.FromJson<Config>(j);
        UnityEngine.Random.InitState(c.graine);
        var g = new GameObject("FilmeurToucan"); DontDestroyOnLoad(g);
        g.AddComponent<FilmeurToucan>().cfg = c; Etat("démarré");
    }

    public Config cfg; Light appoint;
    XRBirdControllerV2 jeu;
    Transform toucan; SkinnedMeshRenderer peau; Mesh cuit; Transform[] os; Transform osTete;
    AnimationClip vol, plane;
    Vector3[] pA, pB, pF, pG; Quaternion[] rA, rB, rF, rG;
    int iG, iD; float phHaut, phBas, phExt; Vector3 centre;
    Camera cam; RenderTexture rt; System.Diagnostics.Process ff; Stream tuyau;
    readonly StringBuilder jrn = new StringBuilder();

    // Trajectoire précalculée, un pas toutes les 1/600 s
    const int SOUS = 20; float[] X, Y, VX, VY, S, PX, PZ, CAP, ROU; string[] PH;

    IEnumerator Start()
    {
        Time.captureFramerate = 30;
        jeu = FindAnyObjectByType<XRBirdControllerV2>();
        yield return new WaitForSeconds(1.5f);        // décor généré
        foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (m is XRBirdControllerV2 || m is VocalRayCasting || m is ToucanAvatar) m.enabled = false;
        foreach (var v in FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (v.name == "Toucan (corps visible)") v.gameObject.SetActive(false);
        Creer(); Analyser();
        if (cfg.scenario == "sonde") { Etat("sonde prête\n" + jrn); yield break; }
        yield return Film(); EditorApplication.isPlaying = false;
    }

    // Appelé en mode Play, avec une nouvelle configuration
    public void Lancer(string json) { cfg = JsonUtility.FromJson<Config>(json); jrn.Length = 0; StartCoroutine(Film()); }

    IEnumerator Film()
    {
        Etat("départ"); Time.captureFramerate = 30;
        Simuler(); Camera_(); Vers();
        yield return Filmer();
        Fermer(); Etat("fini\n" + jrn);
    }

    // Décor : une ligne par arbre ou rocher (centre et demi-tailles)
    public string Decor()
    {
        var sb = new StringBuilder(); var d = FindAnyObjectByType<DecorGenerate>().transform;
        foreach (Transform a in d) { var rs = a.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue; var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); sb.AppendLine(string.Format(C, "{0};{1:F2};{2:F2};{3:F2};{4:F2};{5:F2};{6:F2}", a.name, b.center.x, b.center.y, b.center.z, b.extents.x, b.extents.y, b.extents.z)); }
        return sb.ToString();
    }

    void Vers()
    {
        int nb = 0;
        foreach (var w in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (w.GetComponent<wormPropriety>() == null && w.name != "SuperWorm") continue;
            float m = 1e9f; for (int i = 0; i < PX.Length; i += 300) m = Mathf.Min(m, new Vector2(PX[i] - w.position.x, PZ[i] - w.position.z).magnitude);
            if (m < cfg.rayonVers) { nb++; foreach (var r in w.GetComponentsInChildren<Renderer>()) r.enabled = false; }
        }
        jrn.AppendLine("vers rendus invisibles : " + nb);
    }

    void Creer()
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetLib/Animal pack deluxe v2/Prefabs/Tucano_bird_v1.prefab");
        toucan = Instantiate(p, new Vector3(0f, 200f, 0f), Quaternion.identity).transform;
        toucan.name = "Toucan filmé"; toucan.localScale = Vector3.one * cfg.echelle;
        var a = toucan.GetComponentInChildren<Animator>();
        foreach (var c in a.runtimeAnimatorController.animationClips)
        { if (c.name == "Tucano_bird_fly") vol = c; if (c.name == "Tucano_bird_fly_idle") plane = c; }
        a.enabled = false;
        foreach (var c in toucan.GetComponentsInChildren<Collider>()) c.enabled = false;
        peau = toucan.GetComponentInChildren<SkinnedMeshRenderer>(); peau.updateWhenOffscreen = true; peau.quality = SkinQuality.Bone4;
        cuit = new Mesh(); os = toucan.GetComponentsInChildren<Transform>(true);
        foreach (var o in os) if (o.name.Contains("Head3212")) osTete = o;
        pA = new Vector3[os.Length]; pB = new Vector3[os.Length]; pF = new Vector3[os.Length]; pG = new Vector3[os.Length];
        rA = new Quaternion[os.Length]; rB = new Quaternion[os.Length]; rF = new Quaternion[os.Length]; rG = new Quaternion[os.Length];
    }

    void Echantillon(AnimationClip c, float phase, Vector3[] p, Quaternion[] r)
    {
        c.SampleAnimation(toucan.gameObject, Mathf.Repeat(phase, 1f) * c.length);
        for (int i = 1; i < os.Length; i++) { p[i] = os[i].localPosition; r[i] = os[i].localRotation; }
    }
    void Poser(Vector3[] p, Quaternion[] r) { for (int i = 1; i < os.Length; i++) { os[i].localPosition = p[i]; os[i].localRotation = r[i]; } }
    void Melanger(float k) { for (int i = 1; i < os.Length; i++) { os[i].localPosition = Vector3.Lerp(pA[i], pG[i], k); os[i].localRotation = Quaternion.Slerp(rA[i], rG[i], k); } }

    List<Vector3> sommets = new List<Vector3>();
    void Cuire() { peau.BakeMesh(cuit, true); cuit.GetVertices(sommets); }
    Vector3 Sommet(int i) { return peau.transform.TransformPoint(sommets[i]); }
    Vector3 Local(int i) { return toucan.InverseTransformPoint(Sommet(i)); }

    // Pose de plané la plus étendue, puis phases où l'aile est la plus haute et la plus basse
    void Analyser()
    {
        Vector3 pos0 = toucan.position; float mieux = -1f, amp0 = 1e9f, amp1 = -1e9f;
        for (int k = 0; k < 40; k++)
        {
            Echantillon(plane, k / 40f, pB, rB); Cuire();
            float g = 0f, d = 0f; int a = 0, b = 0;
            for (int i = 0; i < sommets.Count; i++) { float x = Local(i).x; if (x < g) { g = x; a = i; } if (x > d) { d = x; b = i; } }
            float y = (Local(a).y + Local(b).y) * 0.5f; amp0 = Mathf.Min(amp0, y); amp1 = Mathf.Max(amp1, y);
            if (d - g > mieux) { mieux = d - g; phExt = k / 40f; iG = a; iD = b; Array.Copy(pB, pF, pB.Length); Array.Copy(rB, rF, rB.Length); }
        }
        jrn.AppendLine(string.Format(C, "fly idle : envergure max {0:F3} (x{1}) à la phase {2:F2}, bout d'aile de y={3:F3} à {4:F3}", mieux, cfg.echelle, phExt, amp0, amp1));
        float h = -1e9f, l = 1e9f; var sb = new StringBuilder("fly, y des bouts : ");
        for (int k = 0; k < 40; k++)
        {
            Echantillon(vol, k / 40f, pB, rB); Cuire(); float y = (Local(iG).y + Local(iD).y) * 0.5f;
            sb.Append(y.ToString("F2", C) + " "); if (y > h) { h = y; phHaut = k / 40f; } if (y < l) { l = y; phBas = k / 40f; }
        }
        jrn.AppendLine(sb.ToString()); jrn.AppendLine(string.Format(C, "aile haute phase {0:F3}, basse phase {1:F3}", phHaut, phBas));
        Poser(pF, rF); Cuire();
        // Centre du corps : milieu des sommets proches de l'axe, sans bec ni queue
        Vector3 mn = Vector3.one * 1e9f, mx = -mn; float zmin = 1e9f, zmax = -1e9f;
        for (int i = 0; i < sommets.Count; i++) { Vector3 q = Local(i); zmin = Mathf.Min(zmin, q.z); zmax = Mathf.Max(zmax, q.z); }
        Vector3 t = toucan.InverseTransformPoint(osTete.position);
        Transform cage = osTete; foreach (var o in os) if (o.name.Contains("Ribcage")) cage = o;
        Transform bassin = osTete; foreach (var o in os) if (o.name.Contains("Pelvis")) bassin = o;
        centre = (toucan.InverseTransformPoint(cage.position) + toucan.InverseTransformPoint(bassin.position)) * 0.5f; centre.x = 0f;
        jrn.AppendLine(string.Format(C, "longueur {0:F3} (z {1:F2} à {2:F2}), centre {3}, tete {4}, sommets {5}, os cage {6}", (zmax - zmin) * cfg.echelle, zmin, zmax, centre.ToString("F3"), t.ToString("F3"), sommets.Count, cage.name));
    }

    static float Lisse(float a, float b, float t) { float k = Mathf.Clamp01((t - a) / (b - a)); return k * k * (3f - 2f * k); }

    static float Quint(float a, float b, float t) { float k = Mathf.Clamp01((t - a) / (b - a)); return k * k * k * (k * (6f * k - 15f) + 10f); }
    static float Piste(float[] p, float t)
    {
        int n = p.Length; if (t <= p[0]) return p[1]; if (t >= p[n - 2]) return p[n - 1];
        int i = 0; while (t > p[i + 2]) i += 2;
        return Mathf.Lerp(p[i + 1], p[i + 3], Quint(p[i], p[i + 2], t));
    }
    // Interpolation cubique monotone (Fritsch-Carlson) : la phase des ailes ne recule jamais
    static float Pente(float[] p, int i)
    {
        int n = p.Length / 2; Func<int, float> d = j => (p[2 * j + 3] - p[2 * j + 1]) / (p[2 * j + 2] - p[2 * j]);
        if (i == 0) return d(0); if (i == n - 1) return d(n - 2);
        float a = d(i - 1), b = d(i); return a * b <= 0f ? 0f : 2f * a * b / (a + b);
    }
    static float Monotone(float[] p, float t)
    {
        int n = p.Length; if (t <= p[0]) return p[1]; if (t >= p[n - 2]) return p[n - 1];
        int i = 0; while (t > p[i + 2]) i += 2;
        float h = p[i + 2] - p[i], s = (t - p[i]) / h, s2 = s * s, s3 = s2 * s;
        return (2 * s3 - 3 * s2 + 1) * p[i + 1] + (s3 - 2 * s2 + s) * h * Pente(p, i / 2) + (-2 * s3 + 3 * s2) * p[i + 3] + (s3 - s2) * h * Pente(p, i / 2 + 1);
    }

    static readonly float[] DebutPh = { 0f, 2.8f, 4.3f, 5.6f, 19.1f, 30.3f, 35.2f, 43f, 60.6f, 81.8f, 103f, 110.2f, 133.9f, 141.8f, 149.3f, 154.5f, 160.8f };
    static readonly string[] NomPh = { "envol", "ample", "virage_serre", "plane", "abaisse", "remonte", "descente", "corps", "humain", "forces", "essai_ancien", "battements_lents", "jeu_battements", "jeu_chute", "jeu_plane", "jeu_virage", "fin" };

    void Simuler()
    {
        int n = Mathf.RoundToInt((cfg.duree + 5f) * 30f) * SOUS; float dt0 = 1f / (30f * SOUS);
        X = new float[n]; Y = new float[n]; VX = new float[n]; VY = new float[n]; S = new float[n]; PX = new float[n]; PZ = new float[n]; CAP = new float[n]; ROU = new float[n]; PH = new string[n];
        double x = 0, y = 0, px = cfg.ox, pz = cfg.oz; float vx = jeu.vitessePlane, vy = 0f, cap = cfg.cap, cap0 = cfg.cap, pousse = 0f; int batt = 0, iJeu = Mathf.RoundToInt(cfg.tJeu * 30f * SOUS), pas = Mathf.RoundToInt(Time.fixedDeltaTime * 30f * SOUS);
        jrn.AppendLine("modèle du jeu : un pas de " + (pas * dt0).ToString("F4", C) + " s, comme FixedUpdate");
        for (int i = 0; i < n; i++)
        {
            float t = i * dt0, dt = dt0; bool libre = t < cfg.tJeu - 1e-4f;
            if (libre) { S[i] = Piste(cfg.kRal, t); vx = jeu.vitessePlane; vy = Piste(cfg.kVy, t); cap = cap0 = cfg.cap + Piste(cfg.kCap, t); dt *= S[i]; }
            else S[i] = 1f;
            if (!libre && (i - iJeu) % pas == 0)
            {   // un pas de XRBirdControllerV2.FixedUpdate, F = 1
                dt = Time.fixedDeltaTime; cap0 = cap;
                if (batt < cfg.tBatt.Length && t >= cfg.tBatt[batt] - 1e-4f) { pousse = 1f; batt++; }
                bool enT = batt == 0 || t >= cfg.tT - 1e-4f, p = pousse > 1e-5f;
                if (p)
                {   // ApplyPoussee
                    vy += jeu.volHautForce * dt; vx += jeu.volAvantForce * dt; if (jeu.vitesseMonteeMax > 0f) vy = Mathf.Min(vy, jeu.vitesseMonteeMax);
                    pousse = Mathf.MoveTowards(pousse, 0f, dt / jeu.pousseeDuree);
                }
                if (enT && !p) { vx = Mathf.MoveTowards(vx, jeu.vitessePlane, jeu.accelPlane * dt); vy = Mathf.MoveTowards(vy, -jeu.vitesseChutePlane, jeu.gravite * dt); }   // Planer
                else { vy = Mathf.Max(vy - jeu.gravite * dt, -jeu.vitesseChuteMax); vx *= Mathf.Clamp01(1f - jeu.freinageAvant * dt); }   // Chuter
                vx = Mathf.Min(vx, jeu.maxAvantVitesse);
                if (t >= cfg.tVirage - 1e-4f && t < cfg.tFinVirage - 1e-4f) cap += jeu.maxDegreeTourner * dt;   // Turn, tourne = 1
                dt = dt0;
            }
            X[i] = (float)x; Y[i] = (float)y; VX[i] = vx; VY[i] = vy; PX[i] = (float)px; PZ[i] = (float)pz; CAP[i] = libre ? cap : Mathf.Lerp(cap0, cap, (i - iJeu) % pas / (float)pas);
            int f = 0; while (f + 1 < DebutPh.Length && t >= DebutPh[f + 1] - 1e-4f) f++; PH[i] = NomPh[f];
            x += vx * dt; y += vy * dt; px += Math.Sin(cap * Math.PI / 180) * vx * dt; pz += Math.Cos(cap * Math.PI / 180) * vx * dt;
        }
        // Roulis de mise en scène : inclinaison dans le virage serré, léger balancement en plané ; nul dans le modèle du jeu
        for (int i = 0; i < n; i++)
        {
            float t = i * dt0; if (t >= cfg.tJeu) break; int a = Mathf.Max(0, i - 6), b = Mathf.Min(n - 1, i + 6);
            float r = 0f, w = 0f; for (int q = -8; q <= 8; q++) { int c = Mathf.Clamp(i + q * 15, 6, n - 7); float k = Mathf.Exp(-0.5f * q * q / 16f); r += k * (CAP[c + 6] - CAP[c - 6]) / (12f * dt0); w += k; }
            ROU[i] = -cfg.bancVirage * r / w * (t < 12f ? 1f : 0f) + cfg.balancement * Piste(cfg.kPlane, t) * Mathf.Sin(t * 1.15f) * Quint(6f, 9f, t) * (1f - Quint(cfg.tJeu - 3f, cfg.tJeu - 0.2f, t));
        }
    }

    float LisseG(float[] v, float t, float sig)
    {
        float s = 0f, w = 0f; float dt0 = 1f / (30f * SOUS);
        for (float u = -3f * sig; u <= 3f * sig; u += sig / 20f)
        {
            float k = Mathf.Exp(-0.5f * u * u / (sig * sig)), q = (t + u) / dt0; int i = Mathf.FloorToInt(q); float val;
            if (i < 0) val = v[0] + (v[1] - v[0]) * q; else val = Mathf.Lerp(v[i], v[i + 1], q - i);
            s += k * val; w += k;
        }
        return s / w;
    }

    int Ind(float t) { return Mathf.Clamp(Mathf.RoundToInt(t * 30f * SOUS), 0, X.Length - 1); }
    Vector3 DirA(int i) { return Quaternion.Euler(0f, CAP[i], 0f) * Vector3.forward; }
    Vector3 Monde(int i) { return new Vector3(PX[i], cfg.oy + Y[i], PZ[i]); }

    void Ailes(float t)
    {
        // u : tours depuis « aile haute » ; k : part de la pose de plané, qui respire légèrement
        float u, k, souffle = 0.03f * Mathf.Sin(t * 1.7f) * Quint(6f, 8f, t) * (1f - Quint(cfg.tTete - 2f, cfg.tTete, t));
        Echantillon(plane, phExt + souffle, pG, rG);
        if (t < cfg.tJeu) { u = Monotone(cfg.kU, t); k = Piste(cfg.kPlane, t); }
        else
        {
            u = 0f; k = 1f;
            for (int b = 0; b < cfg.tBatt.Length; b++)
            {
                float q = t - cfg.tBatt[b]; if (q < -0.35f) break;
                if (q < 0f) { u = 0f; k = 1f - Lisse(-0.35f, 0f, q); }
                else { u = Mathf.Min(q / vol.length, 1f); k = Lisse(vol.length - 0.08f, vol.length + 0.45f, q); }
            }
        }
        Echantillon(vol, phHaut + u, pA, rA); Melanger(k);
    }

    float tangage; int decor; Vector3 ici, avant; bool visible = true;
    void Placer(float t)
    {
        int i = Ind(t);
        Ailes(t);
        float g = 0f, gw = 0f; for (int q = -12; q <= 12; q++) { int j = Mathf.Clamp(i + q * 15, 0, VX.Length - 1); float w = Mathf.Exp(-0.5f * q * q / 30f); g += w * Mathf.Atan2(VY[j], VX[j]) * Mathf.Rad2Deg; gw += w; }
        tangage = 0.45f * g / gw;
        Vector3 p = Monde(i); ici = p; avant = DirA(i);
        toucan.rotation = Quaternion.LookRotation(avant) * Quaternion.Euler(-tangage, 0f, ROU[i]);
        toucan.position = p - toucan.rotation * (centre * cfg.echelle);
        float cadre = Piste(cfg.kL, t), azi = Piste(cfg.kAz, t), ele = Piste(cfg.kEl, t), dist = cadre * 0.5f / (Mathf.Tan(cfg.fov * 0.5f * Mathf.Deg2Rad) * cfg.largeur / cfg.hauteur);
        // Le virage du jeu se fait devant une caméra qui ne tourne pas : 252° à droite, l'oiseau finit de dos
        float capCam = t < cfg.tVirage - 4f ? LisseG(CAP, t, cfg.sigCap) : CAP[Ind(cfg.tVirage)];
        Quaternion regard = Quaternion.Euler(ele, capCam - 90f - azi, 0f);
        Vector3 lisse = new Vector3(LisseG(PX, t, cfg.sigXZ), cfg.oy + LisseG(Y, t, cfg.sigY), LisseG(PZ, t, cfg.sigXZ));
        Vector3 vise = lisse + regard * Vector3.right * Piste(cfg.kDx, t) + Vector3.up * Piste(cfg.kDy, t);
        Vector3 pos = vise - regard * Vector3.forward * dist;
        // Fin : la caméra rejoint la tête
        float r = Quint(cfg.tTete, cfg.tDansTete, t); visible = true; cam.fieldOfView = cfg.fov;
        if (r > 0f)
        {
            Vector3 oeil = osTete.position + avant * cfg.oeilAvant + Vector3.up * cfg.oeilHaut;
            float reste = (Mathf.Exp(3f * (1f - r)) - 1f) / (Mathf.Exp(3f) - 1f);     // approche à vitesse apparente régulière
            pos = oeil + (pos - oeil) * reste; regard = Quaternion.Slerp(regard, Quaternion.LookRotation(avant) * Quaternion.Euler(cfg.regardFin, 0f, 0f), r);
            cam.fieldOfView = Mathf.Lerp(cfg.fov, cfg.fovFin, Quint(cfg.tTete + 1.5f, cfg.tDansTete, t));
            visible = (pos - oeil).magnitude > cfg.seuilTete;
        }
        peau.enabled = visible;
        cam.transform.SetPositionAndRotation(pos, regard);
        if (appoint != null) appoint.transform.position = p + (pos - p).normalized * 3f + Vector3.up * 1.6f;
        var tc = new HashSet<string>();
        foreach (var c in Physics.OverlapSphere(p, 1.6f, ~0, QueryTriggerInteraction.Ignore)) tc.Add("oiseau/" + c.name);
        foreach (var c in Physics.OverlapCapsule(p, pos, 0.8f, ~0, QueryTriggerInteraction.Ignore)) tc.Add("vue/" + c.name);
        if (tc.Count > 0) { decor++; foreach (var q in tc) jrn.AppendLine(t.ToString("F2", C) + " " + q); }
    }

    void Camera_()
    {
        if (cam != null) Destroy(cam.gameObject);
        var orig = Camera.main;
        foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.enabled = false;
        cam = new GameObject("Camera toucan").AddComponent<Camera>();
        cam.fieldOfView = cfg.fov; cam.nearClipPlane = 0.05f; cam.farClipPlane = 1500f; cam.clearFlags = CameraClearFlags.Skybox; cam.stereoTargetEye = StereoTargetEyeMask.None;
        var d = cam.GetUniversalAdditionalCameraData(); d.allowXRRendering = false; d.renderShadows = true; d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        if (orig != null) { var o = orig.GetUniversalAdditionalCameraData(); d.renderPostProcessing = o.renderPostProcessing; d.volumeLayerMask = o.volumeLayerMask; cam.cullingMask = orig.cullingMask; }
        rt = new RenderTexture(cfg.largeur, cfg.hauteur, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; rt.Create();
        cam.targetTexture = rt; cam.aspect = (float)cfg.largeur / cfg.hauteur;
        if (appoint != null) Destroy(appoint.gameObject);
        if (cfg.lumiere > 0f) { appoint = new GameObject("Appoint toucan").AddComponent<Light>(); appoint.type = LightType.Point; appoint.range = cfg.porteeLumiere; appoint.intensity = cfg.lumiere; appoint.shadows = LightShadows.None; }
    }

    string Px(Vector3 w) { Vector3 v = cam.WorldToViewportPoint(w); return string.Format(C, "{0:F1};{1:F1}", v.x * cfg.largeur, (1f - v.y) * cfg.hauteur); }

    string Ligne(int img)
    {
        float t = img / 30f; int i = Ind(t); Vector3 p = ici;
        Cuire(); Vector3 g = Sommet(iG), d = Sommet(iD);
        return string.Format(C, "{0:F4};{1:F4};{2:F4};{3:F4};{4:F4};{5:F4};{6:F4};{7:F4};{8:F4};{9};", t, p.x, p.y, p.z, VX[i], VY[i], X[i], Y[i], S[i], PH[i])
            + Px(p) + ";" + Px(g) + ";" + Px(d) + ";" + Px(osTete.position) + ";" + Px(p + avant) + ";" + Px(p + Vector3.up)
            + string.Format(C, ";{0:F4};{1:F4};{2:F2};{3:F3};{4:F2};{5:F4};{6:F4};{7:F4};{8:F3};{9:F2};{10:F3};{11}", (g - p).y, (d - p).y, tangage, CAP[i], ROU[i], cam.transform.position.x, cam.transform.position.y, cam.transform.position.z, cam.transform.eulerAngles.y, cam.transform.eulerAngles.x, cam.fieldOfView, visible ? 1 : 0);
    }

    IEnumerator Filmer()
    {
        Directory.CreateDirectory(cfg.dossier);
        var tex = new Texture2D(cfg.largeur, cfg.hauteur, TextureFormat.RGBA32, false); var tampon = new byte[cfg.largeur * cfg.hauteur * 4];
        var csv = new StringBuilder("t;x;y;z;vx;vy;dist_x;dist_y;ralenti;phase;corps_px;corps_py;aileG_px;aileG_py;aileD_px;aileD_py;tete_px;tete_py;axeX_px;axeX_py;axeY_px;axeY_py;aileG_dy;aileD_dy;tangage;cap;roulis;cam_x;cam_y;cam_z;cam_cap;cam_pente;fov;visible\n");
        int n = Mathf.RoundToInt(cfg.duree * 30f), i0 = Mathf.RoundToInt(cfg.debut * 30f);
        var info = new System.Diagnostics.ProcessStartInfo(cfg.ffmpeg, "-v error -nostats -y -f rawvideo -pix_fmt rgba -s " + cfg.largeur + "x" + cfg.hauteur + " -r " + (30f / cfg.pas).ToString(C)
            + " -i - -vf vflip,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -preset veryfast -crf 15 -threads 4 -g 30 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -movflags +faststart \"" + Path.Combine(cfg.dossier, cfg.nom + ".mp4") + "\"")
        { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
        ff = System.Diagnostics.Process.Start(info); tuyau = ff.StandardInput.BaseStream;
        var fin = new WaitForEndOfFrame();
        for (int k = 0; k < 20; k++) { Placer(cfg.debut); yield return fin; }
        decor = 0;
        for (int i = i0; i < n; i += cfg.pas)
        {
            Placer(i / 30f); csv.AppendLine(Ligne(i));
            yield return null; yield return fin;     // l'image rendue est celle de cette pose
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, cfg.largeur, cfg.hauteur), 0, 0, false); RenderTexture.active = null;
            tex.GetRawTextureData<byte>().CopyTo(tampon); tuyau.Write(tampon, 0, tampon.Length);
            if (i % 10 == 0) Etat("image " + i + "/" + n);
        }
        File.WriteAllText(Path.Combine(cfg.dossier, cfg.nom + ".csv"), csv.ToString());
        jrn.AppendLine("images avec un décor à moins de 0,9 m de l'oiseau ou devant la caméra : " + decor);
    }

    void Fermer() { if (tuyau != null) { try { tuyau.Close(); ff.WaitForExit(60000); } catch (Exception) { } tuyau = null; } if (cam != null) cam.targetTexture = null; if (rt != null) { rt.Release(); rt = null; } Time.captureFramerate = 0; }
    void OnDestroy() { Fermer(); Time.captureFramerate = 0; }
}
#endif
