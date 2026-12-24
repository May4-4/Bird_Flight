#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Windows.Speech;

/*
 * Outil temporaire : joue Bird Flight sans casque et filme (voir la fiche testeur-filmeur).
 * Il ne remplace que les ENTRÉES : pose de la tête et des mains, mot « Hi » reconnu.
 * Vol, rayon, capture, score, viseur et sons viennent du code du jeu.
 *
 * Partie continue (scenario "continu") :
 *  1. "fantome": true  -> vol sans décor, écrit points.txt (repère local) ;
 *  2. scenario "placer" -> cherche ox, oz, cap où ce vol ne touche aucun décor (placements.txt) ;
 *  3. "fantome": false -> partie réelle. Réglages et points de la prise livrée : partie_continue.json.
 */
[DefaultExecutionOrder(-5000)]
public class TesteurFilmeur : MonoBehaviour
{
    [Serializable]
    public class Config
    {
        public string scenario = "sonde";      // sonde | ver | partie
        public string nom = "essai";
        public string dossier = "";            // sortie (hors Assets)
        public string ffmpeg = "";
        public int graine = 1;
        public bool filmer = true;
        public float dureeMax = 26f;           // s filmées au plus
        public float departFilm = 52f;         // ver : distance à l'atterrissage au début du film (m)
        public float arret = 3.6f;             // distance oeil-ver visée à l'arrêt (m)
        public float instantHi = 12f;          // ver : temps film du « Hi »
        public bool sansMalade = false;        // sickChance = 0 avant la génération
        public int indiceVer = -1;             // -1 : choix automatique
        public float azimut = -1f;
        public float altDepart = 9f;
        public float reculDepart = 25f;
        // continu : une partie entière écrite dans un repère local, posé sur le terrain par (ox, oz, cap)
        public bool fantome = false;           // répétition sans décor, pour mesurer la trajectoire
        public float ox = 0f, oz = 0f, cap = 0f, altFilm = 77f;
        public int graineFilm = 1;             // hasard fixé juste avant le film
        public float arretA = 2.4f, arretB = 2.8f, arretS = 9f;
        public float lx = 0f, lz = 0f;         // point de pose visé devant le super ver (0 : suivre le ver)
        public float sx = 0f, sz = 0f;         // décalage du départ du super ver (m, repère local)
        public string trace = "";              // placer : trace de la répétition fantôme
        public int largeur = 1920, hauteur = 1080;
        public float loinX = 0f, loinZ = 150f; // partie : point où prendre de la hauteur avant le retour au nid
    }

    const string Cle = "TesteurFilmeur.config";
    const string CleEtat = "TesteurFilmeur.etat";
    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Demarrer()
    {
        string j = SessionState.GetString(Cle, "");
        if (j == "") return;
        SessionState.SetString(Cle, "");
        var cfg = JsonUtility.FromJson<Config>(j);
        UnityEngine.Random.InitState(cfg.graine);
        if (cfg.sansMalade)
            foreach (var g in Resources.FindObjectsOfTypeAll<WormGenerator>())
                if (g.gameObject.scene.IsValid()) g.sickChance = 0f;
        if (cfg.scenario == "continu" || cfg.scenario == "placer") GelerSuperVer();
        var go = new GameObject("TesteurFilmeur");
        DontDestroyOnLoad(go);
        go.AddComponent<TesteurFilmeur>().cfg = cfg;
        Etat("démarré");
    }

    static void Etat(string s) => SessionState.SetString(CleEtat, s);

    public Config cfg;
    XRBirdControllerV2 oiseau;
    VocalRayCasting voix;
    GameManager gm;
    Rigidbody rb;
    Transform rig, tete, mainG, mainD;
    Camera cam;

    // ---------- Joueuse (repère du rig) ----------
    const float HTete = 1.2f, YBras = 0.98f, XBras = 0.62f;
    float lacetTete, tangageTete, vLacet, vTangage;
    Vector3 pG, pD, vG, vD;
    float battT = -1f;            // temps dans le battement (-1 : aucun)
    float dernierBatt = -10f;
    bool replie; float tReplie = -10f;
    float inclinaison;            // m : écart de hauteur voulu entre les mains (gauche - droite)

    // ---------- Pilote ----------
    enum Vol { Pose, Croisiere, Finale }
    Vol vol = Vol.Pose;
    Vector3 but; float altBut;
    float altSol = 0f;
    bool interdireBattre;
    Func<Vector3> regard;         // null : regarder devant
    float tangageLibre = -7f, lacetLibre = 0f;
    float virageForce = 0f;       // exploration : -1..1

    // ---------- Film ----------
    bool filme; int image; float T => image / 30f;
    RenderTexture rt; Texture2D tex; byte[] tampon;
    System.Diagnostics.Process ff; Stream tuyau;
    FileStream wav; long echantillons;
    readonly List<string> evts = new List<string>();
    readonly StringBuilder trace = new StringBuilder("t;x;y;z;vx;vy;vz;cap;tangageTete;sol;plane;score;nourris;viseur;ditRayon;maladie;svx;svz;svCap\n");
    int dernierScore, derniersNourris; bool dernierViseur; bool[] sonsJoues = new bool[16];
    AudioSource[] sons;
    int hiEnvoyes, hiEntendus;
    bool fini;

    void Awake()
    {
        Application.logMessageReceived += SurLog;
        Time.captureFramerate = 30;
    }

    void OnDestroy()
    {
        Application.logMessageReceived -= SurLog;
        Fermer();
        Time.captureFramerate = 0;
    }

    void SurLog(string m, string pile, LogType type)
    {
        if (m.StartsWith("Commande :")) hiEntendus++;
        if (type == LogType.Error || type == LogType.Exception) Evt("erreur", m);
        else if (m.StartsWith("Commande") || m.StartsWith("touche") || m.StartsWith("[Score]") || m.Contains("lancé") || m.StartsWith("nourir") || m.StartsWith("le ver") || m.StartsWith("[Génération]") || m.StartsWith("[Scène]"))
            Evt("log", m);
    }

    void Evt(string nom, string val)
    {
        evts.Add("{\"t\": " + (filme ? T.ToString("F3", C) : "null") + ", \"tJeu\": " + Time.time.ToString("F3", C) + ", \"evt\": \"" + nom + "\", \"detail\": \"" + val.Replace("\\", "/").Replace("\"", "'").Replace("\r", "").Replace("\n", " ") + "\"}");
    }

    IEnumerator Start()
    {
        oiseau = FindAnyObjectByType<XRBirdControllerV2>();
        voix = FindAnyObjectByType<VocalRayCasting>();
        gm = FindAnyObjectByType<GameManager>();
        rb = oiseau.GetComponent<Rigidbody>(); rig = oiseau.transform;
        tete = oiseau.teteControl; mainG = oiseau.aileGaucheControl; mainD = oiseau.aileDroiteControl;
        cam = tete.GetComponent<Camera>();
        sons = gm.GetComponents<AudioSource>();
        CouperSuivi();
        PoserInitiale();
        yield return new WaitForSeconds(1.2f);   // le jeu se calibre à 0,5 s
        Evt("reglage", "graine " + cfg.graine + ", sansMalade " + cfg.sansMalade + ", fov " + cam.fieldOfView);
        IEnumerator s = cfg.scenario == "continu" ? ScenarioContinu() : cfg.scenario == "placer" ? Placer() : cfg.scenario == "ver" ? ScenarioVer() : cfg.scenario == "noter" ? Noter() : cfg.scenario == "partie" ? ScenarioPartie() : Sonde();
        yield return StartCoroutine(s);
        Terminer();
    }

    // Sans casque, le simulateur XR et les TrackedPoseDriver réécriraient la pose
    void CouperSuivi()
    {
        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            string n = mb.GetType().Name;
            if (n == "TrackedPoseDriver") mb.enabled = false;
            if (n.Contains("Simulator")) mb.transform.root.gameObject.SetActive(false);
        }
    }

    void PoserInitiale()
    {
        pG = new Vector3(-XBras, YBras, 0.15f); pD = new Vector3(XBras, YBras, 0.15f);
        tete.localPosition = new Vector3(0f, HTete, 0f);
        tete.localRotation = Quaternion.identity;
        mainG.localPosition = pG; mainD.localPosition = pD;
        mainG.localRotation = mainD.localRotation = Quaternion.identity;
    }

    // ==================================================
    // ENTRÉES : une fois par image, avant le contrôleur du jeu
    // ==================================================
    void Update()
    {
        if (oiseau == null || fini) return;
        if (Time.frameCount % 30 == 0) CouperSuivi();
        float dt = Time.deltaTime;
        Piloter(dt);
        Tete(dt);
        Mains(dt);
        Journal();
        Controle();
    }

    float Bruit(float graine, float freq) => (Mathf.PerlinNoise(graine, Time.time * freq) - 0.5f) * 2f;

    float Cap()
    {
        Vector3 v = rb.linearVelocity; v.y = 0f;
        if (v.magnitude > 1f) return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        return rig.eulerAngles.y + lacetTete;
    }

    void Piloter(float dt)
    {
        inclinaison = 0f;
        if (vol == Vol.Pose || !oiseau.Calibre) { replie = false; return; }

        if (manuel)
        {
            tauxLisse = Mathf.MoveTowards(tauxLisse, tauxCmd, dt * 0.7f);
            if (Mathf.Abs(tauxLisse) > 0.01f && !oiseau.SurSol) inclinaison = Mathf.Sign(tauxLisse) * (0.155f + Mathf.Abs(tauxLisse) * 0.65f) * oiseau.TailleBras;
            if (demandeBatt && battT < 0f) { battT = 0f; dernierBatt = Time.time; demandeBatt = false; replie = false; Evt("battement", "alt " + rb.position.y.ToString("F1", C)); }
            replie = plonge && battT < 0f;
            return;
        }

        Vector3 p = rb.position, v = rb.linearVelocity;
        Vector3 d = but - p; d.y = 0f;
        float dist = d.magnitude;
        float capBut = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        bool prudent = !sansEvitement && altSol == 0f && (vol == Vol.Croisiere || dist > 15f);
        if (prudent && Time.frameCount % 2 == 0) CalculerCap(capBut, dist);
        float err = Mathf.DeltaAngle(Cap(), prudent ? capChoisi : capBut);
        float taux = Mathf.Clamp(err / 28f, -0.85f, 0.85f);
        if (virageForce != 0f) { taux = virageForce; err = 90f; }
        if (Mathf.Abs(err) > 1.2f && !oiseau.SurSol && (dist > 4f || virageForce != 0f))
            inclinaison = Mathf.Sign(taux) * (0.155f + Mathf.Abs(taux) * 0.6f) * oiseau.TailleBras;

        float h = p.y - altSol;
        float voulu = vol == Vol.Finale ? Mathf.Max(0f, Vector3.Dot(d, Dir(Cap())) - 2.4f) * 0.136f + decalage : altBut - altSol;
        float e = h - voulu;

        // Trop bas : battre. Trop haut : replier les bras (cloche du jeu). Sinon planer.
        bool virageFort = Mathf.Abs(taux) > 0.45f && Mathf.Abs(err) > 12f;
        float seuilBas = vol == Vol.Finale ? -1.3f : -1f;
        bool bas = (e < seuilBas || (vol == Vol.Croisiere && oiseau.SurSol)) && v.y < 2.2f;
        if (vol == Vol.Finale && dist < 14f) bas = false;
        // Aucun passage devant : battre pour passer au-dessus
        if (prudent && bouche && !oiseau.SurSol) { bas = v.y < 3f; virageFort = false; replie = false; evite = Time.time; }
        // Au sol : regarder d'abord vers un couloir libre, puis décoller (la poussée suit le regard)
        if (vol == Vol.Croisiere && oiseau.SurSol)
        {
            if (auSolDepuis < 0f) { auSolDepuis = Time.time; lacetLibre = Mathf.Clamp(Mathf.DeltaAngle(rig.eulerAngles.y, CapDecollage(capBut)), -70f, 70f); }
            if (Time.time - auSolDepuis < 1.1f) bas = false;
        }
        else if (auSolDepuis >= 0f) { auSolDepuis = -1f; lacetLibre = 0f; }
        if (bas && !interdireBattre && battT < 0f && Time.time - dernierBatt > 1.15f && (!virageFort || e < -6f || h < 3f))
        {
            battT = 0f; dernierBatt = Time.time; replie = false;
        }
        float seuilHaut = vol == Vol.Finale ? 0.35f : 5f;
        float vMax = vol == Vol.Finale ? Mathf.Clamp(Mathf.Abs(e) * 1.5f, 1.8f, 6f) : Mathf.Clamp(Mathf.Abs(e) * 0.45f, 1.6f, 6.5f);
        if (!replie && Time.time - evite > 1.5f && e > seuilHaut && h > (vol == Vol.Finale ? 0.5f : 3.5f) && -v.y < vMax * 0.7f && Time.time - tReplie > (vol == Vol.Finale ? 0.5f : 0.9f) && battT < 0f) { replie = true; tReplie = Time.time; }
        if (replie && (-v.y > vMax || e < seuilHaut * 0.4f || h < (vol == Vol.Finale ? 0.3f : 2.5f))) { replie = false; tReplie = Time.time; }
    }

    float decalage = 0f, evite = -10f;
    bool manuel, demandeBatt, plonge, sansEvitement; float tauxCmd, tauxLisse;

    static bool Gene(Collider c) => c.name != "Ground" && c.GetComponentInParent<wormPropriety>() == null && c.GetComponentInParent<XRBirdControllerV2>() == null;

    float Libre(Vector3 dir, float portee)
    {
        float m = portee;
        foreach (var h in Physics.SphereCastAll(rb.position + Vector3.up * 0.4f, 1.5f, dir, portee, ~0, QueryTriggerInteraction.Ignore))
            if (Gene(h.collider)) m = Mathf.Min(m, h.distance);
        return m;
    }

    float capChoisi, auSolDepuis = -1f; bool bouche;
    static readonly float[] Ecarts = { 0f, 12f, -12f, 25f, -25f, 40f, -40f, 58f, -58f, 80f, -80f };

    // Cap le plus proche du but dont le couloir est libre
    void CalculerCap(float capBut, float dist)
    {
        Vector3 v = rb.linearVelocity; float vh = Plat(v).magnitude, cap = Cap();
        float portee = Mathf.Min(Mathf.Max(20f, vh * 3.6f), Mathf.Max(8f, dist));
        float pente = Mathf.Clamp(v.y / Mathf.Max(vh, 3f), -0.55f, 0.25f), mieux = 1e9f; capChoisi = capBut;
        foreach (float o in Ecarts)
        {
            Vector3 dir = (Dir(capBut + o) + Vector3.up * pente).normalized;
            float l = Libre(dir, portee);
            float cout = Mathf.Abs(o) + 0.35f * Mathf.Abs(Mathf.DeltaAngle(cap, capBut + o)) + (portee - l) * 7f;
            if (cout < mieux) { mieux = cout; capChoisi = capBut + o; }
        }
        Vector3 devant = (Dir(cap) + Vector3.up * pente).normalized;
        float court = vh * 2.1f; bouche = vh > 1f && Libre(devant, court) < court - 0.05f;
    }

    float CapDecollage(float capBut)
    {
        float mieux = 1e9f, choix = capBut, axe = rig.eulerAngles.y;
        for (float o = -70f; o <= 70f; o += 10f)
        {
            float l = Libre((Dir(axe + o) + Vector3.up * 0.5f).normalized, 32f);
            float cout = Mathf.Abs(Mathf.DeltaAngle(axe + o, capBut)) * 0.35f + (32f - l) * 5f + Mathf.Abs(o) * 0.1f;
            if (cout < mieux) { mieux = cout; choix = axe + o; }
        }
        return choix;
    }

    void Tete(float dt)
    {
        float capVoulu, tang;
        if (regard != null)
        {
            Vector3 d = regard() - tete.position;
            capVoulu = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            tang = Mathf.Asin(Mathf.Clamp(d.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        else
        {
            Vector3 v = rb.linearVelocity; v.y = 0f;
            capVoulu = (v.magnitude > 1.5f ? Cap() : rig.eulerAngles.y) + lacetLibre;
            tang = tangageLibre;
        }
        float lacetVoulu = Mathf.Clamp(Mathf.DeltaAngle(rig.eulerAngles.y, capVoulu), -125f, 125f); // chaise pivotante
        float bruit = regard != null ? 0.25f : 0.8f;
        lacetVoulu += Bruit(3.1f, 0.35f) * bruit; tang += Bruit(7.7f, 0.3f) * bruit * 0.7f;
        lacetTete = Mathf.SmoothDamp(lacetTete, lacetVoulu, ref vLacet, 0.38f, 70f, dt);
        tangageTete = Mathf.SmoothDamp(tangageTete, tang, ref vTangage, 0.38f, 60f, dt);
        float roulis = Bruit(11.3f, 0.22f) * 0.5f;
        tete.localRotation = Quaternion.Euler(-tangageTete, lacetTete, roulis);
        tete.localPosition = new Vector3(Bruit(1.3f, 0.25f) * 0.006f, HTete + Bruit(5.9f, 0.3f) * 0.005f, Bruit(9.1f, 0.2f) * 0.006f);
    }

    void Mains(float dt)
    {
        float y = YBras, x = XBras, z = 0.15f, inc = Mathf.Clamp(inclinaison, -0.46f, 0.46f), liss = 0.16f;
        if (replie) { x = 0.3f; y = 0.96f; z = 0.28f; }
        if (vol == Vol.Pose) { x = 0.4f; z = 0.25f; y = 0.9f; liss = 0.5f; }
        if (battT >= 0f)
        {
            // Lever 0,38 s, abaisser 0,30 s (~0,65 m), revenir 0,35 s
            battT += dt; inc = 0f; liss = 0.03f;
            float haut = 1.36f, bas = 0.70f;
            if (battT < 0.38f) { y = Mathf.Lerp(YBras, haut, Lisse(battT / 0.38f)); x = Mathf.Lerp(XBras, 0.55f, Lisse(battT / 0.38f)); }
            else if (battT < 0.68f) { float k = Lisse((battT - 0.38f) / 0.30f); y = Mathf.Lerp(haut, bas, k); x = Mathf.Lerp(0.55f, 0.58f, k); }
            else if (battT < 1.03f) { y = Mathf.Lerp(bas, YBras, Lisse((battT - 0.68f) / 0.35f)); }
            else battT = -1f;
        }
        Vector3 g = new Vector3(-x, y + inc * 0.5f, z), d = new Vector3(x, y - inc * 0.5f, z);
        g += new Vector3(Bruit(21f, 0.4f), Bruit(23f, 0.4f), Bruit(25f, 0.4f)) * 0.01f;
        d += new Vector3(Bruit(27f, 0.4f), Bruit(29f, 0.4f), Bruit(31f, 0.4f)) * 0.01f;
        pG = Vector3.SmoothDamp(pG, g, ref vG, liss, 6f, dt);
        pD = Vector3.SmoothDamp(pD, d, ref vD, liss, 6f, dt);
        mainG.localPosition = pG; mainD.localPosition = pD;
        mainG.localRotation = Quaternion.Euler(0f, -8f, 0f); mainD.localRotation = Quaternion.Euler(0f, 8f, 0f);
    }

    static float Lisse(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }

    // Même effet que la reconnaissance du mot : VocalRayCasting.OnPhrase("Hi")
    void DireHi()
    {
        object a = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PhraseRecognizedEventArgs));
        typeof(PhraseRecognizedEventArgs).GetField("text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(a, "Hi");
        hiEnvoyes++;
        Evt("hi", "mot reconnu simulé ; rayon sur : " + SousRayon());
        typeof(VocalRayCasting).GetMethod("OnPhrase", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(voix, new[] { a });
    }

    string SousRayon()
    {
        if (Physics.Raycast(tete.position, tete.forward, out RaycastHit hit, voix.distance, voix.layers))
            return hit.collider.name.Replace("(Clone)", "") + " [" + hit.collider.tag + "] à " + hit.distance.ToString("F2", C) + " m";
        return "rien";
    }

    bool RayonSur(string tag, string nom = null) =>
        Physics.Raycast(tete.position, tete.forward, out RaycastHit hit, voix.distance, voix.layers)
        && hit.collider.CompareTag(tag) && (nom == null || hit.collider.name == nom);

    // Attend que la cible soit stable dans le rayon, puis dit « Hi » une seule fois
    IEnumerator HiSur(string tag, float tMin, float attenteMax = 8f, string nom = null)
    {
        float ok = 0f;
        while (T < tMin - 0.6f) yield return null;
        float debut = Time.time;
        while ((ok < 0.4f || T < tMin) && Time.time - debut < attenteMax + 0.6f)
        {
            ok = RayonSur(tag, nom) ? ok + Time.deltaTime : 0f;
            yield return null;
        }
        if (ok >= 0.4f) DireHi();
        else
        {
            Evt("echec", "cible " + tag + " jamais stable dans le rayon : " + SousRayon());
            if (!cfg.filmer) Terminer();
        }
    }

    int reprises, chocs, imagesDansDecor; float vAvant;
    void Controle()
    {
        float v = Plat(rb.linearVelocity).magnitude;
        if (filme && !oiseau.SurSol && vAvant > 2.5f && v < 0.5f) { chocs++; Evt("choc", "arrêt net contre un décor en " + rb.position); }
        vAvant = v;
        if (filme) foreach (var c in Physics.OverlapSphere(tete.position, 0.35f, ~0, QueryTriggerInteraction.Ignore)) if (Gene(c)) { imagesDansDecor++; break; }
    }

    // ==================================================
    // JOURNAL
    // ==================================================
    void Journal()
    {
        int s = gm != null ? gm.getScore() : dernierScore, n = gm != null ? gm.getBabyBirdsScore() : derniersNourris;
        if (s != dernierScore) { Evt("score", dernierScore + " -> " + s); dernierScore = s; }
        if (n != derniersNourris) { Evt("nourris", derniersNourris + " -> " + n); derniersNourris = n; }
        bool vis = voix != null && voix.viseurRawImage != null && voix.viseurRawImage.gameObject.activeInHierarchy;
        if (vis != dernierViseur) { Evt("viseur", vis ? "allumé" : "éteint"); dernierViseur = vis; }
        if (gm != null)
            for (int i = 0; i < sons.Length; i++)
            {
                bool j = sons[i].isPlaying;
                if (j && !sonsJoues[i]) Evt("son", sons[i].clip.name);
                sonsJoues[i] = j;
            }
        Vector3 p = rb.position, v = rb.linearVelocity;
        trace.AppendLine(string.Format(C, "{0:F2};{1:F2};{2:F2};{3:F2};{4:F2};{5:F2};{6:F2};{7:F0};{8:F1};{9};{10};{11};{12};{13};{14};{15:F1};{16:F1};{17:F1};{18:F0}", filme ? T : -1f, p.x, p.y, p.z, v.x, v.y, v.z, Cap(), tangageTete, oiseau.SurSol ? 1 : 0, oiseau.Plane ? 1 : 0, s, n, vis ? 1 : 0, SousRayon(), voix.timeRemainingSickness, svc != null ? svc.position.x : 0f, svc != null ? svc.position.z : 0f, svt != null && svc != null ? Mathf.Atan2(svt.position.x - svc.position.x, svt.position.z - svc.position.z) * Mathf.Rad2Deg : 0f));
        if (Time.frameCount % 30 == 0) Etat(cfg.nom + " tJeu=" + Time.time.ToString("F0") + " film=" + (filme ? T.ToString("F1") : "-") + " pos=" + p + " etape=" + etape);
    }
    string etape = ""; Transform svc, svt;

    // ==================================================
    // FILM : une image et le son du jeu par frame
    // ==================================================
    void OuvrirFilm()
    {
        Directory.CreateDirectory(cfg.dossier);
        if (cfg.filmer)
        {
            rt = new RenderTexture(cfg.largeur, cfg.hauteur, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            cam.targetTexture = rt;
            tex = new Texture2D(cfg.largeur, cfg.hauteur, TextureFormat.RGBA32, false);
            tampon = new byte[cfg.largeur * cfg.hauteur * 4];
            var i = new System.Diagnostics.ProcessStartInfo(cfg.ffmpeg,
                "-v error -nostats -y -f rawvideo -pix_fmt rgba -s " + cfg.largeur + "x" + cfg.hauteur + " -r 30 -i - -vf vflip,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -preset veryfast -crf 15 -threads 4 -g 60 -colorspace bt709 -color_primaries bt709 -color_trc bt709 \"" + Path.Combine(cfg.dossier, cfg.nom + "_image.mkv") + "\"")
            { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
            ff = System.Diagnostics.Process.Start(i);
            tuyau = ff.StandardInput.BaseStream;
            wav = new FileStream(Path.Combine(cfg.dossier, cfg.nom + "_son.wav"), FileMode.Create);
            wav.Write(new byte[44], 0, 44);
            AudioRenderer.Start();
        }
        image = 0; filme = true;
        StartCoroutine(BoucleFilm());
        Evt("film", "début");
    }

    IEnumerator BoucleFilm()
    {
        var fin = new WaitForEndOfFrame();
        while (!fini)
        {
            yield return fin;
            if (fini) yield break;
            if (cfg.filmer)
            {
                var avant = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, cfg.largeur, cfg.hauteur), 0, 0, false);
                RenderTexture.active = avant;
                tex.GetRawTextureData<byte>().CopyTo(tampon);
                tuyau.Write(tampon, 0, tampon.Length);

                int n = AudioRenderer.GetSampleCountForCaptureFrame();
                using (var a = new NativeArray<float>(n * 2, Allocator.Temp))
                {
                    AudioRenderer.Render(a);
                    var o = new byte[n * 4];
                    for (int k = 0; k < n * 2; k++)
                    {
                        short e = (short)(Mathf.Clamp(a[k], -1f, 1f) * 32767f);
                        o[2 * k] = (byte)e; o[2 * k + 1] = (byte)(e >> 8);
                    }
                    wav.Write(o, 0, o.Length); echantillons += n;
                }
            }
            image++;
            if (T >= cfg.dureeMax) { Terminer(); yield break; }
        }
    }

    void Fermer()
    {
        if (tuyau != null) { try { tuyau.Close(); ff.WaitForExit(60000); } catch (Exception) { } tuyau = null; }
        if (wav != null)
        {
            AudioRenderer.Stop();
            int sr = AudioSettings.outputSampleRate; long o = echantillons * 4;
            wav.Seek(0, SeekOrigin.Begin);
            var w = new BinaryWriter(wav);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((int)(36 + o)); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(sr); w.Write(sr * 4); w.Write((short)4); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write((int)o); w.Flush(); w.Close(); wav = null;
        }
        if (cam != null) cam.targetTexture = null;
    }

    void Terminer()
    {
        if (fini) return;
        Evt("film", "fin, " + image + " images");
        fini = true;
        Fermer();
        Directory.CreateDirectory(cfg.dossier);
        File.WriteAllText(Path.Combine(cfg.dossier, cfg.nom + ".json"),
            "{\n\"config\": " + JsonUtility.ToJson(cfg) + ",\n\"hiSimules\": " + hiEnvoyes + ", \"commandesVuesParLeJeu\": " + hiEntendus + ",\n\"evenements\": [\n" + string.Join(",\n", evts) + "\n]\n}\n");
        File.WriteAllText(Path.Combine(cfg.dossier, cfg.nom + "_trace.csv"), trace.ToString());
        File.AppendAllText(Path.Combine(cfg.dossier, "bilan.txt"), cfg.nom + " graine " + cfg.graine + " durée " + T.ToString("F1", C) + " étape " + etape + " score " + dernierScore + " nourris " + derniersNourris + " reprises " + reprises + " chocs " + chocs + " imagesDansDecor " + imagesDansDecor + "\n");
        Etat("fini " + cfg.nom + " images=" + image);
        Time.captureFramerate = 0;
        EditorApplication.isPlaying = false;
    }

    // ==================================================
    // OUTILS DE SCÉNARIO
    // ==================================================
    static Vector3 Plat(Vector3 v) { v.y = 0f; return v; }
    static Vector3 Dir(float az) => new Vector3(Mathf.Sin(az * Mathf.Deg2Rad), 0f, Mathf.Cos(az * Mathf.Deg2Rad));

    static Vector3 CentreVer(GameObject ver)
    {
        var c = ver.GetComponent<Collider>();
        return c != null ? c.bounds.center : ver.transform.position;
    }

    static List<GameObject> Vers()
    {
        var l = new List<GameObject>();
        foreach (var p in FindObjectsByType<wormPropriety>(FindObjectsSortMode.InstanceID))
            if (p.CompareTag("Worm") && p.gameObject.scene.IsValid()) l.Add(p.gameObject);
        return l;
    }

    // Couloir libre : descente en planant depuis 'recul' m, dans la direction az
    static float Degagement(Vector3 ver, float az, float recul, float arret)
    {
        Vector3 d = Dir(az), fin = Plat(ver) - d * arret + Vector3.up * 0.9f, dep = Plat(ver) - d * recul + Vector3.up * (0.9f + (recul - arret) * 0.1333f);
        foreach (var h in Physics.SphereCastAll(dep, 1.4f, (fin - dep).normalized, (fin - dep).magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.name != "Ground" && h.collider.GetComponentInParent<wormPropriety>() == null) return -1f;
        // Score : dégagement derrière et autour du ver
        float s = 0f;
        for (int k = -2; k <= 2; k++)
        {
            float m = 45f;
            foreach (var h in Physics.SphereCastAll(fin, 0.6f, Dir(az + k * 11f), 45f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.name != "Ground" && h.collider.GetComponentInParent<wormPropriety>() == null) m = Mathf.Min(m, h.distance);
            s += m;
        }
        return s / 5f;
    }

    // ==================================================
    // SCÉNARIOS
    // ==================================================
    IEnumerator Sonde()
    {
        var sb = new StringBuilder();
        foreach (var v in Vers())
        {
            var c = v.GetComponent<Collider>(); var wp = v.GetComponent<wormPropriety>();
            float mieux = -1f, az0 = 0f;
            for (int a = 0; a < 360; a += 10) { float s = Degagement(CentreVer(v), a, 85f, cfg.arret); if (s > mieux) { mieux = s; az0 = a; } }
            sb.AppendLine(v.name.Length + " " + CentreVer(v) + " taille " + c.bounds.size + " malade " + wp.isSick + " az " + az0 + " deg " + mieux.ToString("F0"));
        }
        File.WriteAllText(Path.Combine(cfg.dossier, "sonde.txt"), sb.ToString());
        yield return new WaitForSeconds(600f);
    }

    IEnumerator ScenarioVer()
    {
        // Mise en place (avant le film) : choix d'un ver déjà généré et position de départ en l'air
        GameObject ver = null; float az = cfg.azimut, mieux = -1f;
        var tous = Vers();
        for (int i = 0; i < tous.Count; i++)
        {
            if (cfg.indiceVer >= 0 && i != cfg.indiceVer) continue;
            if (tous[i].GetComponent<wormPropriety>().isSick) continue;
            Vector3 c = CentreVer(tous[i]);
            if (Plat(c).magnitude > 330f || Plat(c).magnitude < 60f) continue;
            for (int a = 0; a < 360; a += 10)
            {
                if (cfg.azimut >= 0f && Mathf.Abs(cfg.azimut - a) > 5f) continue;
                if (Mathf.Abs(Mathf.Cos(a * Mathf.Deg2Rad)) < 0.7f) continue;   // ver vu de côté, pas de bout
                float s = Degagement(c, a, cfg.departFilm + cfg.reculDepart + 8f, cfg.arret);
                if (s > mieux) { mieux = s; ver = tous[i]; az = a; }
            }
        }
        if (ver == null) { Evt("echec", "aucun ver dégagé"); yield break; }
        Vector3 cible = CentreVer(ver);
        Evt("reglage", "ver " + tous.IndexOf(ver) + " en " + cible + ", azimut " + az + ", malade " + ver.GetComponent<wormPropriety>().isSick);

        Vector3 dep = Plat(cible) - Dir(az) * (cfg.departFilm + cfg.arret + cfg.reculDepart) + Vector3.up * cfg.altDepart;
        rb.position = dep; rb.rotation = Quaternion.Euler(0f, az, 0f); rig.SetPositionAndRotation(dep, rb.rotation);
        rb.linearVelocity = Vector3.zero;
        Evt("reglage", "joueuse placée en " + dep);
        but = Plat(cible) - Dir(az) * cfg.arret;
        vol = Vol.Finale; etape = "approche";
        decalage = -3.2f;                         // un peu bas : un battement sera nécessaire pendant le film

        while (Plat(but - rb.position).magnitude > cfg.departFilm) yield return null;
        OuvrirFilm();
        yield return new WaitForSeconds(0.6f);
        decalage = 0f;
        // Le ver est repéré : la tête se tourne vers lui
        yield return new WaitForSeconds(1.5f);
        regard = () => ver != null ? CentreVer(ver) : cible;
        while (!oiseau.SurSol && T < 14f) yield return null;
        Evt("pose", "distance oeil-ver " + Vector3.Distance(tete.position, cible).ToString("F2", C) + " m");
        vol = Vol.Pose; etape = "posé";
        yield return HiSur("Worm", cfg.instantHi);
        yield return new WaitForSeconds(2.2f);
        Vector3 loin = cible + Dir(az) * 25f + Vector3.up * 1.2f;
        regard = () => loin;
        while (T < cfg.dureeMax) yield return null;
    }

    // Vole jusqu'à la cible et s'y pose, face à elle
    IEnumerator SePoserDevant(Func<Vector3> cible, float arret, bool deCote, float recul = 58f)
    {
        Vector3 c = cible(), p = rb.position;
        float mieux = 1e9f, az = 0f; float cap = Cap();
        for (int a = 0; a < 360; a += 10)
        {
            if (deCote && Mathf.Abs(Mathf.Cos(a * Mathf.Deg2Rad)) < 0.6f) continue;
            float deg = Degagement(c, a, recul + 6f, arret);
            if (deg < 0f) continue;
            Vector3 e = Plat(c) - Dir(a) * recul;
            float v1 = Mathf.Atan2(e.x - p.x, e.z - p.z) * Mathf.Rad2Deg;
            float cout = Plat(e - p).magnitude + Mathf.Abs(Mathf.DeltaAngle(cap, v1)) * 0.35f + Mathf.Abs(Mathf.DeltaAngle(v1, a)) * 0.45f - deg * 0.3f;
            cout += 2f * Mathf.Max(0f, (p.y - 9f) * 1.1f - Plat(e - p).magnitude);   // assez de chemin pour descendre
            // Trajet dégagé, à 13 m au moins jusqu'à l'entrée
            Vector3 de = p; de.y = Mathf.Max(p.y, 20f); Vector3 fe = e + Vector3.up * 9f;
            foreach (var h in Physics.SphereCastAll(de, 2.5f, (fe - de).normalized, (fe - de).magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (Gene(h.collider)) { cout += 110f; break; }
            if (Plat(e).magnitude < 22f) cout += 200f;    // arbre du nid
            if (cout < mieux) { mieux = cout; az = a; }
        }
        if (mieux > 1e8f) { Evt("echec", "aucun couloir vers " + c); yield break; }
        Evt("pilote", "couloir azimut " + az + ", coût " + mieux.ToString("F0", C));
        Vector3 entree = Plat(c) - Dir(az) * recul; float hEntree = 1.8f + (recul - arret) * 0.136f;
        regard = null; tangageLibre = -9f; altSol = 0f;
        but = entree; vol = Vol.Croisiere; float t0 = Time.time;
        while ((Plat(entree - rb.position).magnitude > 9f || rb.position.y > 16f || virageForce != 0f) && Time.time - t0 < 60f)
        {
            // Arrivé trop haut : descendre en tournant autour du point d'entrée
            if (Plat(entree - rb.position).magnitude < 9f && rb.position.y > 16f) virageForce = 0.8f;
            if (rb.position.y < 13f) virageForce = 0f;
            altBut = hEntree + Mathf.Max(0f, Plat(entree - rb.position).magnitude - 12f) * 0.75f;
            altBut = Mathf.Min(altBut, Mathf.Max(rb.position.y, 21f));
            if (virageForce != 0f) altBut = hEntree;
            yield return null;
        }
        virageForce = 0f; vol = Vol.Finale; decalage = 0f; t0 = Time.time;
        regard = cible;
        while (!oiseau.SurSol && Time.time - t0 < 25f)
        {
            if (Plat(cible() - rb.position).magnitude > 22f) but = Plat(cible()) - Dir(az) * arret;
            yield return null;
        }
        vol = Vol.Pose;
        Evt("pose", "distance oeil-cible " + Vector3.Distance(tete.position, cible()).ToString("F2", C) + " m, sol " + oiseau.SurSol);
    }

    // Posé trop loin : redécoller et refaire une approche plus courte
    IEnumerator Rejoindre(Func<Vector3> cible, float arret, bool deCote, float distMax)
    {
        for (int k = 0; k < 4; k++)
        {
            yield return SePoserDevant(cible, arret, deCote, k == 0 ? 58f : 34f);
            yield return new WaitForSeconds(0.7f);
            float d = Plat(cible() - rb.position).magnitude;
            string tag = deCote ? "Worm" : "SuperWorm";
            float mini = deCote ? 3.4f : 1.5f;
            if (d > mini && (d <= distMax || RayonSur(tag))) yield break;
            Evt("pilote", (d > mini ? "trop loin" : "trop près") + ", nouvelle approche"); reprises++;
        }
    }

    IEnumerator Explorer(float virage, float duree, string nom)
    {
        Evt("pilote", nom); virageForce = virage; lacetLibre = virage * 14f;
        yield return new WaitForSeconds(duree);
        virageForce = 0f; lacetLibre = 0f;
        but = rb.position + Dir(Cap()) * 400f;
    }

    GameObject Choisir(List<GameObject> vers, bool malade, Vector3 depuis, float distMin)
    {
        GameObject g = null; float m = 1e9f;
        distMin = -1e9f;
        foreach (var v in vers)
        {
            if (v == null || v.GetComponent<wormPropriety>().isSick != malade) continue;
            Vector3 c = CentreVer(v); if (Plat(c).magnitude < 45f || Plat(c).magnitude > 420f) continue;
            float deg = Qualite(c, 5f, out _);
            bool ok = deg > 14f;
            float d = Plat(c - depuis).magnitude + 0.5f * Plat(c).magnitude - 1.5f * deg;
            if (ok && d > distMin && d < m) { m = d; g = v; }
        }
        return g;
    }

    // Meilleur dégagement derrière le ver, vu de côté ; -1 si un décor le touche
    static float Qualite(Vector3 c, float arret, out int azMieux)
    {
        azMieux = 0; float m = -1f;
        foreach (var o in Physics.OverlapSphere(c, 3.2f, ~0, QueryTriggerInteraction.Ignore)) if (Gene(o)) return -1f;
        for (int a = 0; a < 360; a += 10)
        {
            if (Mathf.Abs(Mathf.Cos(a * Mathf.Deg2Rad)) < 0.6f) continue;
            float s = Degagement(c, a, 64f, arret);
            if (s > m) { m = s; azMieux = a; }
        }
        return m;
    }

    // Repérage : note plusieurs graines, une session de jeu par graine
    [InitializeOnLoadMethod]
    static void Suite() => EditorApplication.playModeStateChanged += e =>
    {
        if (e != PlayModeStateChange.EnteredEditMode) return;
        string f = SessionState.GetString("TesteurFilmeur.file", "");   // répétitions à la suite, séparées par |
        if (f != "")
        {
            int k = f.IndexOf('|'); SessionState.SetString(Cle, k < 0 ? f : f.Substring(0, k));
            SessionState.SetString("TesteurFilmeur.file", k < 0 ? "" : f.Substring(k + 1));
            EditorApplication.delayCall += () => EditorApplication.isPlaying = true; return;
        }
        string l = SessionState.GetString("TesteurFilmeur.liste", "");
        if (l == "") return;
        int i = l.IndexOf(','); string g = i < 0 ? l : l.Substring(0, i);
        SessionState.SetString("TesteurFilmeur.liste", i < 0 ? "" : l.Substring(i + 1));
        SessionState.SetString(Cle, "{\"scenario\":\"" + SessionState.GetString("TesteurFilmeur.scenario", "noter") + "\",\"nom\":\"b" + g + "\",\"dureeMax\":245,\"arret\":5,\"filmer\":false,\"graine\":" + g + ",\"dossier\":\"" + SessionState.GetString("TesteurFilmeur.dossier", "") + "\"}");
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    };

    IEnumerator Noter()
    {
        var sb = new StringBuilder("graine " + cfg.graine + " :");
        foreach (var v in Vers())
        {
            Vector3 c = CentreVer(v); if (Plat(c).magnitude > 190f || Plat(c).magnitude < 45f) continue;
            float q = Qualite(c, 5f, out int az); if (q < 14f) continue;
            sb.Append((v.GetComponent<wormPropriety>().isSick ? " M" : " SAIN") + "(" + c.x.ToString("F0", C) + "," + c.z.ToString("F0", C) + " q" + q.ToString("F0", C) + " az" + az + ")");
        }
        File.AppendAllText(Path.Combine(cfg.dossier, "graines.txt"), sb + "\n");
        yield break;
    }

    IEnumerator ScenarioPartie()
    {
        var vers = Vers();
        GameObject sain = Choisir(vers, false, new Vector3(-40f, 0f, -160f), 0f);
        if (sain == null) { Evt("echec", "pas de ver sain accessible"); yield break; }
        GameObject malade = Choisir(vers, true, CentreVer(sain), 0f);
        Evt("reglage", "ver sain " + CentreVer(sain) + ", ver malade " + (malade ? CentreVer(malade).ToString() : "aucun"));
        if (cfg.scenario == "partie" && cfg.arret < 0f) yield break;
        var nid = GameObject.Find("nest_tree/Nest_07").transform;
        Vector3 posNid = nid.position; Vector3 depart = rb.position;

        // 1. Le nid
        etape = "nid"; regard = () => posNid + Vector3.up * 0.9f;
        yield return new WaitForSeconds(0.5f);
        OuvrirFilm();
        yield return new WaitForSeconds(3.5f);

        // 2. Envol, un virage de chaque côté, plané
        etape = "envol"; Evt("pilote", "envol"); regard = null; tangageLibre = 2f; altSol = 0f;
        but = rb.position + Dir(rig.eulerAngles.y) * 400f; altBut = 79f; vol = Vol.Croisiere;
        yield return new WaitForSeconds(5f);
        tangageLibre = -13f; altBut = 34f;
        etape = "exploration";
        yield return Explorer(0.8f, 3f, "virage à droite");
        Evt("pilote", "plané"); altBut = rb.position.y - 3f; yield return new WaitForSeconds(4f); altBut = 26f;
        yield return Explorer(-0.8f, 3f, "virage à gauche");
        yield return new WaitForSeconds(2f);

        // 3. Ver classique
        etape = "ver classique"; Vector3 cs = CentreVer(sain);
        yield return Rejoindre(() => cs, 5f, true, 8.5f);
        yield return HiSur("Worm", 0f);
        yield return new WaitForSeconds(3f);

        // 4. Ver malade
        if (malade != null)
        {
            etape = "ver malade"; Vector3 cm = CentreVer(malade);
            yield return Rejoindre(() => cm, 5f, true, 8.5f);
            yield return HiSur("Worm", 0f);
            yield return new WaitForSeconds(5f);
        }

        // 5. Super ver
        etape = "super ver";
        Transform sv = GameObject.Find("SuperWorm").transform.Find("seg_center"); Vector3 ds = sv.position;
        yield return Rejoindre(() => { if (sv != null) ds = sv.position; return ds; }, 7.5f, false, 13f);
        yield return HiSur("SuperWorm", 0f);
        yield return new WaitForSeconds(2.5f);

        // 6. Retour au nid : prendre de la hauteur en s'éloignant, puis revenir face au nid (vers -z)
        etape = "retour"; Evt("pilote", "retour"); regard = null; tangageLibre = 0f; altSol = 0f; vol = Vol.Croisiere;
        Vector3 loin = new Vector3(cfg.loinX, 0f, cfg.loinZ);
        but = loin; altBut = 80f; float t0 = Time.time;
        while (Plat(loin - rb.position).magnitude > 18f && rb.position.y < 74f && Time.time - t0 < 45f) yield return null;
        but = new Vector3(depart.x, 0f, 48f); tangageLibre = -4f; t0 = Time.time;
        while (Plat(but - rb.position).magnitude > 9f && Time.time - t0 < 60f) yield return null;
        etape = "pose au nid"; altSol = 72.39f; regard = () => posNid + Vector3.up * 0.9f;
        but = new Vector3(depart.x, 0f, 4f); vol = Vol.Finale; decalage = 0.5f; t0 = Time.time;
        while (!oiseau.SurSol && Time.time - t0 < 25f) { if (Plat(but - rb.position).magnitude < 10f) decalage = 0f; yield return null; }
        vol = Vol.Pose; Evt("pose", "au nid : " + rb.position);
        if (Plat(posNid - rb.position).magnitude > 10.2f || rb.position.y < 70f) { Evt("echec", "nid manqué"); yield return new WaitForSeconds(3f); yield break; }

        // 7. Nourrissage
        foreach (string nom in new[] { "alice", "bob", "eve" })
        {
            etape = "repas " + nom;
            var col = nid.Find(nom).GetComponent<Collider>();
            Vector3 vise = MeilleurPoint(col);
            regard = () => vise;
            yield return new WaitForSeconds(1.2f);
            yield return HiSur("BabyBird", 0f, 5f, nom);
            yield return new WaitForSeconds(2f);
        }
        regard = () => posNid + Vector3.up * 0.9f;
        yield return new WaitForSeconds(2.3f);   // la scène de fin est chargée 5 s après la victoire
    }

    // ==================================================
    // PARTIE CONTINUE (172 s), calée sur un conducteur
    // ==================================================
    static void GelerSuperVer()
    {
        // Comme SuperWormMove.Start, mais plus tôt : le ver garde sa forme jusqu'à sa mise en place
        foreach (var m in Resources.FindObjectsOfTypeAll<SuperWormMove>())
        {
            if (!m.gameObject.scene.IsValid()) continue;
            m.enabled = false;
            foreach (var b in m.GetComponentsInChildren<Rigidbody>()) b.isKinematic = true;
            foreach (var t in m.GetComponentsInChildren<WormTipControl>()) t.enabled = false;
        }
    }

    Vector3 Monde(float x, float z) => new Vector3(cfg.ox, 0f, cfg.oz) + Quaternion.Euler(0f, cfg.cap, 0f) * new Vector3(x, 0f, z);
    // Repère local ; y : cap
    void Point(string nom, Vector3 p, float cap)
    {
        if (!cfg.fantome) return;
        Vector3 q = Quaternion.Euler(0f, -cfg.cap, 0f) * (p - new Vector3(cfg.ox, 0f, cfg.oz));
        File.AppendAllText(Path.Combine(cfg.dossier, FichierPoints), string.Format(C, "{0};{1:F3};{2:F2};{3:F3}\n", nom, q.x, cap - cfg.cap, q.z));
    }
    IEnumerator Jalons() { for (int i = 0; ; i++) { yield return Jusqua(i * 4f); Point("P" + i, rb.position, Cap()); } }
    IEnumerator Jusqua(float t) { while (T < t) yield return null; }
    IEnumerator Battre(float t) { yield return Jusqua(t); demandeBatt = true; }
    IEnumerator Plonger(float t, float altMin, float tMax) { yield return Jusqua(t); plonge = true; while (T < tMax && rb.position.y > altMin) yield return null; plonge = false; }
    IEnumerator Virer(float t, float taux, float t2) { yield return Jusqua(t); tauxCmd = taux; lacetLibre = taux * 22f; yield return Jusqua(t2); tauxCmd = 0f; lacetLibre = 0f; }

    // Points fixes du parcours, mesurés à la répétition fantôme (repère local)
    static readonly string FichierPoints = "points.txt";
    readonly Dictionary<string, Vector3> pts = new Dictionary<string, Vector3>();

    // Milieu du super ver tel qu'il est vu : à égale distance angulaire de ses deux bouts
    Vector3 MilieuVu(Transform sv)
    {
        Vector3 d = Plat(sv.position - tete.position); float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, g = 0f, dr = 0f;
        foreach (var r in sv.parent.GetComponentsInChildren<Renderer>())
        {
            if (r.transform == sv.parent) continue;
            Vector3 e = Plat(r.bounds.center - tete.position); float x = Mathf.DeltaAngle(a, Mathf.Atan2(e.x, e.z) * Mathf.Rad2Deg);
            g = Mathf.Min(g, x); dr = Mathf.Max(dr, x);
        }
        return Plat(tete.position) + Dir(a + (g + dr) * 0.5f) * d.magnitude + Vector3.up * sv.position.y;
    }

    void PlacerVer(GameObject v, Vector3 c, float cap)
    {
        // Le ver est long selon x : il est tourné pour être vu de côté
        v.transform.SetPositionAndRotation(new Vector3(c.x, v.transform.position.y, c.z), Quaternion.Euler(0f, cap, 0f));
        Physics.SyncTransforms();
        Vector3 e = c - CentreVer(v); e.y = 0f; v.transform.position += e; Physics.SyncTransforms();
    }

    IEnumerator Poser(Func<Vector3> cible, float arret, float tMax)
    {
        manuel = false; plonge = false; tauxCmd = tauxLisse = 0f; vol = Vol.Finale; interdireBattre = true; decalage = 0f;
        while (!oiseau.SurSol && T < tMax) yield return null;
        yield return null;
        vol = Vol.Pose; interdireBattre = false;
        yield return new WaitForSeconds(0.8f);
        Vector3 c = cible();
        Evt("pose", "distance oeil-ver " + Vector3.Distance(tete.position, c).ToString("F2", C) + " m, sol " + oiseau.SurSol + ", ecart au point prévu " + Plat(but - rb.position).magnitude.ToString("F2", C) + " m");
    }

    IEnumerator ScenarioContinu()
    {
        string fp = Path.Combine(cfg.dossier, FichierPoints);
        if (!cfg.fantome)
            foreach (string l in File.ReadAllLines(fp))
            { var m = l.Split(';'); pts[m[0]] = new Vector3(float.Parse(m[1], C), float.Parse(m[2], C), float.Parse(m[3], C)); }

        var vers = Vers(); GameObject verA = null, verB = null; Transform sv = null;
        var smove = FindAnyObjectByType<SuperWormMove>(FindObjectsInactive.Include);
        if (cfg.fantome)
        {
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                if (c.name != "Ground" && c.GetComponentInParent<XRBirdControllerV2>() == null) c.enabled = false;
        }
        else
        {
            verA = vers[0]; verB = vers[1];
            // Le ver sain et le ver malade : choix du champ isSick avant le film
            foreach (var v in vers) if (!v.GetComponent<wormPropriety>().isSick) { verA = v; break; }
            foreach (var v in vers) if (v.GetComponent<wormPropriety>().isSick) { verB = v; break; }
            verB.GetComponent<wormPropriety>().isSick = true;
            Vector3 a = pts["A"], b = pts["B"];
            PlacerVer(verA, Monde(a.x, a.z), a.y + cfg.cap + 8f);
            PlacerVer(verB, Monde(b.x, b.z), b.y + cfg.cap - 8f);
            Evt("reglage", "ver sain déplacé en " + CentreVer(verA) + ", ver malade (isSick " + verB.GetComponent<wormPropriety>().isSick + ") déplacé en " + CentreVer(verB));
            // Vers lointains, au sol, visibles pendant la descente ; les autres vers proches du trajet sont éloignés
            var reste = new List<GameObject>(); foreach (var v in vers) if (v != verA && v != verB) reste.Add(v);
            foreach (string k in new[] { "L1", "L2" })
            {
                Vector3 q = pts[k], w = Monde(q.x, q.z); float mieux = 1e9f; Vector3 choix = w;
                for (float dx = -14f; dx <= 14f; dx += 2f) for (float dz = -14f; dz <= 14f; dz += 2f)
                {
                    Vector3 e = w + new Vector3(dx, 0f, dz); bool gene = false;
                    foreach (var o in Physics.OverlapSphere(e + Vector3.up, 4f, ~0, QueryTriggerInteraction.Ignore)) if (Gene(o)) { gene = true; break; }
                    if (!gene && Plat(e - w).magnitude < mieux) { mieux = Plat(e - w).magnitude; choix = e; }
                }
                var v2 = reste[0]; reste.RemoveAt(0); PlacerVer(v2, choix, q.y + cfg.cap + 15f); Evt("reglage", "ver lointain placé en " + CentreVer(v2));
            }
            int loin = 0; var chemin = new List<Vector3>();
            foreach (var kv in pts) if (kv.Key.StartsWith("P")) chemin.Add(Monde(kv.Value.x, kv.Value.z));
            chemin.Add(Monde(pts["S"].x, pts["S"].z));
            foreach (var v in reste)
            {
                Vector3 c = CentreVer(v); bool pres = false;
                foreach (var q in chemin) if (Plat(q - c).magnitude < 42f) { pres = true; break; }
                for (int i = 9; i <= 14; i++) if (Plat(Monde(pts["P" + i].x, pts["P" + i].z) - c).magnitude < 75f) pres = true;   // 36-56 s : aucun ver ignoré de près
                if (pres) { PlacerVer(v, new Vector3(-470f + 16f * (loin % 58), 0f, Mathf.Sign(cfg.oz) * -480f), 0f); loin++; }
            }
            Evt("reglage", loin + " vers proches du trajet éloignés");
            Vector3 s0 = Monde(pts["S"].x + cfg.sx, pts["S"].z + cfg.sz);
            var ag = smove.GetComponent<UnityEngine.AI.NavMeshAgent>();
            smove.transform.position = new Vector3(s0.x, smove.transform.position.y, s0.z); bool okw = ag.Warp(s0);
            smove.enabled = true; sv = svc = smove.transform.Find("seg_center"); foreach (var tr in smove.GetComponentsInChildren<Transform>()) if (tr.name.Trim() == "worm_head") svt = tr;
            Evt("reglage", "super ver déplacé en " + s0 + ", sur le NavMesh : " + okw + " " + ag.isOnNavMesh);
        }
        var nid = GameObject.Find("nest_tree/Nest_07").transform.position;

        // Départ en l'air, quelques secondes de vol avant la première image
        Vector3 dep = Monde(0f, 0f) + Vector3.up * cfg.altFilm; var rot = Quaternion.Euler(0f, cfg.cap, 0f);
        rb.position = dep; rb.rotation = rot; rig.SetPositionAndRotation(dep, rot); rb.linearVelocity = Vector3.zero;
        Evt("reglage", "joueuse placée en " + dep + ", cap " + cfg.cap);
        etape = "vol"; sansEvitement = true; manuel = true; vol = Vol.Croisiere; tangageLibre = -9f;
        yield return new WaitForSeconds(5f);
        UnityEngine.Random.InitState(cfg.graineFilm);
        OuvrirFilm();

        if (cfg.fantome) { File.Delete(fp); StartCoroutine(Jalons()); }

        // 0-61 : vol d'exploration
        StartCoroutine(Virer(3.5f, 0.10f, 9.5f));
        StartCoroutine(Battre(12.2f)); StartCoroutine(Battre(13.3f)); StartCoroutine(Plonger(14.5f, 0f, 18.4f));
        StartCoroutine(Battre(19.8f)); StartCoroutine(Battre(20.9f)); StartCoroutine(Plonger(22.1f, 0f, 26f));
        StartCoroutine(Virer(16f, -0.10f, 22f));
        yield return Jusqua(27f); tangageLibre = -13f;
        StartCoroutine(Plonger(29.5f, 0f, 30.5f)); StartCoroutine(Virer(32f, 0.12f, 39f)); StartCoroutine(Plonger(36.5f, 25f, 39.5f));
        yield return Jusqua(34f);
        Point("L1", rb.position + Dir(Cap()) * 80f + Dir(Cap() + 90f) * -30f, Cap());
        Point("L2", rb.position + Dir(Cap()) * 95f + Dir(Cap() + 90f) * 34f, Cap());
        StartCoroutine(Battre(46.4f)); StartCoroutine(Battre(47.8f));
        yield return Jusqua(52f); tangageLibre = -9f;
        StartCoroutine(Virer(53f, 0.52f, 60.2f));
        yield return Jusqua(57f); StartCoroutine(Plonger(57f, 17f, 59.5f));

        // Ver classique droit devant
        yield return Jusqua(61.2f);
        float capA = Cap(); Vector3 pA = Plat(rb.position) + Dir(capA) * 81f; but = pA;
        Vector3 A = pA + Dir(capA) * cfg.arretA + Vector3.up * 0.35f;
        if (verA != null) Evt("pilote", "ver sain à " + Plat(CentreVer(verA) - A).magnitude.ToString("F2", C) + " m du point prévu");
        etape = "ver classique"; regard = () => A;
        yield return Poser(() => A, cfg.arretA, 79f);
        Vector3 posA = rb.position;
        Point("A", A, capA);
        if (cfg.fantome) { yield return Jusqua(80f); Evt("hi", "fantôme"); } else yield return HiSur("Worm", 79.95f, 3f);
        yield return Jusqua(83.3f);

        // Ver malade, tout près
        etape = "ver malade"; float capB = capA + 42f; Vector3 pB = posA + Dir(capB) * 50f, B = pB + Dir(capB) * cfg.arretB + Vector3.up * 0.35f; B.y = 0.35f;
        regard = () => B; vol = Vol.Croisiere; manuel = true;
        StartCoroutine(Battre(85.2f)); yield return Jusqua(87.0f); but = Plat(pB);
        yield return Poser(() => B, cfg.arretB, 95.5f);
        Vector3 posB = rb.position;
        Point("B", B, capB);
        if (cfg.fantome) yield return Jusqua(96.5f); else yield return HiSur("Worm", 96.45f, 1.2f);
        yield return Jusqua(98.6f);

        // Vol sous l'effet
        etape = "effet"; float capC = capB - 50f; Vector3 vers2 = posB + Dir(capC) * 60f + Vector3.up * 3f; regard = () => vers2;
        manuel = true; vol = Vol.Croisiere;
        yield return Battre(100f); yield return Battre(101.3f); yield return Jusqua(102f); regard = null; tangageLibre = -6f;
        yield return Battre(102.7f); yield return Battre(104.1f);
        StartCoroutine(Virer(106f, 0.16f, 112f)); StartCoroutine(Battre(114f)); StartCoroutine(Battre(115.4f));
        StartCoroutine(Virer(117.5f, -0.18f, 124f)); StartCoroutine(Battre(125.5f));
        StartCoroutine(Virer(128f, 0.12f, 133f));

        // Super ver
        yield return Jusqua(135.5f);
        etape = "super ver"; Vector3 S = Plat(rb.position) + Dir(Cap()) * 110f + Vector3.up * 0.8f, posS = S;
        Func<Vector3> centre = () => { if (sv != null) posS = Vector3.Lerp(posS, MilieuVu(sv), 0.2f); return posS; };
        if (sv != null) { posS = sv.position; Evt("pilote", "super ver à " + Plat(posS - rb.position).magnitude.ToString("F0", C) + " m, écart au point prévu " + Plat(posS - S).magnitude.ToString("F0", C) + " m"); }
        Point("S", S, Cap());
        regard = centre;
        manuel = false; vol = Vol.Croisiere; sansEvitement = cfg.fantome; altSol = 0f; plonge = false;
        while (!oiseau.SurSol && T < 156.5f)
        {
            Vector3 c = Plat(centre()), ec = c - Plat(rb.position); float dc = ec.magnitude;
            if (dc > 15f || vol != Vol.Finale) but = c - ec.normalized * cfg.arretS;
            if (dc < 104f && vol != Vol.Finale) { vol = Vol.Finale; interdireBattre = false; }
            if (cfg.lx != 0f) but = new Vector3(cfg.lx, 0f, cfg.lz);
            altBut = Mathf.Max(7f, (dc - 11f) * 0.136f);
            yield return null;
        }
        vol = Vol.Pose; interdireBattre = false;
        yield return new WaitForSeconds(0.6f);
        Vector3 posL = rb.position; Evt("pose", "distance oeil-centre du super ver " + Vector3.Distance(tete.position, centre()).ToString("F2", C) + " m");
        Point("F", posL, rig.eulerAngles.y + lacetTete);
        if (cfg.fantome) yield return Jusqua(157.5f); else yield return HiSur("SuperWorm", 157.45f, 1.5f);
        yield return Jusqua(162f);

        // Demi-tour vers le nid
        etape = "retour";
        float capN = cfg.fantome ? Cap() + 130f : Mathf.Atan2(nid.x - posL.x, nid.z - posL.z) * Mathf.Rad2Deg;
        Vector3 versNid = posL + Dir(capN) * 100f + Vector3.up * 16f; regard = () => versNid + Plat(rb.position - posL);
        manuel = true; vol = Vol.Croisiere; sansEvitement = true;
        Evt("pilote", "demi-tour de " + Mathf.DeltaAngle(rig.eulerAngles.y + lacetTete, capN).ToString("F0", C) + " degrés vers le nid");
        for (float t = 164.6f; t < 172f; t += 1.35f) yield return Battre(t);
        yield return Jusqua(cfg.dureeMax);
        if (cfg.fantome) yield break;
    }

    // Cherche où poser la trajectoire fantôme sur le terrain généré, sans toucher un décor
    IEnumerator Placer()
    {
        yield return null;
        var chemin = new List<Vector3>(); var pt = new Dictionary<string, Vector3>();
        foreach (string l in File.ReadAllLines(Path.Combine(cfg.dossier, FichierPoints)))
        { var m = l.Split(';'); pt[m[0]] = new Vector3(float.Parse(m[1], C), float.Parse(m[2], C), float.Parse(m[3], C)); }
        Vector3 der = Vector3.one * 1e6f;
        foreach (string l in File.ReadAllLines(cfg.trace))
        {
            var m = l.Split(';'); if (m[0] == "t" || float.Parse(m[0], C) < 0f) continue;
            Vector3 q = new Vector3(float.Parse(m[1], C), float.Parse(m[2], C) + 0.5f, float.Parse(m[3], C));
            if ((q - der).magnitude > 2.2f) { chemin.Add(q); der = q; }
        }
        chemin.Sort((u, w) => u.y.CompareTo(w.y));      // le plus bas d'abord : là où le décor est dense
        foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            if (!Gene(c)) c.enabled = false;
        Physics.SyncTransforms();
        var res = new List<KeyValuePair<float, string>>(); int essais = 0, n = 0; var tampon = new Collider[64];
        float r0 = 2.5f;
        Vector3 soleil = Vector3.down; foreach (var li in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (li.type == LightType.Directional) soleil = li.transform.forward;
        float azSoleil = Mathf.Atan2(soleil.x, soleil.z) * Mathf.Rad2Deg; Evt("placer", "azimut de la lumière " + azSoleil + ", direction " + soleil);
        for (int cap = 0; cap < 360; cap += 4)
        {
            float ds = Mathf.Abs(Mathf.DeltaAngle(cap + pt["A"].y, azSoleil)); if (ds > 60f) continue;
            var q = Quaternion.Euler(0f, cap, 0f);
            for (float x = -420f; x <= 420f; x += 6f) for (float z = -420f; z <= 420f; z += 6f)
            {
                essais++; Vector3 o = new Vector3(x, 0f, z); bool ok = true;
                Vector3 S = o + q * new Vector3(pt["S"].x, 0f, pt["S"].z), L = o + q * new Vector3(pt["F"].x, 0f, pt["F"].z);
                if (Mathf.Abs(S.x) > 440f || Mathf.Abs(S.z) > 440f) continue;
                // Le nid doit être derrière la joueuse après le super ver
                float capL = pt["F"].y + cap, capN = Mathf.Atan2(-L.x, -L.z) * Mathf.Rad2Deg, dn = Mathf.Abs(Mathf.DeltaAngle(capL, capN));
                if (dn < 95f || L.magnitude < 90f || L.magnitude > 330f) continue;
                foreach (var c in chemin)
                {
                    Vector3 w = o + q * c; if (Mathf.Abs(w.x) > 480f || Mathf.Abs(w.z) > 480f) { ok = false; break; }
                    if (Physics.CheckSphere(w, w.y < 2.2f ? 1.9f : r0, ~0, QueryTriggerInteraction.Ignore)) { ok = false; break; }
                }
                if (!ok) continue;
                Vector3 A = o + q * new Vector3(pt["A"].x, 0f, pt["A"].z), B = o + q * new Vector3(pt["B"].x, 0f, pt["B"].z);
                if (Physics.CheckSphere(A + Vector3.up, 4.5f) || Physics.CheckSphere(B + Vector3.up, 4.5f)) continue;
                n++;
                bool ombre = Physics.Raycast(A + Vector3.up, -soleil, 200f) || Physics.Raycast(B + Vector3.up, -soleil, 200f);
                Vector3 dA = Dir(pt["A"].y + cap), dB = Dir(pt["B"].y + cap), dS = Dir(pt["S"].y + cap);
                bool cacheA = Physics.SphereCast(A + Vector3.up, 0.9f, (-dA * 60f + Vector3.up * 7.5f).normalized, out _, 60f);
                bool cacheB = Physics.SphereCast(B + Vector3.up, 0.9f, -dB, out _, 46f);
                bool cacheS = Physics.SphereCast(S + Vector3.up * 1.5f, 1f, (-dS * 100f + Vector3.up * 12f).normalized, out _, 100f);
                Vector3 vN = Dir(Mathf.Atan2(-L.x, -L.z) * Mathf.Rad2Deg); bool cacheN = Physics.SphereCast(L + Vector3.up * 3.2f, 2.8f, (vN * 45f + Vector3.up * 19f).normalized, out _, 55f);
                int fondA = 0; for (int k = -2; k <= 2; k++) if (Physics.Raycast(A + Vector3.up, Quaternion.Euler(0f, k * 14f, 0f) * dA, 22f)) fondA++;
                int ns = Physics.OverlapSphereNonAlloc(S, 26f, tampon), ns2 = Physics.OverlapSphereNonAlloc(S, 14f, tampon);
                int nl = Physics.OverlapSphereNonAlloc(L + Dir(capN) * 14f + Vector3.up * 6f, 7f, tampon);
                float cout = ns + 3f * ns2 + 3f * nl + Mathf.Abs(dn - 135f) * 0.03f + ds * 0.04f + (ombre ? 6f : 0f) + (cacheA ? 6f : 0f) + (cacheB ? 6f : 0f) + (cacheS ? 5f : 0f) + (cacheN ? 9f : 0f) + fondA;
                res.Add(new KeyValuePair<float, string>(cout, string.Format(C, "graine {0} ox {1} oz {2} cap {3} cout {4:F1} ns {5} ns2 {6} nl {7} nid {8:F0} m, demi-tour {9:F0}, soleil {10:F0} ombre {11} cacheA {12} cacheB {13} cacheS {14} cacheN {15} fond {16}", cfg.graine, x, z, cap, cout, ns, ns2, nl, L.magnitude, dn, ds, ombre, cacheA, cacheB, cacheS, cacheN, fondA)));
            }
        }
        res.Sort((u, w) => u.Key.CompareTo(w.Key));
        var sb = new StringBuilder("graine " + cfg.graine + " essais " + essais + " libres " + n + "\n");
        for (int i = 0; i < Mathf.Min(12, res.Count); i++) sb.AppendLine(res[i].Value);
        File.AppendAllText(Path.Combine(cfg.dossier, "placements.txt"), sb.ToString());
    }

    // Point de l'oisillon visible depuis l'oeil (les trois se cachent en partie)
    Vector3 MeilleurPoint(Collider col)
    {
        Vector3 c = col.transform.Find("BodyVisuals/Body").position, meilleur = c; float m = 0f;
        Vector3 av = (c - tete.position).normalized, dr = Vector3.Cross(Vector3.up, av).normalized;
        for (float dx = -0.9f; dx <= 0.9f; dx += 0.075f)
            for (float dy = -0.9f; dy <= 1f; dy += 0.075f)
            {
                Vector3 q = c + dr * dx + Vector3.up * dy; float ok = 0f;
                for (int k = 0; k < 17; k++)
                {
                    float r = k == 0 ? 0f : k < 9 ? 0.07f : 0.14f, an = k * Mathf.PI / 4f;
                    Vector3 o = dr * Mathf.Cos(an) * r + Vector3.up * Mathf.Sin(an) * r;
                    if (Physics.Raycast(tete.position, q + o - tete.position, out RaycastHit h, voix.distance, voix.layers) && h.collider.transform == col.transform) ok++;
                }
                ok -= new Vector2(dx, dy).magnitude * 2f;
                if (ok > m) { m = ok; meilleur = q; }
            }
        Evt("pilote", col.name + " : point visé " + (meilleur - c) + ", visibilité " + m.ToString("F1", C) + "/17");
        return meilleur;
    }
}
#endif
