using UnityEngine;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using System.Collections;
using InputDevice = UnityEngine.XR.InputDevice;
using CommonUsages = UnityEngine.XR.CommonUsages;

/*
 * Version 2 du contrôleur d'oiseau (testée dans la scène TestVol2).
 *
 * Rigidbody NON kinematic, SANS gravité Unity : c'est ce script qui calcule
 * rb.linearVelocity, la physique ne gère que les collisions.
 *
 * Changements par rapport à XRBirdController :
 *  1. Trajectoire en cloche : la vitesse avant est conservée après un battement,
 *     une "gravité" courbe la trajectoire (parabole) au lieu d'une chute verticale.
 *     Bras en T (écartés à l'horizontale) = vol plané : descente lente, vitesse avant entretenue.
 *  2. Plus d'enfoncement dans le sol : le pivot du rig est aux pieds, la capsule est
 *     recalculée pour que les yeux soient à HauteurYeuxOiseauxVoulue au-dessus du sol,
 *     et les yeux ne peuvent jamais descendre sous le sol (+ marge).
 *  3. Au sol : simulation "sur chaise". On marche avec le trackpad / joystick, dans la
 *     direction du regard (et non plus selon l'axe fixé à la calibration).
 *     La poussée des battements part aussi dans la direction du regard.
 *  4. Modèle de montée au choix dans l'Inspector (modeMontee), pour comparer en casque :
 *     - Impulsions     : comportement d'origine de V2 (gravité unique, plus difficile de monter).
 *     - DeuxGravites   : gravité faible quand on monte, plus forte quand on tombe (piste B).
 *     - VitessePilotee : chaque battement augmente un "effort" (0..1) qui fixe une vitesse de
 *                        montée cible ; la pente maximale est réglée en degrés (45° au décollage,
 *                        25° en vol). Sans battement, l'effort retombe et la cloche reprend.
 *     L'angle de vol (0° à plat, 90° vertical) vient au choix (signalMontee) de la direction des
 *     battements (pousser droit vers le bas = monter, vers l'arrière = avancer ; regard libre),
 *     du regard, ou d'une pente fixe.
 *     phasesSeparees (par défaut) : montée pilotée seulement pendant le décollage, puis vol à
 *     impulsions (modeEnVol) : chaque battement donne une cloche et l'élan est conservé.
 *     Dans tous les modes, un battement au sol peut donner un saut (comme les pattes d'un oiseau)
 *     et l'oiseau n'est plus replaqué au sol pendant un court instant (piste C).
 */
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class XRBirdControllerV2 : MonoBehaviour
{
    [Header("Références XR")]
    public Transform teteControl;
    public Transform aileGaucheControl;   // Left Controller
    public Transform aileDroiteControl;   // Right Controller
    public Transform objetCameraOffset;

    [Header("Corps de l'oiseau")]
    public float HauteurYeuxOiseauxVoulue = 0.5f; // hauteur des yeux AU-DESSUS DU SOL (m)
    public float rayonCorps = 0.2f;               // rayon de la capsule
    public float margeYeuxSol = 0.15f;            // les yeux ne descendent jamais sous sol + marge
    public float distanceDetectionSol = 0.08f;    // tolérance pour se considérer posé
    [Range(0f, 1f)]
    public float penteMaxSol = 0.6f;              // normale.y minimale d'une surface "sol" (nid, branche...)
    public LayerMask masqueSol = ~0;

    [Header("Battement")]
    public float minConsiderationDescente = 0.2f;   // m/s : seuil à partir duquel on considère que ça descend
    public float minBattementDetecteRation = 0.3f;  // part du bras minimum parcourue pour un battement
    public float maxBattementDetecteRation = 1.0f;  // part du bras donnant un battement maximal
    [Tooltip("Délai minimal entre deux battements (s) : évite les doubles détections sur un geste hésitant.")]
    public float delaiMinBattements = 0.12f;

    [Header("Intensité du battement (poids renormalisés)")]
    [Range(0f, 1f)] public float poidsAmplitude = 0.6f; // hauteur parcourue par les mains
    [Range(0f, 1f)] public float poidsVitesse = 0.4f;   // vitesse de descente maximale
    [Range(0f, 1f)]
    [Tooltip("Recul des mains (geste en arc). Laisser à 0 avec le signal DirectionBattement : " +
             "le recul y sert déjà à choisir 'avancer', il pénaliserait les battements 'monter'.")]
    public float poidsArc = 0f;
    public float vitesseBattementMax = 2.5f;      // m/s de descente donnant une intensité vitesse de 1
    public float reculMinRatio = 0.05f;           // part du bras : recul à partir duquel l'arc compte
    public float reculMaxRatio = 0.35f;           // part du bras : arc parfait

    [Header("Poussée (m/s²)")]
    public float pousseeDuree = 0.3f;    // durée de la poussée pour un battement de 1 (s)
    public float maxPoussee = 5f;
    public float SupEnvolForce = 30f;    // vers le haut, au sol
    public float volHautForce = 30f;     // vers le haut, en vol
    public float volAvantForce = 10f;    // vers l'avant (direction du regard)
    public float maxAvantVitesse = 12f;  // vitesse horizontale max

    [Header("Chute libre (trajectoire en cloche)")]
    public float gravite = 3f;           // m/s² vers le bas quand on ne plane pas
    public float vitesseChuteMax = 8f;   // m/s : vitesse de chute limite
    public float freinageAvant = 0.15f;  // 1/s : perte de vitesse avant (faible = on garde l'élan)

    [Header("Vol plané (bras en T)")]
    public float vitesseChutePlane = 0.8f; // m/s : descente en plané
    public float vitessePlane = 6f;        // m/s : vitesse avant entretenue en plané
    public float accelPlane = 2f;          // m/s² pour rejoindre vitessePlane
    public float ecartMainsTMin = 1.0f;    // m : écart horizontal minimal entre les deux mains
    public float mainsSousTeteMax = 0.5f;  // m : mains au plus à cette distance sous la tête

    public enum ModeMontee { Impulsions, DeuxGravites, VitessePilotee }

    [Header("Modèle de montée (à comparer en casque)")]
    public ModeMontee modeMontee = ModeMontee.VitessePilotee;
    public float vitesseMonteeMax = 5f;     // m/s : plafond de la vitesse de montée (DeuxGravites, VitessePilotee)

    [Header("Phases : décollage puis vol (remplace modeMontee si actif)")]
    [Tooltip("Décollage : saut puis montée pilotée (régulière) pendant dureeModeDecollage.\n" +
             "Vol : chaque battement est une impulsion (trajectoire en cloche), l'élan est conservé.")]
    public bool phasesSeparees = true;
    public float dureeModeDecollage = 1.5f;              // s après le saut
    public ModeMontee modeEnVol = ModeMontee.DeuxGravites; // Impulsions ou DeuxGravites conseillés
    [Range(0f, 1f)]
    [Tooltip("Part de la poussée vers le haut gardée par un battement 'avancer' (1 = autant qu'un battement 'monter').")]
    public float portanceBattementAvancer = 0.5f;
    [Range(0f, 1f)]
    [Tooltip("Portance due à la vitesse en vol : en descente, la gravité est réduite de cette part à vitessePortancePleine (0 = aucune). La montée reste due aux battements.")]
    public float portanceVitesse = 0.6f;
    public float vitessePortancePleine = 8f;   // m/s horizontaux
    public float chuteMaxEnVitesse = 1.5f;     // m/s : vitesse de chute limite à vitessePortancePleine (comme un plané)

    [Header("Décollage : saut et grâce (piste C, tous les modes)")]
    public bool sautDecollage = true;
    public float vitesseSautMin = 2f;       // m/s : saut pour un battement faible
    public float vitesseSautMax = 4f;       // m/s : saut pour un battement de force 1
    [Range(10f, 90f)]
    public float angleDecollage = 45f;      // ° : pente du saut, et pente max juste après le décollage
    public float graceDecollage = 0.3f;     // s : on ne peut pas être reposé au sol juste après un saut

    [Header("Gravité en montée (DeuxGravites, et fin de montée en VitessePilotee)")]
    public float graviteMontee = 3f;        // m/s² quand on monte (la gravité normale s'applique en chute)

    [Header("VitessePilotee (modèle hybride)")]
    [Range(5f, 60f)]
    public float angleVol = 25f;            // ° : pente maximale en vol établi
    public float dureePhaseDecollage = 1.5f;// s : passage progressif de angleDecollage à angleVol
    public float gainEffortParBattement = 0.5f; // effort ajouté par un battement de force 1
    public float decroissanceEffort = 1f;   // 1/s : retombée exponentielle de l'effort (plus grand = rythme plus soutenu exigé)
    public float seuilEffort = 0.05f;       // en dessous : chute / plané normal
    public float vitesseReferencePente = 3f;// m/s : vitesse horizontale minimale prise pour la pente
    public float descenteEffortFaible = 1f; // m/s : descente si l'effort est faible (mais non nul)
    public float accelVerticale = 6f;       // m/s² pour rejoindre la vitesse verticale cible

    public enum SignalMontee { PenteFixe, Regard, DirectionBattement }

    [Header("VitessePilotee : intention de monter")]
    [Tooltip("PenteFixe : pente limitée par angleDecollage / angleVol.\n" +
             "Regard : lever la tête oriente le vol vers le haut (jusqu'à 90°).\n" +
             "DirectionBattement : pousser les mains droit vers le bas = monter, vers le bas et l'arrière = avancer. " +
             "Le regard reste libre ; on vole vers l'avant du corps (virages avec les bras ou les flèches).")]
    public SignalMontee signalMontee = SignalMontee.DirectionBattement;
    public float zoneMorteRegard = 10f;     // ° : en dessous, on vole à plat (on peut regarder un peu autour)
    public float regardPourVertical = 45f;  // ° : lever la tête de cet angle = montée verticale (90°)
    public float angleDescenteMax = 45f;    // ° : pente maximale en regardant vers le bas
    public float vitesseVolMax = 10f;       // m/s : vitesse visée avec un effort de 1
    [Range(0.1f, 1f)]
    public float efficaciteVerticale = 0.6f;// monter à la verticale coûte plus cher : vitesse x ce facteur à 90°
    public float accelHorizontale = 4f;     // m/s² pour rejoindre la vitesse horizontale visée

    [Header("Signal DirectionBattement")]
    [Tooltip("Angle du geste (0° = mains vers l'arrière, 90° = droit vers le bas) en dessous duquel on vole à plat.")]
    public float angleGesteAPlat = 20f;
    [Tooltip("Angle du geste au-dessus duquel on monte à la verticale.")]
    public float angleGesteVertical = 70f;
    [Range(0f, 1f)]
    [Tooltip("Part du dernier battement dans l'angle visé (1 = aucun lissage, petit = changements plus doux).")]
    public float lissageAngleBattement = 0.6f;

    [Header("Tourner en vol")]
    public float maxDegreeTourner = 40f;          // degrés/s au maximum
    public float minConsiderationTourne = 0.15f;  // 15 % du bras : en dessous, on ignore
    public float maxConsiderationTourne = 0.8f;   // 80 % du bras : virage maximal

    [Header("Marche au sol (trackpad / joystick)")]
    public XRNode mainMarche = XRNode.LeftHand;
    public bool marcheExigeClic = false;  // Vive : true pour ne marcher qu'en appuyant sur le trackpad
    public float vitesseMarche = 1.5f;
    public float accelMarche = 10f;
    public float zoneMorte = 0.15f;

    [Header("Rotation par crans (main opposée)")]
    public bool rotationParCrans = true;
    public float angleCran = 30f;

    [Header("Actions Input System (prioritaires, marchent aussi avec le XR Device Simulator)")]
    public InputActionReference actionMarche;        // XRI Left Locomotion/Move
    public InputActionReference actionRotationCrans; // XRI Right Locomotion/Snap Turn

    [Header("Clavier (tests PC / simulateur)")]
    public bool clavierActif = true;
    public Key toucheBattement = Key.F;       // un battement de force 1
    public Key touchePlane = Key.LeftAlt;     // maintenir = bras en T
    // Flèches : marcher au sol / tourner en vol (gauche-droite)

    [Header("Battement simulé (tests sans casque : G = monter, J = avancer, B = rythme auto)")]
    public Key toucheBattementSimule = Key.G;   // battement droit vers le bas (monter), en miroir
    public Key toucheBattementAvancer = Key.J;  // battement vers le bas et l'arrière (avancer)
    public Key toucheRythmeSimule = Key.B;      // active / coupe des battements automatiques (dans la dernière direction choisie)
    [Range(5f, 90f)] public float angleSimuleMonter = 90f;  // ° du geste simulé par G
    [Range(5f, 90f)] public float angleSimuleAvancer = 15f; // ° du geste simulé par J
    [Range(0f, 1f)]
    public float forceSimulee = 1f;             // force visée du battement simulé (0..1)
    public float dureeDescenteSimulee = 0.25f;  // s : durée de la remontée des mains (la descente suit forceSimulee)
    public float periodeRythmeSimule = 1f;      // s : un battement toutes les ... (rythme auto)

    // ==================================================
    // ÉTAT EXPOSÉ (utilisé par FlightFeedback)
    // ==================================================
    public event System.Action<float> OnBattement;  // force du battement (0..1)
    public bool SurSol => bSurSol;
    public bool Plane => bPlane;
    public bool Calibre => bCalibre;
    public Vector3 Vitesse => rb != null ? rb.linearVelocity : Vector3.zero;
    public float TauxVirage => tourne;               // -1..1
    public float EffortMontee => effortMontee;       // 0..1 (mode VitessePilotee)

    [HideInInspector] public float decalageVertical; // décalage caméra additionnel (oscillation expérimentale)

    [Header("Debug (lecture seule)")]
    [SerializeField] private bool bSurSol;
    [SerializeField] private bool bPlane;
    [SerializeField] private float hauteurYeuxActuelle;
    [SerializeField] private float effortMontee;
    [SerializeField] private float vitesseVerticaleCible;
    [SerializeField] private float tempsEnVol;
    [SerializeField] private ModeMontee modeActuel;
    [SerializeField] private float forceDernierBattement;
    [SerializeField] private float angleMonteeVise;   // ° (signaux Regard et DirectionBattement)
    [SerializeField] private float angleGesteDernierBattement; // ° : 90 = droit vers le bas, 0 = vers l'arrière
    [SerializeField] private float intensiteAmplitude;   // composantes du dernier battement (0..1)
    [SerializeField] private float intensiteVitesse;
    [SerializeField] private float qualiteArc;
    [SerializeField] private bool rythmeSimuleActif;

    private Rigidbody rb;
    private CapsuleCollider capsule;
    private bool bCalibre;
    private float tailleBras;
    private float hauteurTeteCalibree;

    private float dernierPosGauche, dernierPosDroite;
    private bool battement;
    private float debutGaucheY, debutDroiteY;
    private Vector3 debutGauche3, debutDroite3;  // positions des mains (repère du rig) au début du battement
    private float angleBattementLisse = 45f;     // angle de vol issu des derniers battements (°)
    private float angleSimuleCourant = 90f;
    private float vitesseDescentePic;          // m/s : descente la plus rapide pendant le battement en cours
    private float tempsDernierBattement = -10f;
    private float tourne;
    private float PousseeTimer;
    private Vector3 directionPoussee;
    private bool crantArme = true;
    private float sautEnAttente;   // force du battement qui doit déclencher un saut (0 = aucun)
    private float timerGrace;
    private float tempsBattementSimule = -1f;   // -1 = aucun battement simulé en cours
    private float prochainBattementSimule;

    // ==================================================
    // INITIALISATION
    // ==================================================
    IEnumerator Start()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        // Le rig ne doit jamais être penché : on ne garde que le cap (yaw)
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        rb.rotation = transform.rotation;   // sinon l'interpolation du Rigidbody remet l'ancienne inclinaison

        rb.isKinematic = false;
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        ConfigurerCapsule();

        yield return new WaitForSeconds(0.5f); // attendre le tracking du casque et des contrôleurs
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
        hauteurTeteCalibree = teteControl.localPosition.y; // hauteur réelle des yeux (assis)
        tailleBras = Mathf.Max(hauteurTeteCalibree * 0.5f, 0.3f);

        dernierPosGauche = transform.InverseTransformPoint(aileGaucheControl.position).y;
        dernierPosDroite = transform.InverseTransformPoint(aileDroiteControl.position).y;

        // On ramène la caméra au centre du rig (au-dessus des pieds)
        Vector3 teteLocal = transform.InverseTransformPoint(teteControl.position);
        objetCameraOffset.localPosition -= new Vector3(teteLocal.x, 0f, teteLocal.z);

        AjusterHauteurYeux();
        bCalibre = true;
    }

    // Appelé chaque frame : l'XR Origin peut réécrire la hauteur de l'offset,
    // et on empêche les yeux de passer sous le sol si on se penche.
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

        Keyboard clavier = clavierActif ? Keyboard.current : null;

        // Le battement simulé décale les deux mains de la même hauteur (miroir) :
        // il passe par la vraie détection ci-dessous, comme un geste réel.
        Vector3 decalageSimule = DecalageBattementSimule(clavier);
        Vector3 leftPos = transform.InverseTransformPoint(aileGaucheControl.position) + decalageSimule;
        Vector3 rightPos = transform.InverseTransformPoint(aileDroiteControl.position) + decalageSimule;
        float leftY = leftPos.y;
        float rightY = rightPos.y;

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
            debutGauche3 = leftPos;
            debutDroite3 = rightPos;
            vitesseDescentePic = 0f;
        }

        if (battement && bothGoingDown)
            vitesseDescentePic = Mathf.Max(vitesseDescentePic, -(leftVy + rightVy) * 0.5f);

        if (!bothGoingDown && battement)
        {
            battement = false;

            float amplitude = Mathf.Min(debutGaucheY - leftY, debutDroiteY - rightY);
            float ratio = amplitude / tailleBras;

            if (ratio >= minBattementDetecteRation && Time.time - tempsDernierBattement >= delaiMinBattements)
            {
                MesurerDirectionBattement(leftPos, rightPos);
                Battre(IntensiteBattement(ratio, leftPos, rightPos));
            }
        }

        if (clavier != null && clavier[toucheBattement].wasPressedThisFrame)
            Battre(1f);

        bool enT = BrasEnT() || (clavier != null && clavier[touchePlane].isPressed);
        bPlane = !bSurSol && !battement && PousseeTimer <= 0f && enT;

        // Virage, bloqué pendant un battement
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

            if (clavier != null)
            {
                if (clavier.leftArrowKey.isPressed) tourne = -1f;
                if (clavier.rightArrowKey.isPressed) tourne = 1f;
            }
        }

        RotationParCrans();
    }

    // Direction du geste pendant la descente des mains, dans le repère du corps (rig) :
    // 90° = droit vers le bas (monter), 0° = vers l'arrière (avancer).
    // Intensité (0..1) : moyenne pondérée de l'amplitude, de la vitesse de descente et du recul (arc)
    float IntensiteBattement(float ratioAmplitude, Vector3 finGauche, Vector3 finDroite)
    {
        intensiteAmplitude = Mathf.InverseLerp(minBattementDetecteRation, maxBattementDetecteRation, ratioAmplitude);
        intensiteVitesse = Mathf.Clamp01(vitesseDescentePic / Mathf.Max(vitesseBattementMax, 0.01f));

        float recul = Mathf.Max(0f, Mathf.Min(debutGauche3.z - finGauche.z, debutDroite3.z - finDroite.z));
        qualiteArc = Mathf.InverseLerp(reculMinRatio, Mathf.Max(reculMaxRatio, reculMinRatio + 0.01f), recul / tailleBras);

        float somme = poidsAmplitude + poidsVitesse + poidsArc;
        if (somme < 0.001f) return intensiteAmplitude;
        return Mathf.Clamp01((poidsAmplitude * intensiteAmplitude + poidsVitesse * intensiteVitesse + poidsArc * qualiteArc) / somme);
    }

    void MesurerDirectionBattement(Vector3 finGauche, Vector3 finDroite)
    {
        Vector3 d = ((finGauche - debutGauche3) + (finDroite - debutDroite3)) * 0.5f;
        float versLeBas = -d.y;
        float versArriere = Mathf.Max(-d.z, 0f);   // un geste vers l'avant compte comme droit vers le bas
        angleGesteDernierBattement = Mathf.Atan2(versLeBas, versArriere) * Mathf.Rad2Deg;

        float angleVise = Mathf.InverseLerp(angleGesteAPlat, angleGesteVertical, angleGesteDernierBattement) * 90f;
        angleBattementLisse = Mathf.Lerp(angleBattementLisse, angleVise, lissageAngleBattement);
    }

    // Profil d'un battement simulé : descente, courte pause en bas, remontée lente.
    // Renvoie le décalage (repère du rig) à ajouter aux deux mains : vers le bas,
    // et vers l'arrière selon l'angle choisi (G = monter, J = avancer).
    Vector3 DecalageBattementSimule(Keyboard clavier)
    {
        if (clavier != null)
        {
            bool monter = clavier[toucheBattementSimule].wasPressedThisFrame;
            bool avancer = clavier[toucheBattementAvancer].wasPressedThisFrame;
            if (monter) angleSimuleCourant = angleSimuleMonter;
            if (avancer) angleSimuleCourant = angleSimuleAvancer;
            if ((monter || avancer) && tempsBattementSimule < 0f)
                tempsBattementSimule = 0f;
            if (clavier[toucheRythmeSimule].wasPressedThisFrame)
            {
                rythmeSimuleActif = !rythmeSimuleActif;
                prochainBattementSimule = Time.time;
            }
        }

        if (rythmeSimuleActif && tempsBattementSimule < 0f && Time.time >= prochainBattementSimule)
        {
            tempsBattementSimule = 0f;
            prochainBattementSimule = Time.time + periodeRythmeSimule;
        }

        if (tempsBattementSimule < 0f) return Vector3.zero;

        tempsBattementSimule += Time.deltaTime;

        // Amplitude et vitesse de descente qui donnent forceSimulee (l'intensité combine les deux) ;
        // la 1re image de descente n'est pas comptée par la détection
        float ratio = Mathf.Lerp(minBattementDetecteRation, maxBattementDetecteRation, forceSimulee) + 0.01f;
        float profondeurBase = ratio * tailleBras;
        float vitesseVoulue = Mathf.Max(forceSimulee, 0.05f) * vitesseBattementMax * 1.05f;
        float dRemontee = Mathf.Max(dureeDescenteSimulee, 0.05f);
        float d = Mathf.Clamp(profondeurBase / vitesseVoulue, 0.05f, dRemontee);
        const float pause = 0.05f;

        float tt = tempsBattementSimule;   // descente (d), pause, remontée lente (dRemontee)
        if (tt >= d + pause + dRemontee)
        {
            tempsBattementSimule = -1f;
            return Vector3.zero;
        }

        float profondeur = profondeurBase * (1f + Time.smoothDeltaTime / d);
        float descente = tt <= d ? tt / d : tt <= d + pause ? 1f : 1f - (tt - d - pause) / dRemontee;
        float bas = profondeur * descente;
        float a = Mathf.Clamp(angleSimuleCourant, 5f, 90f) * Mathf.Deg2Rad;
        float arriere = bas * Mathf.Cos(a) / Mathf.Sin(a);   // même descente, plus ou moins vers l'arrière
        return new Vector3(0f, -bas, -arriere);
    }

    void Battre(float force)
    {
        forceDernierBattement = force;
        tempsDernierBattement = Time.time;
        PousseeTimer = Mathf.Min(PousseeTimer + force, maxPoussee);
        directionPoussee = DirectionVol();
        effortMontee = Mathf.Min(effortMontee + force * gainEffortParBattement, 1f);
        if (bSurSol && sautDecollage)
            sautEnAttente = Mathf.Max(sautEnAttente, Mathf.Max(force, 0.01f));
        OnBattement?.Invoke(force);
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

    // Bras en T : mains bien écartées et à peu près à hauteur d'épaules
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

    bool SignalDirectionBattement => signalMontee == SignalMontee.DirectionBattement;

    // Mode réellement utilisé : montée pilotée pendant le décollage, puis impulsions en vol
    ModeMontee ModeEffectif =>
        !phasesSeparees ? modeMontee
        : tempsEnVol < dureeModeDecollage ? ModeMontee.VitessePilotee
        : modeEnVol;

    // Direction du vol : l'avant du corps avec DirectionBattement (le regard reste libre),
    // sinon la direction du regard
    Vector3 DirectionVol()
    {
        if (!SignalDirectionBattement) return DirectionRegard();
        Vector3 avant = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        return avant.sqrMagnitude > 0.0001f ? avant.normalized : DirectionRegard();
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

            // On tourne autour de la tête pour que la vue ne se décale pas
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

        // Pendant la grâce qui suit un saut, on ne peut pas être "posé" (pas de replaquage à -1 m/s)
        if (timerGrace > 0f) timerGrace -= dt;
        bSurSol = timerGrace <= 0f && DetecterSol();
        Vector3 vitesse = rb.linearVelocity;

        if (sautEnAttente > 0f)
        {
            if (bSurSol) vitesse = Sauter(vitesse, sautEnAttente);
            sautEnAttente = 0f;
        }

        if (bSurSol)
        {
            tempsEnVol = 0f;
            effortMontee = 0f;
        }
        else
        {
            tempsEnVol += dt;
            effortMontee *= Mathf.Exp(-decroissanceEffort * dt);
        }

        if (PousseeTimer > 0f)
        {
            vitesse = ApplyPoussee(vitesse, dt);
            PousseeTimer = Mathf.MoveTowards(PousseeTimer, 0f, dt / pousseeDuree);
        }

        modeActuel = ModeEffectif;
        bool montePilotee = ModeEffectif == ModeMontee.VitessePilotee && !bSurSol && effortMontee > seuilEffort;
        if (!montePilotee) vitesseVerticaleCible = 0f;

        if (bSurSol && PousseeTimer <= 0f)
            vitesse = Marcher(vitesse, dt);
        else if (montePilotee)
            vitesse = MonteePilotee(vitesse, dt);
        else if (bPlane)
            vitesse = Planer(vitesse, dt);
        else if (!bSurSol)
            vitesse = Chuter(vitesse, dt);

        if (ModeEffectif != ModeMontee.Impulsions)
            vitesse.y = Mathf.Min(vitesse.y, vitesseMonteeMax);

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
        // En VitessePilotee, la montée en vol vient de l'effort, pas de l'impulsion verticale
        bool pilote = ModeEffectif == ModeMontee.VitessePilotee;
        float haut = bSurSol ? SupEnvolForce : pilote ? 0f : volHautForce;
        // Avec le signal Regard, la vitesse horizontale en vol est fixée par MonteePilotee
        float avant = !bSurSol && pilote && signalMontee != SignalMontee.PenteFixe ? 0f : volAvantForce;
        // En vol à impulsions, la direction du battement répartit la poussée : droit vers le bas = haut,
        // vers l'arrière = avant (en gardant un peu de portance)
        if (!bSurSol && !pilote && SignalDirectionBattement)
        {
            float a = angleBattementLisse * Mathf.Deg2Rad;
            haut = volHautForce * Mathf.Lerp(portanceBattementAvancer, 1f, Mathf.Sin(a));
            avant = volAvantForce * Mathf.Cos(a);
        }
        Vector3 force = Vector3.up * haut + directionPoussee * avant;
        return vitesse + force * PousseeTimer * dt;
    }

    // Saut des pattes au décollage, incliné de angleDecollage dans la direction du regard
    Vector3 Sauter(Vector3 vitesse, float force)
    {
        float v = Mathf.Lerp(vitesseSautMin, vitesseSautMax, force);
        float angle = angleDecollage;
        if (ModeEffectif == ModeMontee.VitessePilotee && signalMontee == SignalMontee.Regard)
            angle = Mathf.Max(angleDecollage, AngleMonteeRegard()); // tête levée = saut plus vertical
        else if (SignalDirectionBattement)
            angle = Mathf.Max(angleDecollage, angleBattementLisse); // battement droit vers le bas = saut plus vertical
        float a = angle * Mathf.Deg2Rad;
        Vector3 dir = directionPoussee.sqrMagnitude > 0.0001f ? directionPoussee : DirectionVol();

        vitesse.y = Mathf.Max(vitesse.y, 0f) + v * Mathf.Sin(a);
        vitesse += dir * (v * Mathf.Cos(a));

        timerGrace = graceDecollage;
        bSurSol = false;
        tempsEnVol = 0f;
        return vitesse;
    }

    // Modèle hybride : l'effort (rythme x force des battements) fixe une vitesse de montée cible,
    // plafonnée par la pente (angleDecollage juste après le décollage, puis angleVol).
    Vector3 MonteePilotee(Vector3 vitesse, float dt)
    {
        if (signalMontee != SignalMontee.PenteFixe)
            return VolOriente(vitesse, dt);

        float vh = new Vector2(vitesse.x, vitesse.z).magnitude;
        float t = dureePhaseDecollage > 0f ? Mathf.Clamp01(tempsEnVol / dureePhaseDecollage) : 1f;
        float pente = Mathf.Lerp(angleDecollage, angleVol, t) * Mathf.Deg2Rad;

        float vyMax = Mathf.Min(Mathf.Tan(pente) * Mathf.Max(vh, vitesseReferencePente), vitesseMonteeMax);
        vitesseVerticaleCible = effortMontee * vyMax - (1f - effortMontee) * descenteEffortFaible;
        vitesse.y = Mathf.MoveTowards(vitesse.y, vitesseVerticaleCible, accelVerticale * dt);

        float k = Mathf.Clamp01(1f - freinageAvant * dt);
        vitesse.x *= k;
        vitesse.z *= k;
        return vitesse;
    }

    // Angle de vol voulu d'après l'inclinaison de la tête :
    // 0 dans la zone morte, 90° en levant la tête de regardPourVertical, négatif en regardant en bas.
    float AngleMonteeRegard()
    {
        float tangage = Mathf.Asin(Mathf.Clamp(teteControl.forward.y, -1f, 1f)) * Mathf.Rad2Deg; // + = vers le haut
        float t = Mathf.InverseLerp(zoneMorteRegard, Mathf.Max(regardPourVertical, zoneMorteRegard + 1f), Mathf.Abs(tangage));
        return tangage >= 0f ? t * 90f : -t * angleDescenteMax;
    }

    // L'effort fixe l'intensité de la vitesse ; le regard ou la direction des battements fixe
    // l'angle (0° à plat, 90° vertical).
    Vector3 VolOriente(Vector3 vitesse, float dt)
    {
        angleMonteeVise = signalMontee == SignalMontee.Regard ? AngleMonteeRegard() : angleBattementLisse;
        float a = angleMonteeVise * Mathf.Deg2Rad;
        float sin = Mathf.Sin(a);
        float cos = Mathf.Cos(a);

        // Monter coûte plus cher que d'avancer ; descendre ne coûte rien de plus
        float v = effortMontee * vitesseVolMax * (sin > 0f ? Mathf.Lerp(1f, efficaciteVerticale, sin) : 1f);

        // Vertical
        vitesseVerticaleCible = v * sin - (1f - effortMontee) * descenteEffortFaible;
        vitesse.y = Mathf.MoveTowards(vitesse.y, vitesseVerticaleCible, accelVerticale * dt);

        // Horizontal : on rejoint la vitesse visée dans la direction du vol (regard, ou avant du corps).
        // Si on va plus vite que visé, on ne freine que si on veut monter (on garde l'élan en vol à plat).
        Vector3 h = new Vector3(vitesse.x, 0f, vitesse.z);
        Vector3 hCible = DirectionVol() * (v * cos);
        float accel = accelHorizontale;
        if (hCible.sqrMagnitude < h.sqrMagnitude)
            accel *= Mathf.Max(sin, 0f);
        h = Vector3.MoveTowards(h, hCible, accel * dt);
        h *= Mathf.Clamp01(1f - freinageAvant * dt);

        return new Vector3(h.x, vitesse.y, h.z);
    }

    // Gravité faible en montée (sauf mode Impulsions), normale en chute
    float GraviteActuelle(float vy)
    {
        return ModeEffectif != ModeMontee.Impulsions && vy > 0f ? graviteMontee : gravite;
    }

    // Au sol : déplacement au trackpad dans la direction du regard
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

        // Légère pression vers le sol pour rester collé (pentes, bord du nid)
        return new Vector3(horizontal.x, -1f, horizontal.z);
    }

    // Sans battement ni bras en T : l'élan est conservé et la gravité courbe la trajectoire
    Vector3 Chuter(Vector3 vitesse, float dt)
    {
        // Phase de vol : en descente, plus on va vite vers l'avant, plus l'air porte
        // (gravité et vitesse de chute réduites). La montée reste due aux battements : cloche conservée.
        float g = GraviteActuelle(vitesse.y);
        float chuteMax = vitesseChuteMax;
        if (phasesSeparees && ModeEffectif != ModeMontee.VitessePilotee && vitesse.y <= 0f)
        {
            float vh = new Vector2(vitesse.x, vitesse.z).magnitude;
            float s = Mathf.Clamp01(vh / Mathf.Max(vitessePortancePleine, 0.1f));
            g *= 1f - portanceVitesse * s;
            chuteMax = Mathf.Lerp(vitesseChuteMax, chuteMaxEnVitesse, s);
        }
        vitesse.y = vitesse.y < -chuteMax
            ? Mathf.MoveTowards(vitesse.y, -chuteMax, gravite * dt)   // on rejoint doucement la chute limite
            : Mathf.Max(vitesse.y - g * dt, -chuteMax);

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

        // Si on montait encore (après un battement), on termine la cloche puis on se stabilise
        float vy = Mathf.MoveTowards(vitesse.y, -vitesseChutePlane, GraviteActuelle(vitesse.y) * dt);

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
}
