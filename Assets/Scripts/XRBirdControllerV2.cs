using UnityEngine;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using System.Collections;
using InputDevice = UnityEngine.XR.InputDevice;
using CommonUsages = UnityEngine.XR.CommonUsages;

/*
 * Version 2 du contrÃ´leur d'oiseau (testÃ©e dans la scÃ¨ne TestVol2).
 *
 * Rigidbody NON kinematic, SANS gravitÃ© Unity : c'est ce script qui calcule
 * rb.linearVelocity, la physique ne gÃ¨re que les collisions.
 *
 * Changements par rapport Ã  XRBirdController :
 *  1. Trajectoire en cloche : la vitesse avant est conservÃ©e aprÃ¨s un battement,
 *     une "gravitÃ©" courbe la trajectoire (parabole) au lieu d'une chute verticale.
 *     Bras en T (Ã©cartÃ©s Ã  l'horizontale) = vol planÃ© : descente lente, vitesse avant entretenue.
 *  2. Plus d'enfoncement dans le sol : le pivot du rig est aux pieds, la capsule est
 *     recalculÃ©e pour que les yeux soient Ã  HauteurYeuxOiseauxVoulue au-dessus du sol,
 *     et les yeux ne peuvent jamais descendre sous le sol (+ marge).
 *  3. Au sol : simulation "sur chaise". On marche avec le trackpad / joystick, dans la
 *     direction du regard (et non plus selon l'axe fixÃ© Ã  la calibration).
 *     La poussÃ©e des battements part aussi dans la direction du regard.
 *  4. (11/12) Mode "Planeur" (par dÃ©faut) : vol SANS FATIGUE.
 *     - En l'air on plane toujours (inutile de tenir les bras en T).
 *     - Inclinaison des poignets (pointe des manettes vers le haut / le bas) = tangage :
 *       poignets vers le bas = piquÃ© (on prend de la vitesse), vers le haut = on remonte
 *       en convertissant la vitesse en altitude. Trop lent = dÃ©crochage, la gravitÃ© reprend
 *       le dessus : trajectoire en cloche naturelle. Trackpad haut/bas ou flÃ¨ches = idem.
 *     - Un battement, mÃªme petit, ajoute de l'Ã©nergie : quelques battements tranquilles
 *       (1 toutes les 2-3 s) suffisent pour monter au nid ou garder l'altitude.
 *     - La position neutre des poignets est rÃ©apprise au sol ; gÃ¢chette de prise (grip)
 *       ou touche C = recentrer en vol.
 *     - DÃ©collage : un battement au sol (mÃªme petit) lance l'oiseau Ã  7 m/s avec une
 *       montÃ©e assistÃ©e de 3 s sans dÃ©crochage (~4 m de haut, ~12 s de planÃ©).
 *     RÃ©glages validÃ©s hors Unity par Tools/SimVol/sim_planeur.py.
 *     Mode "Classique" = comportement du 8/12 (bras en T pour planer).
 */
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class XRBirdControllerV2 : MonoBehaviour
{
    [Header("RÃ©fÃ©rences XR")]
    public Transform teteControl;
    public Transform aileGaucheControl;   // Left Controller
    public Transform aileDroiteControl;   // Right Controller
    public Transform objetCameraOffset;

    public enum ModeVol { Classique, Planeur }

    [Header("Mode de vol")]
    [Tooltip("Planeur : vol sans fatigue pilotÃ© par l'inclinaison des poignets (11/12).\n"
           + "Classique : version du 8/12 (bras en T pour planer).")]
    public ModeVol modeVol = ModeVol.Planeur;

    [Header("Corps de l'oiseau")]
    public float HauteurYeuxOiseauxVoulue = 0.5f; // hauteur des yeux AU-DESSUS DU SOL (m)
    public float rayonCorps = 0.2f;               // rayon de la capsule
    public float margeYeuxSol = 0.15f;            // les yeux ne descendent jamais sous sol + marge
    public float distanceDetectionSol = 0.08f;    // tolÃ©rance pour se considÃ©rer posÃ©
    [Range(0f, 1f)]
    public float penteMaxSol = 0.6f;              // normale.y minimale d'une surface "sol" (nid, branche...)
    public LayerMask masqueSol = ~0;

    [Header("Battement")]
    public float minConsiderationDescente = 0.2f;   // m/s : seuil Ã  partir duquel on considÃ¨re que Ã§a descend
    public float minBattementDetecteRation = 0.3f;  // part du bras minimum parcourue pour un battement
    public float maxBattementDetecteRation = 1.0f;  // part du bras donnant un battement maximal

    [Header("PoussÃ©e (m/sÂ²)")]
    public float pousseeDuree = 0.3f;    // durÃ©e de la poussÃ©e pour un battement de 1 (s)
    public float maxPoussee = 5f;
    public float SupEnvolForce = 30f;    // vers le haut, au sol
    public float volHautForce = 30f;     // vers le haut, en vol
    public float volAvantForce = 10f;    // vers l'avant (direction du regard)
    public float maxAvantVitesse = 12f;  // vitesse horizontale max
    [Tooltip("CochÃ© : poussÃ©e constante pendant force x pousseeDuree (effet proportionnel Ã  la force).\n"
           + "DÃ©cochÃ© : comportement du 8/12 (effet ~ forceÂ², les battements rapprochÃ©s s'empilent).")]
    public bool pousseeLineaire = true;
    [Tooltip("m/s : vitesse de montÃ©e max pendant la poussÃ©e (confort VR). 0 = pas de limite.")]
    public float vitesseMonteeMax = 3f;

    [Header("Chute libre (trajectoire en cloche)")]
    public float gravite = 3f;           // m/sÂ² vers le bas quand on ne plane pas
    public float vitesseChuteMax = 8f;   // m/s : vitesse de chute limite
    public float freinageAvant = 0.15f;  // 1/s : perte de vitesse avant (faible = on garde l'Ã©lan)

    [Header("Vol planÃ© (bras en T)")]
    public float vitesseChutePlane = 0.8f; // m/s : descente en planÃ©
    public float vitessePlane = 6f;        // m/s : vitesse avant entretenue en planÃ©
    public float accelPlane = 2f;          // m/sÂ² pour rejoindre vitessePlane
    public float ecartMainsTMin = 1.0f;    // m : Ã©cart horizontal minimal entre les deux mains
    public float mainsSousTeteMax = 0.5f;  // m : mains au plus Ã  cette distance sous la tÃªte

    [Header("Planeur (mode Planeur)")]
    public float gravitePlaneur = 4f;            // m/sÂ²
    public float vitessePlaneCroisiere = 6f;     // m/s : vitesse d'Ã©quilibre en planÃ© neutre
    public float vitesseDecrochage = 3f;         // m/s : en dessous, plus de portance (cloche)
    public float anglePlaneDeg = 4.5f;           // pente de planÃ© neutre (~ 13 m d'avance par m perdu)
    public float angleMonteeMaxDeg = 30f;        // poignets Ã  fond vers le haut
    public float anglePiqueMaxDeg = 50f;         // poignets Ã  fond vers le bas
    public float vitesseTangageDeg = 90f;        // Â°/s : vitesse Ã  laquelle la trajectoire s'oriente
    public float vitesseMaxPlaneur = 16f;        // m/s
    [Tooltip("Â°/(m/s) : l'excÃ¨s de vitesse au-dessus de la croisiÃ¨re est converti en montÃ©e.\n"
           + "C'est ce qui fait qu'un battement fait monter mÃªme poignets Ã  plat.")]
    public float conversionVitesse = 5f;
    public float pousseeHautPlaneur = 12f;       // m/sÂ² vers le haut pendant un battement
    public float pousseeAvantPlaneur = 9f;       // m/sÂ² vers l'avant pendant un battement
    [Tooltip("Battements plus efficaces Ã  basse vitesse (dÃ©collage, remontÃ©e au nid). 1 = jusqu'Ã  x2.")]
    public float boostBasseVitesse = 1f;
    [Range(0f, 1f)]
    [Tooltip("Effet minimal d'un battement acceptÃ© : mÃªme un petit geste compte (anti-fatigue).")]
    public float forceMinBattement = 0.35f;
    public float vitesseMonteeMaxPlaneur = 5f;   // m/s : confort en ressource aprÃ¨s un piquÃ©
    [Range(0f, 1f)]
    [Tooltip("Battement pendant une chute : part de la vitesse de chute CONSERVÃ‰E (0.3 = on garde 30 %).\n"
           + "Le battement Â« rattrape Â» l'oiseau tout de suite (sensation de portance). 1 = dÃ©sactivÃ©.")]
    public float amortiChuteBattement = 0.3f;

    [Header("DÃ©collage (mode Planeur)")]
    [Tooltip("m/s : vitesse verticale donnÃ©e par le battement de dÃ©collage (battement maximal).")]
    public float vitesseEnvolHaut = 5f;
    [Tooltip("m/s : vitesse avant minimale au dÃ©collage (> croisiÃ¨re : la portance agit tout de suite).")]
    public float vitesseEnvolAvant = 7f;
    [Tooltip("Â° : montÃ©e assistÃ©e juste aprÃ¨s le dÃ©collage (s'estompe sur dureeEnvol).")]
    public float angleEnvolDeg = 25f;
    [Tooltip("s : pendant ce temps aprÃ¨s le dÃ©collage, pas de dÃ©crochage et montÃ©e assistÃ©e.")]
    public float dureeEnvol = 3f;

    [Header("Tangage : inclinaison des poignets (mode Planeur)")]
    public bool tangagePoignets = true;
    [Tooltip("Â° d'inclinaison des manettes (par rapport Ã  la position neutre) pour un tangage maximal")]
    public float angleTangagePoignets = 35f;
    [Range(0f, 0.5f)] public float zoneMorteTangage = 0.15f;
    public float lissageTangage = 6f;            // 1/s
    public bool inverserTangage = false;
    [Tooltip("Au sol, la position neutre des poignets suit la posture du joueur (1/s).")]
    public float recentrageAuSol = 1.5f;
    public Key toucheRecentrer = Key.C;
    [Tooltip("s : temps au sol avant de considÃ©rer l'oiseau posÃ© (un frÃ´lement ne coupe pas le vol).")]
    public float delaiPose = 0.25f;

    [Header("Tourner en vol")]
    public float maxDegreeTourner = 40f;          // degrÃ©s/s au maximum
    public float minConsiderationTourne = 0.15f;  // 15 % du bras : en dessous, on ignore
    public float maxConsiderationTourne = 0.8f;   // 80 % du bras : virage maximal

    [Header("Marche au sol (trackpad / joystick)")]
    public XRNode mainMarche = XRNode.LeftHand;
    public bool marcheExigeClic = false;  // Vive : true pour ne marcher qu'en appuyant sur le trackpad
    public float vitesseMarche = 1.5f;
    public float accelMarche = 10f;
    public float zoneMorte = 0.15f;

    [Header("Rotation par crans (main opposÃ©e)")]
    public bool rotationParCrans = true;
    public float angleCran = 30f;

    [Header("Actions Input System (prioritaires, marchent aussi avec le XR Device Simulator)")]
    public InputActionReference actionMarche;        // XRI Left Locomotion/Move
    public InputActionReference actionRotationCrans; // XRI Right Locomotion/Snap Turn

    [Header("Clavier (tests PC / simulateur)")]
    public bool clavierActif = true;
    public Key toucheBattement = Key.F;       // un battement de force 1
    public Key touchePlane = Key.LeftAlt;     // maintenir = bras en T
    // FlÃ¨ches : marcher au sol / tourner en vol (gauche-droite)

    // ==================================================
    // Ã‰TAT EXPOSÃ‰ (utilisÃ© par FlightFeedback)
    // ==================================================
    public event System.Action<float> OnBattement;  // force du battement (0..1)
    public bool SurSol => bSurSol;
    public bool Plane => bPlane;
    public bool Calibre => bCalibre;
    public Vector3 Vitesse => rb != null ? rb.linearVelocity : Vector3.zero;
    public float TauxVirage => tourne;               // -1..1
    public float TailleBras => tailleBras;
    public float HauteurYeux => hauteurYeuxActuelle;
    public bool PousseeActive => PousseeTimer > 0f;
    public float Tangage => tangage;                 // -1 (piquÃ©) .. 1 (montÃ©e)
    public bool Envole => envole;                    // Planeur : a battu depuis le dernier contact au sol

    // DÃ©tail d'un battement dÃ©tectÃ© aux bras (pas Ã©mis pour la touche clavier)
    public struct InfoBattement
    {
        public float force;          // 0..1 (0 = trop petit, ignorÃ©)
        public float ratio;          // amplitude / tailleBras
        public float duree;          // s : durÃ©e de la descente des bras
        public Vector3 debutG, finG; // positions des mains dans le repÃ¨re du rig
        public Vector3 debutD, finD;
    }
    public event System.Action<InfoBattement> OnBattementDetaille;

    [HideInInspector] public float decalageVertical; // dÃ©calage camÃ©ra additionnel (oscillation expÃ©rimentale)

    [Header("Debug (lecture seule)")]
    [SerializeField] private bool bSurSol;
    [SerializeField] private bool bPlane;
    [SerializeField] private float hauteurYeuxActuelle;
    [SerializeField] private float tangage;
    [SerializeField] private float angleTrajectoire;   // Â° (mode Planeur)
    [SerializeField] private float vitesseAir;         // m/s (mode Planeur)

    private Rigidbody rb;
    private CapsuleCollider capsule;
    private bool bCalibre;
    private float tailleBras;
    private float hauteurTeteCalibree;

    private float dernierPosGauche, dernierPosDroite;
    private bool battement;
    private float debutGaucheY, debutDroiteY;
    private Vector3 debutGauche, debutDroite;
    private float debutBattementTemps;
    private float tourne;
    private float PousseeTimer;
    private Vector3 directionPoussee;
    private bool crantArme = true;
    private float assistEnvol;                         // s restantes de montÃ©e assistÃ©e (Planeur)
    [SerializeField] private bool envole;              // Planeur : portance active seulement aprÃ¨s un battement
    private float neutrePoignets;
    private bool gripAvant;
    private float tempsAuSol;
    private static readonly XRNode[] mains = { XRNode.LeftHand, XRNode.RightHand };

    // ==================================================
    // INITIALISATION
    // ==================================================
    IEnumerator Start()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        // Le rig ne doit jamais Ãªtre penchÃ© : on ne garde que le cap (yaw)
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        rb.rotation = transform.rotation;   // sinon l'interpolation du Rigidbody remet l'ancienne inclinaison

        rb.isKinematic = false;
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        ConfigurerCapsule();

        yield return new WaitForSeconds(0.5f); // attendre le tracking du casque et des contrÃ´leurs
        Calibration();
    }

    // Pivot du rig = pieds de l'oiseau. La capsule va des pieds jusqu'au-dessus des yeux.
    void ConfigurerCapsule()
    {
        float hauteur = Mathf.Max(HauteurYeuxOiseauxVoulue + 0.05f, 2f * rayonCorps);
        capsule.direction = 1;
        capsule.radius = rayonCorps;
        capsule.height = hauteur;
        capsule.center = new Vector3(0f, hauteur * 0.5f, 0f);
    }

    public void Calibration()
    {
        hauteurTeteCalibree = teteControl.localPosition.y; // hauteur rÃ©elle des yeux (assis)
        tailleBras = Mathf.Max(hauteurTeteCalibree * 0.5f, 0.3f);

        dernierPosGauche = transform.InverseTransformPoint(aileGaucheControl.position).y;
        dernierPosDroite = transform.InverseTransformPoint(aileDroiteControl.position).y;

        // On ramÃ¨ne la camÃ©ra au centre du rig (au-dessus des pieds)
        Vector3 teteLocal = transform.InverseTransformPoint(teteControl.position);
        objetCameraOffset.localPosition -= new Vector3(teteLocal.x, 0f, teteLocal.z);

        neutrePoignets = AnglePoignets();

        AjusterHauteurYeux();
        bCalibre = true;
    }

    // AppelÃ© chaque frame : l'XR Origin peut rÃ©Ã©crire la hauteur de l'offset,
    // et on empÃªche les yeux de passer sous le sol si on se penche.
    void AjusterHauteurYeux()
    {
        Vector3 p = objetCameraOffset.localPosition;
        p.y = HauteurYeuxOiseauxVoulue - hauteurTeteCalibree + decalageVertical;

        float yeux = p.y + teteControl.localPosition.y; // hauteur des yeux au-dessus des pieds
        if (yeux < margeYeuxSol)
            p.y += margeYeuxSol - yeux;

        objetCameraOffset.localPosition = p;
        hauteurYeuxActuelle = p.y + teteControl.localPosition.y;
    }

    // ==================================================
    // LECTURE DES BRAS ET DES COMMANDES
    // ==================================================
    void Update()
    {
        if (!bCalibre) return;

        float leftY = transform.InverseTransformPoint(aileGaucheControl.position).y;
        float rightY = transform.InverseTransformPoint(aileDroiteControl.position).y;

        float leftVy = (leftY - dernierPosGauche) / Time.deltaTime;
        float rightVy = (rightY - dernierPosDroite) / Time.deltaTime;
        dernierPosGauche = leftY;
        dernierPosDroite = rightY;

        bool bothGoingDown = leftVy < -minConsiderationDescente && rightVy < -minConsiderationDescente;
        if (bothGoingDown && !battement)
        {
            battement = true;
            debutGaucheY = leftY;
            debutDroiteY = rightY;
            debutGauche = transform.InverseTransformPoint(aileGaucheControl.position);
            debutDroite = transform.InverseTransformPoint(aileDroiteControl.position);
            debutBattementTemps = Time.time;
        }
        else if (!bothGoingDown && battement)
        {
            battement = false;

            float amplitude = Mathf.Min(debutGaucheY - leftY, debutDroiteY - rightY);
            float ratio = amplitude / tailleBras;
            float force = 0f;

            if (ratio >= minBattementDetecteRation)
            {
                force = Mathf.InverseLerp(minBattementDetecteRation, maxBattementDetecteRation, ratio);
                Battre(force);
            }

            OnBattementDetaille?.Invoke(new InfoBattement
            {
                force = force,
                ratio = ratio,
                duree = Time.time - debutBattementTemps,
                debutG = debutGauche,
                finG = transform.InverseTransformPoint(aileGaucheControl.position),
                debutD = debutDroite,
                finD = transform.InverseTransformPoint(aileDroiteControl.position),
            });
        }

        Keyboard clavier = clavierActif ? Keyboard.current : null;
        if (clavier != null && clavier[toucheBattement].wasPressedThisFrame)
            Battre(1f);

        bool enT = BrasEnT() || (clavier != null && clavier[touchePlane].isPressed);
        bool planeur = modeVol == ModeVol.Planeur;
        bPlane = !bSurSol && !battement && PousseeTimer <= 0f && (planeur ? envole : enT);

        if (planeur) LireTangage(clavier);
        else tangage = 0f;

        // Virage, bloquÃ© pendant un battement
        if (battement || PousseeTimer > 0f)
        {
            tourne = 0f;
        }
        else
        {
            float bendRatio = (leftY - rightY) / tailleBras;
            float absBend = Mathf.Abs(bendRatio);
            tourne = absBend < minConsiderationTourne
                ? 0f
                : Mathf.Sign(bendRatio) * Mathf.InverseLerp(minConsiderationTourne, maxConsiderationTourne, absBend);

            // Planeur : trackpad gauche horizontal = virage (en vol)
            if (modeVol == ModeVol.Planeur && !bSurSol)
            {
                float x = AxeMarche().x;
                if (Mathf.Abs(x) > zoneMorte) tourne = Mathf.Clamp(tourne + x, -1f, 1f);
            }

            if (clavier != null)
            {
                if (clavier.leftArrowKey.isPressed) tourne = -1f;
                if (clavier.rightArrowKey.isPressed) tourne = 1f;
            }
        }

        RotationParCrans();
    }

    void Battre(float force)
    {
        if (modeVol == ModeVol.Planeur)
        {
            // DÃ©collage = battement au sol, ou premier battement aprÃ¨s une chute sans vol
            bool decollage = bSurSol || !envole;
            envole = true;   // c'est le battement qui fait passer en vol
            tempsAuSol = 0f;

            Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
            Vector3 h = new Vector3(v.x, 0f, v.z);

            // En vol, la poussÃ©e suit la trajectoire : regarder un ver sur le cÃ´tÃ© ne fait pas virer
            directionPoussee = (!bSurSol && h.magnitude > 1f) ? h.normalized : DirectionRegard();

            // En chute, le battement freine d'abord la descente (rebond immÃ©diat)
            if (!bSurSol && v.y < 0f) v.y *= amortiChuteBattement;

            if (decollage)
            {
                // Lancement : on part directement Ã  la vitesse de croisiÃ¨re (la portance porte
                // tout de suite) avec une montÃ©e, puis dureeEnvol s de montÃ©e assistÃ©e sans dÃ©crochage.
                float avant = Mathf.Max(Vector3.Dot(h, directionPoussee), vitesseEnvolAvant);
                if (bSurSol) v.y = Mathf.Max(v.y, vitesseEnvolHaut * Mathf.Lerp(0.7f, 1f, force));
                v = directionPoussee * avant + Vector3.up * v.y;
                assistEnvol = dureeEnvol;
            }
            if (rb != null) rb.linearVelocity = v;

            // En l'air : mÃªme un petit battement compte (anti-fatigue), un grand compte plus (phase 2 du CDC).
            // Au sol, le lancement ci-dessus remplace la poussÃ©e.
            if (!bSurSol)
            {
                float effet = Mathf.Lerp(forceMinBattement, 1f, force);
                PousseeTimer = Mathf.Min(PousseeTimer + effet, maxPoussee);
            }
        }
        else
        {
            PousseeTimer = Mathf.Min(PousseeTimer + force, maxPoussee);
            directionPoussee = DirectionRegard();
        }
        OnBattement?.Invoke(force);
    }

    // Inclinaison moyenne des deux manettes (Â° au-dessus de l'horizontale)
    float AnglePoignets()
    {
        float g = Mathf.Asin(Mathf.Clamp(aileGaucheControl.forward.y, -1f, 1f));
        float d = Mathf.Asin(Mathf.Clamp(aileDroiteControl.forward.y, -1f, 1f));
        return (g + d) * 0.5f * Mathf.Rad2Deg;
    }

    Vector2 AxeMarche()
    {
        Vector2 axe = LireAction(actionMarche);
        if (axe.magnitude < zoneMorte) axe = LireAxe(mainMarche, marcheExigeClic);
        return axe;
    }

    bool GripPresse()
    {
        foreach (XRNode n in mains)
        {
            InputDevice dev = InputDevices.GetDeviceAtXRNode(n);
            if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.gripButton, out bool b) && b) return true;
        }
        return false;
    }

    // Tangage -1 (piquÃ©) .. 1 (montÃ©e) : poignets, trackpad, flÃ¨ches haut/bas
    void LireTangage(Keyboard clavier)
    {
        float angle = AnglePoignets();

        // Au sol : la posture du joueur devient la position neutre (pas besoin de calibrer)
        if (bSurSol)
            neutrePoignets = Mathf.Lerp(neutrePoignets, angle, 1f - Mathf.Exp(-recentrageAuSol * Time.deltaTime));
        // Recentrer Ã  l'appui seulement : garder le grip serrÃ© ne bloque pas le tangage
        bool grip = GripPresse();
        if ((grip && !gripAvant) || (clavier != null && clavier[toucheRecentrer].wasPressedThisFrame))
            neutrePoignets = angle;
        gripAvant = grip;

        float cible = 0f;
        if (tangagePoignets && !bSurSol)
        {
            float t = Mathf.DeltaAngle(neutrePoignets, angle) / Mathf.Max(angleTangagePoignets, 1f);
            float a = Mathf.Abs(t);
            cible = a < zoneMorteTangage ? 0f
                  : Mathf.Sign(t) * Mathf.Clamp01((a - zoneMorteTangage) / (1f - zoneMorteTangage));
        }

        if (!bSurSol)
        {
            float y = AxeMarche().y;
            if (Mathf.Abs(y) > zoneMorte) cible = y;
            if (clavier != null)
            {
                if (clavier.upArrowKey.isPressed) cible = 1f;
                if (clavier.downArrowKey.isPressed) cible = -1f;
            }
        }

        if (inverserTangage) cible = -cible;
        tangage = Mathf.Lerp(tangage, Mathf.Clamp(cible, -1f, 1f), 1f - Mathf.Exp(-lissageTangage * Time.deltaTime));
    }

    void OnEnable()
    {
        actionMarche?.action?.Enable();
        actionRotationCrans?.action?.Enable();
    }

    void LateUpdate()
    {
        if (bCalibre) AjusterHauteurYeux();
    }

    // Bras en T : mains bien Ã©cartÃ©es et Ã  peu prÃ¨s Ã  hauteur d'Ã©paules
    bool BrasEnT()
    {
        Vector3 g = aileGaucheControl.position;
        Vector3 d = aileDroiteControl.position;
        float tete = teteControl.position.y;

        Vector3 ecart = d - g;
        ecart.y = 0f;

        return ecart.magnitude >= ecartMainsTMin
            && g.y >= tete - mainsSousTeteMax
            && d.y >= tete - mainsSousTeteMax;
    }

    // Direction horizontale du regard (axe du casque)
    Vector3 DirectionRegard()
    {
        Vector3 f = Vector3.ProjectOnPlane(teteControl.forward, Vector3.up);
        return f.sqrMagnitude > 0.0001f ? f.normalized : transform.forward;
    }

    // Pour les utilisateurs assis sans chaise pivotante : tourner par crans avec l'autre main
    void RotationParCrans()
    {
        if (!rotationParCrans) return;

        XRNode autreMain = mainMarche == XRNode.LeftHand ? XRNode.RightHand : XRNode.LeftHand;
        Vector2 axe = LireAction(actionRotationCrans);
        if (axe == Vector2.zero) axe = LireAxe(autreMain, false);

        if (crantArme && Mathf.Abs(axe.x) > 0.7f)
        {
            crantArme = false;
            float angle = Mathf.Sign(axe.x) * angleCran;
            Quaternion r = Quaternion.Euler(0f, angle, 0f);

            // On tourne autour de la tÃªte pour que la vue ne se dÃ©cale pas
            Vector3 pivot = teteControl.position;
            rb.position = pivot + r * (rb.position - pivot);
            rb.rotation = r * rb.rotation;
            rb.linearVelocity = r * rb.linearVelocity;
        }
        else if (Mathf.Abs(axe.x) < 0.3f)
        {
            crantArme = true;
        }
    }

    static Vector2 LireAction(InputActionReference reference)
    {
        if (reference == null || reference.action == null) return Vector2.zero;
        return reference.action.ReadValue<Vector2>();
    }

    Vector2 LireAxe(XRNode main, bool exigeClic)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(main);
        if (!device.isValid) return Vector2.zero;

        if (exigeClic && (!device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool clic) || !clic))
            return Vector2.zero;

        return device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axe) ? axe : Vector2.zero;
    }

    // ==================================================
    // MOUVEMENT
    // ==================================================
    void FixedUpdate()
    {
        if (!bCalibre) return;
        float dt = Time.fixedDeltaTime;

        bSurSol = DetecterSol();
        Vector3 vitesse = rb.linearVelocity;

        // PosÃ© (et plus de poussÃ©e) pendant delaiPose : il faudra rebattre des ailes pour voler.
        // Un simple frÃ´lement (bord du nid, branche) ne coupe pas le vol.
        tempsAuSol = (bSurSol && PousseeTimer <= 0f) ? tempsAuSol + dt : 0f;
        if (tempsAuSol >= delaiPose) envole = false;
        assistEnvol = envole ? Mathf.Max(assistEnvol - dt, 0f) : 0f;

        bool planeur = modeVol == ModeVol.Planeur;
        bool volPlaneur = planeur && envole;

        if (PousseeTimer > 0f)
        {
            vitesse = planeur ? PousseePlaneur(vitesse, dt) : ApplyPoussee(vitesse, dt);
            PousseeTimer = Mathf.MoveTowards(PousseeTimer, 0f, dt / pousseeDuree);
        }

        if (bSurSol && PousseeTimer <= 0f && !volPlaneur)
            vitesse = Marcher(vitesse, dt);
        else if (planeur && (!bSurSol || envole))
            vitesse = envole ? VolPlaneur(vitesse, dt, PousseeTimer <= 0f) : ChuteLibre(vitesse, dt);
        else if (bPlane)
            vitesse = Planer(vitesse, dt);
        else if (!bSurSol)
            vitesse = Chuter(vitesse, dt);

        // En Planeur, VolPlaneur borne dÃ©jÃ  la vitesse (vitesseMaxPlaneur) : ne pas couper
        // la vitesse acquise en piquÃ©, sinon elle ne se convertit plus en altitude.
        if (!volPlaneur)
            vitesse = LimiterVitesseHorizontale(vitesse);
        vitesse = Turn(vitesse, dt);

        rb.linearVelocity = vitesse;
    }

    bool DetecterSol()
    {
        float r = rayonCorps * 0.9f;
        Vector3 origine = rb.position + Vector3.up * (rayonCorps + 0.02f);
        float distance = (rayonCorps + 0.02f) - r + distanceDetectionSol;

        if (Physics.SphereCast(origine, r, Vector3.down, out RaycastHit hit, distance, masqueSol, QueryTriggerInteraction.Ignore))
            return hit.normal.y >= penteMaxSol;
        return false;
    }

    Vector3 ApplyPoussee(Vector3 vitesse, float dt)
    {
        float haut = bSurSol ? SupEnvolForce : volHautForce;
        Vector3 force = Vector3.up * haut + directionPoussee * volAvantForce;
        float k = pousseeLineaire ? 1f : PousseeTimer;
        vitesse += force * k * dt;
        if (vitesseMonteeMax > 0f && vitesse.y > vitesseMonteeMax)
            vitesse.y = vitesseMonteeMax;
        return vitesse;
    }

    // Battement en vol (mode Planeur) : plus efficace Ã  basse vitesse (remontÃ©e au nid)
    Vector3 PousseePlaneur(Vector3 vitesse, float dt)
    {
        float boost = 1f + boostBasseVitesse * Mathf.Max(0f, 1f - vitesse.magnitude / Mathf.Max(vitessePlaneCroisiere, 0.1f));
        float vyAvant = vitesse.y;
        vitesse += (Vector3.up * pousseeHautPlaneur + directionPoussee * pousseeAvantPlaneur) * boost * dt;
        // La limite de montÃ©e arrÃªte la poussÃ©e vers le haut, sans freiner une montÃ©e dÃ©jÃ  plus rapide
        if (vitesseMonteeMax > 0f && vitesse.y > vitesseMonteeMax)
            vitesse.y = Mathf.Max(vitesseMonteeMax, vyAvant);
        return vitesse;
    }

    // Planeur, pas encore de battement (ex. on glisse du bord du nid) : on tombe, sans portance
    Vector3 ChuteLibre(Vector3 vitesse, float dt)
    {
        vitesse.y = Mathf.Max(vitesse.y - gravitePlaneur * dt, -vitesseChuteMax);
        float k = Mathf.Clamp01(1f - freinageAvant * dt);
        vitesse.x *= k;
        vitesse.z *= k;
        return vitesse;
    }

    // Vol planÃ© pilotÃ© : gravitÃ© + traÃ®nÃ©e + portance qui oriente la trajectoire vers
    // l'angle demandÃ©. L'autoritÃ© de la portance dÃ©pend de la vitesse : trop lent = dÃ©crochage,
    // la gravitÃ© courbe la trajectoire (cloche). Ã‰change vitesse <-> altitude conservÃ©.
    Vector3 VolPlaneur(Vector3 vitesse, float dt, bool pilote)
    {
        Vector3 hv = new Vector3(vitesse.x, 0f, vitesse.z);
        float h = hv.magnitude;
        Vector3 dir = h > 0.3f ? hv / h : directionPoussee.sqrMagnitude > 0.01f ? directionPoussee : DirectionRegard();

        float vy = Mathf.Max(vitesse.y - gravitePlaneur * dt, -vitesseMaxPlaneur);
        float V = Mathf.Sqrt(h * h + vy * vy);

        if (V > 0.001f)
        {
            float vc = Mathf.Max(vitessePlaneCroisiere, 0.5f);
            float cD = gravitePlaneur * Mathf.Sin(anglePlaneDeg * Mathf.Deg2Rad) / (vc * vc);
            float V2 = Mathf.Max(V - cD * V * V * dt, 0f);
            float gamma = Mathf.Atan2(vy, h);

            float cible = tangage >= 0f
                ? -anglePlaneDeg + tangage * (angleMonteeMaxDeg + anglePlaneDeg)
                : -anglePlaneDeg + tangage * (anglePiqueMaxDeg - anglePlaneDeg);
            cible += conversionVitesse * Mathf.Max(0f, V - vc);

            // Juste aprÃ¨s le dÃ©collage : montÃ©e assistÃ©e qui s'estompe, et pas de dÃ©crochage
            float assist = dureeEnvol > 0f ? Mathf.Clamp01(assistEnvol / dureeEnvol) : 0f;
            if (assist > 0f) cible = Mathf.Max(cible, angleEnvolDeg * assist);
            cible = Mathf.Clamp(cible, -anglePiqueMaxDeg, angleMonteeMaxDeg);

            float autorite = Mathf.Clamp01((V - vitesseDecrochage) / Mathf.Max(vc - vitesseDecrochage, 0.1f));
            if (assist > 0f) autorite = 1f;
            if (pilote)
                gamma = Mathf.MoveTowards(gamma, cible * Mathf.Deg2Rad, vitesseTangageDeg * Mathf.Deg2Rad * autorite * dt);

            V2 = Mathf.Min(V2, vitesseMaxPlaneur);
            h = Mathf.Max(V2 * Mathf.Cos(gamma), 0f);
            vy = V2 * Mathf.Sin(gamma);
            angleTrajectoire = gamma * Mathf.Rad2Deg;
        }

        if (vitesseMonteeMaxPlaneur > 0f) vy = Mathf.Min(vy, vitesseMonteeMaxPlaneur);
        vitesseAir = V;
        return dir * h + Vector3.up * vy;
    }

    // Au sol : dÃ©placement au trackpad dans la direction du regard
    Vector3 Marcher(Vector3 vitesse, float dt)
    {
        Vector2 axe = LireAction(actionMarche);
        if (axe.magnitude < zoneMorte) axe = LireAxe(mainMarche, marcheExigeClic);

        Keyboard clavier = clavierActif ? Keyboard.current : null;
        if (clavier != null)
        {
            Vector2 fleches = new Vector2(
                (clavier.rightArrowKey.isPressed ? 1f : 0f) - (clavier.leftArrowKey.isPressed ? 1f : 0f),
                (clavier.upArrowKey.isPressed ? 1f : 0f) - (clavier.downArrowKey.isPressed ? 1f : 0f));
            if (fleches != Vector2.zero) axe = fleches;
        }

        if (axe.magnitude < zoneMorte) axe = Vector2.zero;

        Vector3 avant = DirectionRegard();
        Vector3 droite = Vector3.Cross(Vector3.up, avant);
        Vector3 cible = (avant * axe.y + droite * axe.x) * vitesseMarche;

        Vector3 horizontal = new Vector3(vitesse.x, 0f, vitesse.z);
        horizontal = Vector3.MoveTowards(horizontal, cible, accelMarche * dt);

        // LÃ©gÃ¨re pression vers le sol pour rester collÃ© (pentes, bord du nid)
        return new Vector3(horizontal.x, -1f, horizontal.z);
    }

    // Sans battement ni bras en T : l'Ã©lan est conservÃ© et la gravitÃ© courbe la trajectoire
    Vector3 Chuter(Vector3 vitesse, float dt)
    {
        vitesse.y = Mathf.Max(vitesse.y - gravite * dt, -vitesseChuteMax);

        float k = Mathf.Clamp01(1f - freinageAvant * dt);
        vitesse.x *= k;
        vitesse.z *= k;
        return vitesse;
    }

    // Bras en T : descente lente, la vitesse avant tend vers vitessePlane
    Vector3 Planer(Vector3 vitesse, float dt)
    {
        Vector3 horizontal = new Vector3(vitesse.x, 0f, vitesse.z);
        float v = horizontal.magnitude;
        Vector3 dir = v > 0.1f ? horizontal / v : DirectionRegard();

        v = Mathf.MoveTowards(v, vitessePlane, accelPlane * dt);
        horizontal = dir * v;

        // Si on montait encore (aprÃ¨s un battement), on termine la cloche puis on se stabilise
        float vy = Mathf.MoveTowards(vitesse.y, -vitesseChutePlane, gravite * dt);

        return new Vector3(horizontal.x, vy, horizontal.z);
    }

    Vector3 LimiterVitesseHorizontale(Vector3 vitesse)
    {
        Vector3 horizontal = new Vector3(vitesse.x, 0f, vitesse.z);
        if (horizontal.magnitude > maxAvantVitesse)
        {
            horizontal = horizontal.normalized * maxAvantVitesse;
            vitesse.x = horizontal.x;
            vitesse.z = horizontal.z;
        }
        return vitesse;
    }

    Vector3 Turn(Vector3 vitesse, float dt)
    {
        if (bSurSol || tourne == 0f) return vitesse;
        Quaternion rotation = Quaternion.Euler(0f, tourne * maxDegreeTourner * dt, 0f);
        rb.MoveRotation(rb.rotation * rotation);
        return rotation * vitesse;   // la vitesse tourne avec l'oiseau
    }

    void OnValidate()
    {
        if (capsule == null) capsule = GetComponent<CapsuleCollider>();
        if (capsule != null) ConfigurerCapsule();
    }

    void OnCollisionEnter(Collision c)
    {
        if (bSurSol) return;                                   // déjà au sol : rien
        if (c.GetContact(0).normal.y >= penteMaxSol) return;   // surface plate : on se pose, ce n'est pas un choc

        rb.linearVelocity = Vector3.zero;   // on s'arrête net
        envole = false;                     // plus en vol : on tombe jusqu'au prochain battement
        PousseeTimer = 0f;                  // on coupe la poussée en cours
    }
}