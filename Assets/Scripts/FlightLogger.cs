using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

/*
 * Enregistre TOUT un test au rig et vérifie le contrôleur en direct.
 * À placer sur le XR Origin, à côté de XRBirdControllerV2.
 *
 * Trois fichiers CSV (séparateur ';', décimales '.') dans le dossier écrit dans la console :
 *
 *  vol_<date>_frames.csv      une ligne par frame
 *      - position TRACKÉE brute (repère du casque/XR) et rotation de la tête et des deux mains,
 *        + état de tracking de chaque appareil ;
 *      - déplacement depuis la frame précédente sur deux niveaux, décomposé en
 *        longitudinal (vers l'avant du rig), latéral (vers la droite) et vertical :
 *          PHYSIQUE = ce que la personne a fait (espace de tracking brut, indépendant du vol
 *                     et des recalages de hauteur du CameraOffset)
 *          MONDE    = ce que l'oiseau a fait dans la scène ;
 *      - vitesse de l'oiseau, état sol / plané, hauteur des yeux, distance au nid.
 *
 *  vol_<date>_battements.csv  une ligne par battement détecté aux bras
 *      - vecteur de déplacement RÉEL de chaque main entre le début et la fin de la descente
 *        (long / lat / vert), norme, vitesse moyenne, part verticale, asymétrie ;
 *      - force calculée, ratio, durée, et réponse de l'oiseau (vy avant / vy max 0.6 s après).
 *
 *  vol_<date>_tests.csv       tests automatiques
 *      - ECHEC : chaque échec (30 premiers par test) avec l'instant et la valeur ;
 *      - BILAN : à la fin, pour chaque test, nombre de cas, échecs, taux, tolérance, verdict.
 *      Le bilan est aussi écrit dans la console.
 */
[RequireComponent(typeof(XRBirdControllerV2))]
[DefaultExecutionOrder(100)]   // après XRBirdControllerV2 : le battement tombe sur la bonne frame
public class FlightLogger : MonoBehaviour
{
    public bool actif = true;
    public Transform nid;                    // optionnel : distance et hauteur par rapport au nid
    [Tooltip("Dossier des CSV, relatif au dossier du projet (ou chemin absolu).\n"
           + "Par défaut Logs/FlightLogger, déjà ignoré par git. Dans un build (casque autonome) : Application.persistentDataPath.")]
    public string dossier = "Logs/FlightLogger";
    public int echecsDetaillesParTest = 30;

    [Header("Seuils des tests")]
    public float dtMax = 1f / 45f;           // s : frame plus longue = saccade en VR
    public float sautTrackingMax = 0.25f;    // m par frame : au-delà = saut de tracking
    public float partVerticaleMin = 0.7f;    // battement : |vertical| / |vecteur| minimal
    public float asymetrieMax = 0.4f;        // battement : écart d'amplitude G/D relatif
    public float reponseVyMin = 0.3f;        // m/s : gain de vy attendu après un battement en vol
    public float dureeReponse = 0.6f;        // s : fenêtre d'observation de la réponse

    // ==================================================
    private XRBirdControllerV2 oiseau;
    private StreamWriter csvFrames, csvBattements, csvTests;
    private readonly StringBuilder sb = new StringBuilder(1024);
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private float prochainFlush;
    private float battementFrame = -1f;
    private bool premiereFrame = true;
    private bool termine;

    private Vector3 prevTete, prevG, prevD, prevMonde;   // tête/mains : espace de tracking
    private float dernierePoussee = -10f;

    private SourceTracking trackTete, trackG, trackD;

    /*
     * État de tracking lu comme le fait le XR Interaction Toolkit : via l'entrée "Tracking State"
     * du TrackedPoseDriver (Input System) posé par XRI sur la caméra et chaque manette.
     * Si cette entrée n'est liée à rien (cas des manettes du rig actuel), on lit le même contrôle
     * Input System que les actions XRI ("XRI Left/Tracking State" : <XRController>{LeftHand}/trackingState).
     */
    private class SourceTracking
    {
        private readonly InputAction action;
        private readonly bool proprietaire;   // action créée ici : à libérer à la fin
        private bool dejaVu;
        public string origine;

        public SourceTracking(Transform t, string cheminSecours)
        {
            var tpd = t != null ? t.GetComponent<TrackedPoseDriver>() : null;
            InputAction a = tpd != null ? tpd.trackingStateInput.action : null;
            if (a != null && a.bindings.Count > 0)
            {
                action = a;
                if (!a.enabled) a.Enable();
                origine = "TrackedPoseDriver(" + t.name + ")";
            }
            else
            {
                action = new InputAction(t != null ? t.name + " tracking" : "tracking",
                                         InputActionType.Value, cheminSecours, expectedControlType: "Integer");
                action.Enable();
                proprietaire = true;
                origine = cheminSecours;
            }
        }

        // suivi : 1 = position et rotation suivies, 0 = perdu (ou appareil déconnecté après avoir été vu),
        //         -1 = appareil jamais vu (simulateur, clavier) : test ignoré.
        // etat  : InputTrackingState brut (1 = position, 2 = rotation, 3 = les deux, ...), -1 si absent.
        public int Lire(out int etat)
        {
            etat = -1;
            InputControl controle = action.activeControl;
            if (controle == null && action.controls.Count > 0) controle = action.controls[0];
            if (controle == null || !controle.device.added) return dejaVu ? 0 : -1;

            dejaVu = true;
            etat = controle is InputControl<int> ci ? ci.ReadValue() : action.ReadValue<int>();
            const int requis = (int)(InputTrackingState.Position | InputTrackingState.Rotation);
            return (etat & requis) == requis ? 1 : 0;
        }

        public void Liberer()
        {
            if (proprietaire) action.Dispose();
        }
    }

    private class BattementEnAttente
    {
        public float t, vy0, vyMax;
        public bool enVol;
        public XRBirdControllerV2.InfoBattement info;
    }
    private readonly List<BattementEnAttente> enAttente = new List<BattementEnAttente>();

    // ---------------- tests ----------------
    private class Test
    {
        public string nom, description;
        public float tolerance;    // taux d'échec accepté (0..1)
        public int nb, echecs;
        public bool info;          // test sur la façon de battre, pas sur le code
    }
    private readonly Dictionary<string, Test> tests = new Dictionary<string, Test>();
    private readonly List<string> ordreTests = new List<string>();

    void DeclarerTests()
    {
        T("tracking_tete", "casque suivi par le tracking", 0.01f);
        T("tracking_mainG", "manette gauche suivie", 0.01f);
        T("tracking_mainD", "manette droite suivie", 0.01f);
        T("saut_tracking", "aucune main/tête ne saute de plus de sautTrackingMax en une frame", 0.005f);
        T("dt_frame", "durée de frame <= dtMax (pas de saccade)", 0.05f);
        T("valeurs_finies", "positions et vitesses sans NaN/Infini", 0f);
        T("yeux_au_dessus_sol", "les yeux restent au-dessus du sol (+ marge)", 0f);
        T("vitesse_montee_max", "vy <= vitesseMonteeMax (si activée)", 0f);
        T("vitesse_horizontale_max", "vitesse horizontale <= maxAvantVitesse", 0f);
        T("battement_force_coherente", "force recalculée depuis les vecteurs = force du contrôleur", 0f);
        T("battement_reponse", "en vol, un battement accepté augmente vy d'au moins reponseVyMin", 0.1f);
        T("battement_accepte", "le battement dépasse minBattementDetecteRation", 0.3f, true);
        T("battement_vertical", "le geste est surtout vertical (part >= partVerticaleMin)", 0.3f, true);
        T("battement_symetrique", "amplitudes G/D proches (asymétrie <= asymetrieMax)", 0.3f, true);
    }

    void T(string nom, string description, float tolerance, bool info = false)
    {
        tests[nom] = new Test { nom = nom, description = description, tolerance = tolerance, info = info };
        ordreTests.Add(nom);
    }

    void Verifier(string nom, bool ok, float valeur, float seuil, string detail = "")
    {
        Test test = tests[nom];
        test.nb++;
        if (ok) return;
        test.echecs++;
        if (test.echecs <= echecsDetaillesParTest && csvTests != null)
            csvTests.WriteLine("ECHEC;" + F(Time.time) + ";" + nom + ";" + F(valeur) + ";" + F(seuil) + ";;;;;;" + detail);
    }

    // ==================================================
    // DÉMARRAGE
    // ==================================================
    void Start()
    {
        if (!actif) return;
        oiseau = GetComponent<XRBirdControllerV2>();
        oiseau.OnBattement += f => battementFrame = f;
        oiseau.OnBattementDetaille += SurBattement;
        DeclarerTests();

        trackTete = new SourceTracking(oiseau.teteControl, "<XRHMD>/trackingState");
        trackG = new SourceTracking(oiseau.aileGaucheControl, "<XRController>{LeftHand}/trackingState");
        trackD = new SourceTracking(oiseau.aileDroiteControl, "<XRController>{RightHand}/trackingState");

        string dir = DossierSortie();
        Directory.CreateDirectory(dir);
        string baseNom = Path.Combine(dir, "vol_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss"));

        csvFrames = new StreamWriter(baseNom + "_frames.csv", false, Encoding.UTF8);
        csvBattements = new StreamWriter(baseNom + "_battements.csv", false, Encoding.UTF8);
        csvTests = new StreamWriter(baseNom + "_tests.csv", false, Encoding.UTF8);

        csvFrames.WriteLine(string.Join(";", new[] {
            "t", "dt",
            EnTete("tete_track"), EnTete("tete_rot"), "tete_suivi", "tete_etat",
            EnTete("mainG_track"), EnTete("mainG_rot"), "mainG_suivi", "mainG_etat",
            EnTete("mainD_track"), EnTete("mainD_rot"), "mainD_suivi", "mainD_etat",
            EnTete("tete_rig"), EnTete("mainG_rig"), EnTete("mainD_rig"),
            "phys_tete_long", "phys_tete_lat", "phys_tete_vert",
            "phys_mainG_long", "phys_mainG_lat", "phys_mainG_vert",
            "phys_mainD_long", "phys_mainD_lat", "phys_mainD_vert",
            EnTete("monde_pos"),
            "monde_long", "monde_lat", "monde_vert",
            "v_long", "v_lat", "v_vert", "v_horiz",
            "cap_deg", "surSol", "plane", "virage", "hauteurYeux",
            "distNidH", "hauteurSurNid", "battement" }));

        csvBattements.WriteLine(string.Join(";", new[] {
            "t", "force", "ratio", "duree",
            EnTete("G_debut"), EnTete("G_fin"), "G_long", "G_lat", "G_vert", "G_norme", "G_vitesse", "G_partVert",
            EnTete("D_debut"), EnTete("D_fin"), "D_long", "D_lat", "D_vert", "D_norme", "D_vitesse", "D_partVert",
            "asymetrie", "enVol", "vy_avant", "vy_max_apres", "delta_vy" }));

        csvTests.WriteLine("type;t;test;valeur;seuil;nb;echecs;taux;tolerance;verdict;detail");

        Debug.Log("[FlightLogger] enregistrement : " + baseNom + "_*.csv\n  tracking (XRI) : tête = "
                  + trackTete.origine + ", gauche = " + trackG.origine + ", droite = " + trackD.origine);
    }

    string DossierSortie()
    {
#if UNITY_EDITOR
        // Dossier du projet = parent de Assets
        string projet = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (string.IsNullOrEmpty(dossier)) return projet;
        return Path.IsPathRooted(dossier) ? dossier : Path.GetFullPath(Path.Combine(projet, dossier));
#else
        if (!string.IsNullOrEmpty(dossier) && Path.IsPathRooted(dossier)) return dossier;
        return Path.Combine(Application.persistentDataPath, string.IsNullOrEmpty(dossier) ? "" : dossier);
#endif
    }

    static string EnTete(string p) => p + "_x;" + p + "_y;" + p + "_z";

    // ==================================================
    // CHAQUE FRAME
    // ==================================================
    void Update()
    {
        if (csvFrames == null || !oiseau.Calibre) return;

        Transform tete = oiseau.teteControl, g = oiseau.aileGaucheControl, d = oiseau.aileDroiteControl;
        float dt = Time.deltaTime;

        // Repère du rig : z = longitudinal (avant), x = latéral (droite), y = vertical
        Vector3 teteRig = transform.InverseTransformPoint(tete.position);
        Vector3 gRig = transform.InverseTransformPoint(g.position);
        Vector3 dRig = transform.InverseTransformPoint(d.position);
        Vector3 monde = transform.position;

        // Espace de tracking brut (localPosition sous le CameraOffset, mêmes axes que le rig) :
        // ce que le corps a fait, sans les recalages de hauteur faits par le contrôleur
        Vector3 teteTrack = tete.localPosition, gTrack = g.localPosition, dTrack = d.localPosition;

        if (premiereFrame)
        {
            prevTete = teteTrack; prevG = gTrack; prevD = dTrack; prevMonde = monde;
            premiereFrame = false;
        }

        Vector3 dTete = teteTrack - prevTete, dG = gTrack - prevG, dD = dTrack - prevD;

        // Déplacement de l'oiseau dans le monde, projeté sur les axes du rig
        Vector3 avant = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 droite = Vector3.Cross(Vector3.up, avant);
        Vector3 dMonde = monde - prevMonde;
        Vector3 v = oiseau.Vitesse;

        float distH = -1f, dy = 0f;
        if (nid != null)
        {
            Vector3 dn = monde - nid.position;
            dy = dn.y; dn.y = 0f; distH = dn.magnitude;
        }

        int suiviTete = trackTete.Lire(out int etatTete);
        int suiviG = trackG.Lire(out int etatG);
        int suiviD = trackD.Lire(out int etatD);

        // ---------------- ligne CSV ----------------
        sb.Clear();
        A(Time.time); A(dt);
        A(teteTrack); A(tete.localEulerAngles); sb.Append(suiviTete).Append(';').Append(etatTete).Append(';');
        A(gTrack); A(g.localEulerAngles); sb.Append(suiviG).Append(';').Append(etatG).Append(';');
        A(dTrack); A(d.localEulerAngles); sb.Append(suiviD).Append(';').Append(etatD).Append(';');
        A(teteRig); A(gRig); A(dRig);
        A(dTete.z); A(dTete.x); A(dTete.y);
        A(dG.z); A(dG.x); A(dG.y);
        A(dD.z); A(dD.x); A(dD.y);
        A(monde);
        A(Vector3.Dot(dMonde, avant)); A(Vector3.Dot(dMonde, droite)); A(dMonde.y);
        A(Vector3.Dot(v, avant)); A(Vector3.Dot(v, droite)); A(v.y); A(new Vector2(v.x, v.z).magnitude);
        A(transform.eulerAngles.y);
        sb.Append(oiseau.SurSol ? 1 : 0).Append(';');
        sb.Append(oiseau.Plane ? 1 : 0).Append(';');
        A(oiseau.TauxVirage); A(oiseau.HauteurYeux);
        A(distH); A(dy);
        sb.Append(battementFrame >= 0f ? F(battementFrame) : "");
        csvFrames.WriteLine(sb.ToString());
        battementFrame = -1f;

        // ---------------- tests par frame ----------------
        if (suiviTete >= 0) Verifier("tracking_tete", suiviTete == 1, suiviTete, 1);
        if (suiviG >= 0) Verifier("tracking_mainG", suiviG == 1, suiviG, 1);
        if (suiviD >= 0) Verifier("tracking_mainD", suiviD == 1, suiviD, 1);

        float saut = Mathf.Max(dTete.magnitude, Mathf.Max(dG.magnitude, dD.magnitude));
        Verifier("saut_tracking", saut <= sautTrackingMax, saut, sautTrackingMax);
        Verifier("dt_frame", dt <= dtMax, dt, dtMax);

        bool fini = Fini(monde) && Fini(v) && Fini(teteRig) && Fini(gRig) && Fini(dRig);
        Verifier("valeurs_finies", fini, fini ? 1 : 0, 1);

        // Yeux au-dessus du sol : on cherche le sol sous les PIEDS du rig (départ dans le corps, sous les yeux,
        // pour ne pas prendre une branche ou un oisillon au niveau de la tête pour le sol)
        if (SolSous(transform.position + Vector3.up * oiseau.rayonCorps, out RaycastHit hit))
        {
            float hauteur = tete.position.y - hit.point.y;
            float seuil = oiseau.margeYeuxSol - 0.02f;
            Verifier("yeux_au_dessus_sol", hauteur >= seuil, hauteur, seuil, hit.collider.name);
        }

        // Le plafond ne s'applique que pendant la poussée (+ 0.1 s de marge entre Update et FixedUpdate)
        if (oiseau.PousseeActive) dernierePoussee = Time.time;
        if (oiseau.vitesseMonteeMax > 0f && !oiseau.SurSol && Time.time - dernierePoussee <= 0.1f)
            Verifier("vitesse_montee_max", v.y <= oiseau.vitesseMonteeMax + 0.05f, v.y, oiseau.vitesseMonteeMax);

        float vh = new Vector2(v.x, v.z).magnitude;
        Verifier("vitesse_horizontale_max", vh <= oiseau.maxAvantVitesse + 0.05f, vh, oiseau.maxAvantVitesse);

        // ---------------- réponse aux battements ----------------
        for (int i = enAttente.Count - 1; i >= 0; i--)
        {
            BattementEnAttente b = enAttente[i];
            b.vyMax = Mathf.Max(b.vyMax, v.y);
            if (Time.time - b.t >= dureeReponse)
            {
                EcrireBattement(b);
                enAttente.RemoveAt(i);
            }
        }

        prevTete = teteTrack; prevG = gTrack; prevD = dTrack; prevMonde = monde;

        if (Time.unscaledTime >= prochainFlush)
        {
            prochainFlush = Time.unscaledTime + 2f;   // si l'appli plante, on perd au plus 2 s
            csvFrames.Flush(); csvBattements.Flush(); csvTests.Flush();
        }
    }

    // ==================================================
    // BATTEMENTS
    // ==================================================
    void SurBattement(XRBirdControllerV2.InfoBattement info)
    {
        if (csvBattements == null) return;
        float vy = oiseau.Vitesse.y;
        enAttente.Add(new BattementEnAttente
        {
            t = Time.time, vy0 = vy, vyMax = vy, enVol = !oiseau.SurSol, info = info
        });
    }

    void EcrireBattement(BattementEnAttente b)
    {
        var i = b.info;
        Vector3 vg = i.finG - i.debutG, vd = i.finD - i.debutD;
        float ampG = -vg.y, ampD = -vd.y;
        float asym = Mathf.Abs(ampG - ampD) / Mathf.Max(0.001f, Mathf.Max(ampG, ampD));
        float partG = Mathf.Abs(vg.y) / Mathf.Max(0.001f, vg.magnitude);
        float partD = Mathf.Abs(vd.y) / Mathf.Max(0.001f, vd.magnitude);
        float duree = Mathf.Max(0.001f, i.duree);
        float deltaVy = b.vyMax - b.vy0;

        sb.Clear();
        A(b.t); A(i.force); A(i.ratio); A(i.duree);
        A(i.debutG); A(i.finG); A(vg.z); A(vg.x); A(vg.y); A(vg.magnitude); A(vg.magnitude / duree); A(partG);
        A(i.debutD); A(i.finD); A(vd.z); A(vd.x); A(vd.y); A(vd.magnitude); A(vd.magnitude / duree); A(partD);
        A(asym); sb.Append(b.enVol ? 1 : 0).Append(';');
        A(b.vy0); A(b.vyMax); sb.Append(F(deltaVy));
        csvBattements.WriteLine(sb.ToString());

        // ---- tests ----
        float ratioRecalc = Mathf.Min(ampG, ampD) / Mathf.Max(0.001f, oiseau.TailleBras);
        float forceRecalc = ratioRecalc >= oiseau.minBattementDetecteRation
            ? Mathf.InverseLerp(oiseau.minBattementDetecteRation, oiseau.maxBattementDetecteRation, ratioRecalc)
            : 0f;
        Verifier("battement_force_coherente", Mathf.Abs(forceRecalc - i.force) <= 0.01f,
                 forceRecalc, i.force, "ratio " + F(ratioRecalc) + " vs " + F(i.ratio));

        Verifier("battement_accepte", i.force > 0f, i.ratio, oiseau.minBattementDetecteRation);
        Verifier("battement_vertical", Mathf.Min(partG, partD) >= partVerticaleMin,
                 Mathf.Min(partG, partD), partVerticaleMin);
        Verifier("battement_symetrique", asym <= asymetrieMax, asym, asymetrieMax);

        if (b.enVol && i.force > 0.2f)
        {
            bool plafond = oiseau.vitesseMonteeMax > 0f && b.vyMax >= oiseau.vitesseMonteeMax - 0.05f;
            Verifier("battement_reponse", deltaVy >= reponseVyMin || plafond, deltaVy, reponseVyMin,
                     "force " + F(i.force));
        }
    }

    // ==================================================
    // FIN : bilan des tests
    // ==================================================
    void OnApplicationQuit() => Terminer();
    void OnDestroy() => Terminer();

    void Terminer()
    {
        if (termine || csvFrames == null) return;
        termine = true;

        foreach (var b in enAttente) EcrireBattement(b);
        enAttente.Clear();

        var console = new StringBuilder("[FlightLogger] BILAN DES TESTS\n");
        foreach (string nom in ordreTests)
        {
            Test t = tests[nom];
            string verdict;
            float taux = t.nb > 0 ? (float)t.echecs / t.nb : 0f;
            if (t.nb == 0) verdict = "NON_TESTE";
            else if (taux <= t.tolerance) verdict = "OK";
            else verdict = t.info ? "A_REVOIR" : "ECHEC";

            csvTests.WriteLine("BILAN;" + F(Time.time) + ";" + nom + ";;;" + t.nb + ";" + t.echecs + ";"
                               + F(taux) + ";" + F(t.tolerance) + ";" + verdict + ";" + t.description);
            console.AppendLine($"  {verdict,-10} {nom,-27} {t.echecs}/{t.nb} échecs ({taux:P1}, tolérance {t.tolerance:P0})");
        }
        Debug.Log(console.ToString());

        csvFrames.Close(); csvBattements.Close(); csvTests.Close();
        trackTete?.Liberer(); trackG?.Liberer(); trackD?.Liberer();
        csvFrames = csvBattements = csvTests = null;
    }

    // ==================================================
    // OUTILS
    // ==================================================
    bool SolSous(Vector3 origine, out RaycastHit plusProche)
    {
        plusProche = default;
        float meilleur = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(origine, Vector3.down, 50f, oiseau.masqueSol, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.distance >= meilleur) continue;
            if (h.normal.y < oiseau.penteMaxSol) continue;   // mur, tronc : pas un sol
            meilleur = h.distance;
            plusProche = h;
        }
        return meilleur < float.MaxValue;
    }


    static bool Fini(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
                                   || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

    static string F(float x) => x.ToString("0.####", C);
    void A(float x) => sb.Append(F(x)).Append(';');
    void A(Vector3 v) { A(v.x); A(v.y); A(v.z); }
}
