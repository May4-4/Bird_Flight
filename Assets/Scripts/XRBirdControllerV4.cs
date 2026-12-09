using UnityEngine;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using System.Collections;

using InputDevice = UnityEngine.XR.InputDevice;
using CommonUsages = UnityEngine.XR.CommonUsages;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class XRBirdControllerV4 : MonoBehaviour
{
    // ==================================================
    // REFERENCES
    // ==================================================

    [Header("Références XR")]
    public Transform teteControl;
    public Transform aileGaucheControl;
    public Transform aileDroiteControl;
    public Transform objetCameraOffset;

    [Header("Références visuelles - ne jamais mettre le XR Origin ici")]
    public Transform corpsVisuel;

    // ==================================================
    // CORPS / SOL
    // ==================================================

    [Header("Corps de l'oiseau")]
    public float hauteurYeuxOiseau = 0.5f;
    public float rayonCorps = 0.2f;
    public float margeYeuxSol = 0.15f;
    public float distanceDetectionSol = 0.10f;

    [Range(0f, 1f)]
    public float normaleSolMinY = 0.6f;

    public LayerMask masqueSol = ~0;

    // ==================================================
    // DETECTION DU BATTEMENT
    // ==================================================

    [Header("Détection du battement")]
    public float vitesseDescenteMin = 0.25f;

    [Range(0f, 1f)]
    public float amplitudeMinRatio = 0.25f;

    [Range(0f, 1.5f)]
    public float amplitudeMaxRatio = 0.90f;

    public float vitesseBattementMax = 2.5f;
    public float cooldownBattement = 0.12f;

    [Header("Qualité du battement en arc")]
    [Tooltip("Recul minimal des mains pendant la descente, rapporté à la taille du bras.")]
    public float reculMinRatio = 0.05f;

    [Tooltip("Recul considéré comme maximal, rapporté à la taille du bras.")]
    public float reculMaxRatio = 0.35f;

    [Range(0f, 1f)]
    public float poidsAmplitude = 0.60f;

    [Range(0f, 1f)]
    public float poidsVitesse = 0.25f;

    [Range(0f, 1f)]
    public float poidsArc = 0.15f;

    // ==================================================
    // INTENTION DE MONTEE
    // ==================================================

    [Header("Intention de montée par hauteur des mains")]
    [Tooltip("Hauteur moyenne des mains sous la tête correspondant à une trajectoire peu pentue.")]
    public float mainsBassesSousTete = 0.50f;

    [Tooltip("Hauteur moyenne des mains sous la tête correspondant à une trajectoire très pentue.")]
    public float mainsHautesSousTete = 0.10f;

    // ==================================================
    // DECOLLAGE
    // ==================================================

    [Header("Décollage")]
    public float vitesseSautMin = 2.2f;
    public float vitesseSautMax = 5.0f;

    [Range(10f, 80f)]
    public float angleDecollageMin = 35f;

    [Range(10f, 80f)]
    public float angleDecollageMax = 65f;

    public float graceDecollage = 0.30f;

    // ==================================================
    // VOL BATTU
    // ==================================================

    [Header("Vol battu")]
    public float vitesseAvantBattementMin = 5.5f;
    public float vitesseAvantBattementMax = 9.0f;
    public float accelAvantBattement = 4f;

    public float vitesseMonteeMax = 5f;

    [Range(5f, 60f)]
    public float angleVolMin = 15f;

    [Range(5f, 60f)]
    public float angleVolMax = 40f;

    public float gainEffortParBattement = 0.50f;
    public float decroissanceEffort = 1.0f;
    public float seuilEffort = 0.05f;
    public float descenteEffortFaible = 0.8f;
    public float accelVerticale = 6f;

    // ==================================================
    // VOL LIBRE / PLANE
    // ==================================================

    [Header("Vol libre")]
    public float gravitePersonnalisee = 5f;
    public float vitesseChuteMax = 7f;
    public float freinageAvant = 0.12f;
    public float vitesseHorizontaleMax = 12f;

    [Header("Vol plané - bras en T")]
    public float vitesseChutePlane = 0.7f;
    public float vitessePlane = 6f;
    public float accelPlane = 2f;
    public float ecartMainsTMin = 1.0f;
    public float mainsSousTeteMax = 0.5f;
    public float differenceHauteurMainsMax = 0.25f;
    public float vitesseMainsPlaneMax = 0.25f;

    // ==================================================
    // VIRAGE
    // ==================================================

    [Header("Virage par asymétrie des bras")]
    public float vitesseVirageMax = 40f;

    [Range(0f, 1f)]
    public float seuilVirage = 0.15f;

    [Range(0f, 1.5f)]
    public float virageMaxRatio = 0.8f;

    public float lissageVirage = 4f;

    // ==================================================
    // VISUEL : CABRAGE + REBOND
    // ==================================================

    [Header("Animation visuelle du corps")]
    [Tooltip("Le mesh se cabre, mais jamais le XR Origin ni la caméra.")]
    public float cabrageVisuelMax = 55f;

    [Tooltip("Rapidité du lissage de l'inclinaison visuelle.")]
    public float vitesseCabrageVisuel = 5f;

    [Tooltip("Déplacement vertical visuel maximal lors d'un battement.")]
    public float rebondVisuelMax = 0.08f;

    [Tooltip("Vitesse de retour du rebond visuel.")]
    public float vitesseRetourRebond = 4f;

    // ==================================================
    // SOL / INPUTS COMPLEMENTAIRES
    // ==================================================

    [Header("Marche au sol")]
    public XRNode mainMarche = XRNode.LeftHand;
    public bool marcheExigeClic = false;
    public float vitesseMarche = 1.5f;
    public float accelMarche = 10f;
    public float zoneMorte = 0.15f;

    [Header("Rotation par crans")]
    public bool rotationParCrans = true;
    public float angleCran = 30f;

    [Header("Actions Input System")]
    public InputActionReference actionMarche;
    public InputActionReference actionRotationCrans;

    [Header("Debug clavier")]
    public bool clavierActif = false;
    public Key toucheBattement = Key.F;
    public Key touchePlane = Key.LeftAlt;

    [Header("Anti-rebond")]
    public bool supprimerRebondCollisions = true;

    // ==================================================
    // ETAT PUBLIC
    // ==================================================

    public event System.Action<float> OnBattement;

    public bool SurSol => surSol;
    public bool Plane => plane;
    public bool Calibre => calibre;
    public Vector3 Vitesse => rb != null ? rb.linearVelocity : Vector3.zero;
    public float TauxVirage => virageLisse;
    public float EffortMontee => effortMontee;
    public float IntentionMontee => intentionMonteeDernierBattement;
    public float IntensiteBattement => intensiteDernierBattement;

    [HideInInspector]
    public float decalageVertical;

    // ==================================================
    // DEBUG INSPECTOR
    // ==================================================

    [Header("Debug - lecture seule")]
    [SerializeField] private bool surSol;
    [SerializeField] private bool plane;
    [SerializeField] private bool calibre;

    [SerializeField, Range(0f, 1f)]
    private float effortMontee;

    [SerializeField, Range(0f, 1f)]
    private float intensiteDernierBattement;

    [SerializeField, Range(0f, 1f)]
    private float intentionMonteeDernierBattement;

    [SerializeField, Range(0f, 1f)]
    private float qualiteArcDernierBattement;

    [SerializeField] private float vitesseVerticaleCible;
    [SerializeField] private float virageLisse;
    [SerializeField] private float vitesseMoyenneMains;

    // ==================================================
    // VARIABLES INTERNES
    // ==================================================

    private Rigidbody rb;
    private CapsuleCollider capsule;

    private float hauteurTeteCalibree;
    private float tailleBras;

    private Vector3 ancienneMainGaucheLocale;
    private Vector3 ancienneMainDroiteLocale;

    private Vector3 vitesseMainGaucheLocale;
    private Vector3 vitesseMainDroiteLocale;

    private bool battementEnCours;

    private Vector3 debutBattementGaucheLocale;
    private Vector3 debutBattementDroiteLocale;

    private float vitesseDescentePic;
    private float hauteurMoyenneDebutBattement;
    private float dernierBattementTemps = -10f;

    private float virageCible;
    private bool cranArme = true;
    private float sautEnAttente;
    private float timerGrace;

    private Vector3 positionCorpsVisuelRepos;
    private Quaternion rotationCorpsVisuelRepos;
    private float rebondVisuelCible;
    private float rebondVisuelActuel;

    // ==================================================
    // INITIALISATION
    // ==================================================

    IEnumerator Start()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        // Le corps physique reste droit : seul le yaw est utilisé pour le cap.
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        // Le Rigidbody sert aux collisions, pas à une aérodynamique automatique.
        rb.isKinematic = false;
        rb.useGravity = false;

        // On interdit les bascules physiques susceptibles d'être inconfortables en VR.
        rb.constraints =
            RigidbodyConstraints.FreezeRotationX |
            RigidbodyConstraints.FreezeRotationZ;

        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        ConfigurerCapsule();

        if (corpsVisuel != null)
        {
            positionCorpsVisuelRepos = corpsVisuel.localPosition;
            rotationCorpsVisuelRepos = corpsVisuel.localRotation;
        }

        // Laisse le temps au tracking XR de fournir des poses valides.
        yield return new WaitForSeconds(0.5f);

        Calibration();
    }

    void OnEnable()
    {
        actionMarche?.action?.Enable();
        actionRotationCrans?.action?.Enable();
    }

    void OnDisable()
    {
        actionMarche?.action?.Disable();
        actionRotationCrans?.action?.Disable();
    }

    void ConfigurerCapsule()
    {
        if (capsule == null)
            return;

        float hauteur =
            Mathf.Max(
                hauteurYeuxOiseau + 0.05f,
                2f * rayonCorps
            );

        capsule.direction = 1;
        capsule.radius = rayonCorps;
        capsule.height = hauteur;
        capsule.center = new Vector3(0f, hauteur * 0.5f, 0f);
    }

    public void Calibration()
    {
        if (teteControl == null ||
            aileGaucheControl == null ||
            aileDroiteControl == null ||
            objetCameraOffset == null)
        {
            Debug.LogError(
                "XRBirdControllerV4 : références XR manquantes."
            );
            return;
        }

        hauteurTeteCalibree = teteControl.localPosition.y;

        // Approximation simple de la longueur d'un bras à partir de la taille assise/debout.
        tailleBras =
            Mathf.Max(
                hauteurTeteCalibree * 0.5f,
                0.30f
            );

        ancienneMainGaucheLocale =
            PositionLocaleOiseau(aileGaucheControl);

        ancienneMainDroiteLocale =
            PositionLocaleOiseau(aileDroiteControl);

        // Centre horizontalement la tête dans le rig sans modifier son orientation.
        Vector3 teteLocale =
            PositionLocaleOiseau(teteControl);

        objetCameraOffset.localPosition -=
            new Vector3(teteLocale.x, 0f, teteLocale.z);

        AjusterHauteurYeux();

        calibre = true;
    }

    // ==================================================
    // BOUCLES UNITY
    // ==================================================

    void Update()
    {
        if (!calibre)
            return;

        LireMouvementDesMains();
        LireBattements();
        LireVirage();
        RotationParCrans();
        MettreAJourVisuel();
    }

    void LateUpdate()
    {
        if (calibre)
            AjusterHauteurYeux();
    }

    void FixedUpdate()
    {
        if (!calibre)
            return;

        float dt = Time.fixedDeltaTime;

        if (timerGrace > 0f)
            timerGrace -= dt;

        surSol =
            timerGrace <= 0f &&
            DetecterSol();

        Vector3 vitesse =
            rb.linearVelocity;

        if (sautEnAttente > 0f)
        {
            if (surSol)
            {
                vitesse =
                    AppliquerDecollage(
                        vitesse,
                        sautEnAttente,
                        intentionMonteeDernierBattement
                    );
            }

            sautEnAttente = 0f;
        }

        if (surSol)
        {
            effortMontee = 0f;
            vitesseVerticaleCible = 0f;

            vitesse =
                Marcher(vitesse, dt);
        }
        else
        {
            // L'effort diminue progressivement si le joueur ne rebat pas des ailes.
            effortMontee *=
                Mathf.Exp(
                    -decroissanceEffort * dt
                );

            if (effortMontee > seuilEffort)
            {
                vitesse =
                    VolBattant(vitesse, dt);
            }
            else if (plane)
            {
                vitesse =
                    Planer(vitesse, dt);
            }
            else
            {
                vitesse =
                    Chuter(vitesse, dt);
            }
        }

        vitesse =
            LimiterVitesseHorizontale(vitesse);

        vitesse =
            AppliquerVirage(vitesse, dt);

        rb.linearVelocity =
            vitesse;
    }

    // ==================================================
    // MESURE DES MAINS
    // ==================================================

    void LireMouvementDesMains()
    {
        float dt =
            Mathf.Max(
                Time.deltaTime,
                0.0001f
            );

        Vector3 gauche =
            PositionLocaleOiseau(aileGaucheControl);

        Vector3 droite =
            PositionLocaleOiseau(aileDroiteControl);

        vitesseMainGaucheLocale =
            (gauche - ancienneMainGaucheLocale) / dt;

        vitesseMainDroiteLocale =
            (droite - ancienneMainDroiteLocale) / dt;

        ancienneMainGaucheLocale =
            gauche;

        ancienneMainDroiteLocale =
            droite;

        vitesseMoyenneMains =
            (
                vitesseMainGaucheLocale.magnitude +
                vitesseMainDroiteLocale.magnitude
            ) * 0.5f;
    }

    // ==================================================
    // DETECTION DU BATTEMENT
    // ==================================================

    void LireBattements()
    {
        Vector3 gauche =
            PositionLocaleOiseau(aileGaucheControl);

        Vector3 droite =
            PositionLocaleOiseau(aileDroiteControl);

        bool deuxMainsDescendent =
            vitesseMainGaucheLocale.y < -vitesseDescenteMin &&
            vitesseMainDroiteLocale.y < -vitesseDescenteMin;

        if (deuxMainsDescendent && !battementEnCours)
        {
            battementEnCours = true;

            debutBattementGaucheLocale =
                gauche;

            debutBattementDroiteLocale =
                droite;

            vitesseDescentePic = 0f;

            // Cette hauteur sera transformée en "intention de monter".
            hauteurMoyenneDebutBattement =
                ((gauche.y + droite.y) * 0.5f)
                - PositionLocaleOiseau(teteControl).y;
        }

        if (battementEnCours)
        {
            float vitesseMoyenneDescente =
                Mathf.Max(
                    0f,
                    -(
                        vitesseMainGaucheLocale.y +
                        vitesseMainDroiteLocale.y
                    ) * 0.5f
                );

            vitesseDescentePic =
                Mathf.Max(
                    vitesseDescentePic,
                    vitesseMoyenneDescente
                );
        }

        if (!deuxMainsDescendent && battementEnCours)
        {
            battementEnCours = false;

            EvaluerEtDeclencherBattement(
                gauche,
                droite
            );
        }

        Keyboard clavier =
            clavierActif
            ? Keyboard.current
            : null;

        if (clavier != null &&
            clavier[toucheBattement].wasPressedThisFrame)
        {
            intensiteDernierBattement = 1f;
            intentionMonteeDernierBattement = 0.5f;
            qualiteArcDernierBattement = 1f;
            DeclencherBattement(1f, 0.5f);
        }

        bool brasEnT =
            BrasEnT() ||
            (
                clavier != null &&
                clavier[touchePlane].isPressed
            );

        plane =
            !surSol &&
            !battementEnCours &&
            effortMontee <= seuilEffort &&
            brasEnT;
    }

    void EvaluerEtDeclencherBattement(
        Vector3 gaucheFin,
        Vector3 droiteFin
    )
    {
        float amplitudeGauche =
            debutBattementGaucheLocale.y
            - gaucheFin.y;

        float amplitudeDroite =
            debutBattementDroiteLocale.y
            - droiteFin.y;

        float amplitude =
            Mathf.Min(
                amplitudeGauche,
                amplitudeDroite
            );

        float ratioAmplitude =
            amplitude /
            Mathf.Max(
                tailleBras,
                0.001f
            );

        if (ratioAmplitude < amplitudeMinRatio)
            return;

        if (Time.time - dernierBattementTemps < cooldownBattement)
            return;

        // 1) Intensité liée à l'amplitude verticale.
        float intensiteAmplitude =
            Mathf.InverseLerp(
                amplitudeMinRatio,
                amplitudeMaxRatio,
                ratioAmplitude
            );

        // 2) Intensité liée à la vitesse de descente.
        float intensiteVitesse =
            Mathf.Clamp01(
                vitesseDescentePic /
                Mathf.Max(vitesseBattementMax, 0.01f)
            );

        // 3) Qualité de l'arc : pendant la descente, les mains doivent aussi reculer.
        // Dans le repère local de l'oiseau, +Z = avant, donc un recul fait diminuer Z.
        float reculGauche =
            debutBattementGaucheLocale.z
            - gaucheFin.z;

        float reculDroite =
            debutBattementDroiteLocale.z
            - droiteFin.z;

        float recul =
            Mathf.Max(
                0f,
                Mathf.Min(
                    reculGauche,
                    reculDroite
                )
            );

        float ratioRecul =
            recul /
            Mathf.Max(
                tailleBras,
                0.001f
            );

        float qualiteArc =
            Mathf.InverseLerp(
                reculMinRatio,
                reculMaxRatio,
                ratioRecul
            );

        qualiteArcDernierBattement =
            qualiteArc;

        // Les trois poids sont renormalisés pour rester intuitifs dans l'Inspector.
        float sommePoids =
            Mathf.Max(
                poidsAmplitude +
                poidsVitesse +
                poidsArc,
                0.001f
            );

        float intensite =
            (
                poidsAmplitude * intensiteAmplitude +
                poidsVitesse * intensiteVitesse +
                poidsArc * qualiteArc
            ) / sommePoids;

        intensite =
            Mathf.Clamp01(intensite);

        // La hauteur de départ des bras contrôle la pente, pas la puissance.
        float mainsSousTete =
            -hauteurMoyenneDebutBattement;

        // 0 = mains basses, 1 = mains hautes.
        // Exemple avec 0.50 m et 0.10 m sous la tête :
        // 0.50 -> 0 ; 0.30 -> 0.5 ; 0.10 -> 1.
        float denominateur =
            Mathf.Max(
                mainsBassesSousTete - mainsHautesSousTete,
                0.001f
            );

        float intentionMontee =
            Mathf.Clamp01(
                (mainsBassesSousTete - mainsSousTete)
                / denominateur
            );

        intensiteDernierBattement =
            intensite;

        intentionMonteeDernierBattement =
            intentionMontee;

        DeclencherBattement(
            intensite,
            intentionMontee
        );
    }

    void DeclencherBattement(
        float intensite,
        float intentionMontee
    )
    {
        intensite =
            Mathf.Clamp01(intensite);

        intentionMontee =
            Mathf.Clamp01(intentionMontee);

        dernierBattementTemps =
            Time.time;

        effortMontee =
            Mathf.Clamp01(
                effortMontee +
                intensite * gainEffortParBattement
            );

        // Le rebond est uniquement visuel.
        rebondVisuelCible =
            rebondVisuelMax * intensite;

        if (surSol)
        {
            sautEnAttente =
                Mathf.Max(
                    sautEnAttente,
                    Mathf.Max(intensite, 0.01f)
                );
        }

        OnBattement?.Invoke(intensite);
    }

    // ==================================================
    // PLANER
    // ==================================================

    bool BrasEnT()
    {
        Vector3 gauche =
            aileGaucheControl.position;

        Vector3 droite =
            aileDroiteControl.position;

        Vector3 ecartHorizontal =
            droite - gauche;

        ecartHorizontal.y = 0f;

        float teteY =
            teteControl.position.y;

        float differenceHauteur =
            Mathf.Abs(
                gauche.y - droite.y
            );

        bool mainsImmobiles =
            vitesseMainGaucheLocale.magnitude <= vitesseMainsPlaneMax &&
            vitesseMainDroiteLocale.magnitude <= vitesseMainsPlaneMax;

        return
            ecartHorizontal.magnitude >= ecartMainsTMin &&
            gauche.y >= teteY - mainsSousTeteMax &&
            droite.y >= teteY - mainsSousTeteMax &&
            differenceHauteur <= differenceHauteurMainsMax &&
            mainsImmobiles;
    }

    // ==================================================
    // VIRAGE
    // ==================================================

    void LireVirage()
    {
        if (surSol || battementEnCours)
        {
            virageCible = 0f;
            return;
        }

        float gaucheY =
            PositionLocaleOiseau(aileGaucheControl).y;

        float droiteY =
            PositionLocaleOiseau(aileDroiteControl).y;

        float ratio =
            (gaucheY - droiteY) /
            Mathf.Max(
                tailleBras,
                0.001f
            );

        float absRatio =
            Mathf.Abs(ratio);

        if (absRatio < seuilVirage)
        {
            virageCible = 0f;
        }
        else
        {
            virageCible =
                Mathf.Sign(ratio) *
                Mathf.InverseLerp(
                    seuilVirage,
                    virageMaxRatio,
                    absRatio
                );
        }

        Keyboard clavier =
            clavierActif
            ? Keyboard.current
            : null;

        if (clavier != null)
        {
            if (clavier.leftArrowKey.isPressed)
                virageCible = -1f;

            if (clavier.rightArrowKey.isPressed)
                virageCible = 1f;
        }
    }

    Vector3 AppliquerVirage(
        Vector3 vitesse,
        float dt
    )
    {
        virageLisse =
            Mathf.MoveTowards(
                virageLisse,
                virageCible,
                lissageVirage * dt
            );

        if (surSol ||
            Mathf.Abs(virageLisse) < 0.001f)
        {
            return vitesse;
        }

        Quaternion rotation =
            Quaternion.Euler(
                0f,
                virageLisse *
                vitesseVirageMax *
                dt,
                0f
            );

        rb.MoveRotation(
            rb.rotation * rotation
        );

        // La vitesse suit le cap, ce qui donne un virage contrôlé.
        return rotation * vitesse;
    }

    // ==================================================
    // DECOLLAGE
    // ==================================================

    Vector3 AppliquerDecollage(
        Vector3 vitesse,
        float intensite,
        float intentionMontee
    )
    {
        float vitesseSaut =
            Mathf.Lerp(
                vitesseSautMin,
                vitesseSautMax,
                intensite
            );

        float angleDegres =
            Mathf.Lerp(
                angleDecollageMin,
                angleDecollageMax,
                intentionMontee
            );

        float angleRadians =
            angleDegres *
            Mathf.Deg2Rad;

        Vector3 directionVol =
            DirectionOiseau();

        float vitesseAvant =
            vitesseSaut *
            Mathf.Cos(angleRadians);

        float vitesseHaut =
            vitesseSaut *
            Mathf.Sin(angleRadians);

        Vector3 horizontalActuel =
            Vector3.ProjectOnPlane(
                vitesse,
                Vector3.up
            );

        Vector3 horizontalCible =
            directionVol *
            Mathf.Max(
                horizontalActuel.magnitude,
                vitesseAvant
            );

        vitesse.x =
            horizontalCible.x;

        vitesse.z =
            horizontalCible.z;

        vitesse.y =
            Mathf.Max(vitesse.y, 0f) +
            vitesseHaut;

        timerGrace =
            graceDecollage;

        surSol =
            false;

        return vitesse;
    }

    // ==================================================
    // VOL BATTU
    // ==================================================

    Vector3 VolBattant(
        Vector3 vitesse,
        float dt
    )
    {
        Vector3 directionVol =
            DirectionOiseau();

        Vector3 horizontal =
            Vector3.ProjectOnPlane(
                vitesse,
                Vector3.up
            );

        // L'intensité du dernier battement règle la vitesse avant désirée.
        float vitesseAvantCible =
            Mathf.Lerp(
                vitesseAvantBattementMin,
                vitesseAvantBattementMax,
                intensiteDernierBattement
            );

        float vitesseAvantActuelle =
            Vector3.Dot(
                horizontal,
                directionVol
            );

        float nouvelleVitesseAvant =
            Mathf.MoveTowards(
                vitesseAvantActuelle,
                vitesseAvantCible,
                accelAvantBattement * dt
            );

        horizontal =
            directionVol *
            Mathf.Max(
                0f,
                nouvelleVitesseAvant
            );

        // L'intention de montée règle la pente.
        float angleVol =
            Mathf.Lerp(
                angleVolMin,
                angleVolMax,
                intentionMonteeDernierBattement
            );

        float pente =
            angleVol *
            Mathf.Deg2Rad;

        float monteeMaxParPente =
            Mathf.Tan(pente) *
            Mathf.Max(
                horizontal.magnitude,
                0.5f
            );

        float monteeMax =
            Mathf.Min(
                monteeMaxParPente,
                vitesseMonteeMax
            );

        // L'effort accumulé permet de maintenir la montée si les battements sont réguliers.
        vitesseVerticaleCible =
            Mathf.Lerp(
                -descenteEffortFaible,
                monteeMax,
                effortMontee
            );

        vitesse.y =
            Mathf.MoveTowards(
                vitesse.y,
                vitesseVerticaleCible,
                accelVerticale * dt
            );

        return new Vector3(
            horizontal.x,
            vitesse.y,
            horizontal.z
        );
    }

    // ==================================================
    // VOL PLANE / CHUTE
    // ==================================================

    Vector3 Planer(
        Vector3 vitesse,
        float dt
    )
    {
        Vector3 horizontal =
            Vector3.ProjectOnPlane(
                vitesse,
                Vector3.up
            );

        float vitesseHorizontale =
            horizontal.magnitude;

        Vector3 direction =
            vitesseHorizontale > 0.1f
            ? horizontal.normalized
            : DirectionOiseau();

        vitesseHorizontale =
            Mathf.MoveTowards(
                vitesseHorizontale,
                vitessePlane,
                accelPlane * dt
            );

        horizontal =
            direction *
            vitesseHorizontale;

        float vertical =
            Mathf.MoveTowards(
                vitesse.y,
                -vitesseChutePlane,
                gravitePersonnalisee * dt
            );

        vitesseVerticaleCible =
            -vitesseChutePlane;

        return new Vector3(
            horizontal.x,
            vertical,
            horizontal.z
        );
    }

    Vector3 Chuter(
        Vector3 vitesse,
        float dt
    )
    {
        vitesse.y =
            Mathf.Max(
                vitesse.y -
                gravitePersonnalisee * dt,
                -vitesseChuteMax
            );

        float attenuation =
            Mathf.Clamp01(
                1f -
                freinageAvant * dt
            );

        vitesse.x *= attenuation;
        vitesse.z *= attenuation;

        vitesseVerticaleCible =
            -vitesseChuteMax;

        return vitesse;
    }

    Vector3 LimiterVitesseHorizontale(
        Vector3 vitesse
    )
    {
        Vector3 horizontal =
            Vector3.ProjectOnPlane(
                vitesse,
                Vector3.up
            );

        if (horizontal.magnitude <= vitesseHorizontaleMax)
            return vitesse;

        horizontal =
            horizontal.normalized *
            vitesseHorizontaleMax;

        vitesse.x =
            horizontal.x;

        vitesse.z =
            horizontal.z;

        return vitesse;
    }

    // ==================================================
    // VISUEL
    // ==================================================

    void MettreAJourVisuel()
    {
        if (corpsVisuel == null)
            return;

        // Plus l'intention de montée est forte, plus le mesh se cabre.
        float cabrageCible =
            -cabrageVisuelMax *
            intentionMonteeDernierBattement *
            effortMontee;

        Quaternion rotationCible =
            rotationCorpsVisuelRepos *
            Quaternion.Euler(
                cabrageCible,
                0f,
                0f
            );

        corpsVisuel.localRotation =
            Quaternion.Slerp(
                corpsVisuel.localRotation,
                rotationCible,
                vitesseCabrageVisuel *
                Time.deltaTime
            );

        rebondVisuelActuel =
            Mathf.MoveTowards(
                rebondVisuelActuel,
                rebondVisuelCible,
                vitesseRetourRebond *
                Time.deltaTime
            );

        corpsVisuel.localPosition =
            positionCorpsVisuelRepos +
            Vector3.up *
            rebondVisuelActuel;

        // Le pic est bref : après l'impulsion visuelle, on revient vers zéro.
        rebondVisuelCible =
            Mathf.MoveTowards(
                rebondVisuelCible,
                0f,
                vitesseRetourRebond *
                Time.deltaTime
            );
    }

    // ==================================================
    // MARCHE AU SOL
    // ==================================================

    Vector3 Marcher(
        Vector3 vitesse,
        float dt
    )
    {
        Vector2 axe =
            LireAction(actionMarche);

        if (axe.magnitude < zoneMorte)
        {
            axe =
                LireAxe(
                    mainMarche,
                    marcheExigeClic
                );
        }

        Keyboard clavier =
            clavierActif
            ? Keyboard.current
            : null;

        if (clavier != null)
        {
            Vector2 fleches =
                new Vector2(
                    (clavier.rightArrowKey.isPressed ? 1f : 0f)
                    -
                    (clavier.leftArrowKey.isPressed ? 1f : 0f),

                    (clavier.upArrowKey.isPressed ? 1f : 0f)
                    -
                    (clavier.downArrowKey.isPressed ? 1f : 0f)
                );

            if (fleches != Vector2.zero)
                axe = fleches;
        }

        if (axe.magnitude < zoneMorte)
            axe = Vector2.zero;
        else
            axe = Vector2.ClampMagnitude(axe, 1f);

        // Au sol seulement, avancer selon le regard est volontaire.
        Vector3 avant =
            DirectionRegardHorizontale();

        Vector3 droite =
            Vector3.Cross(
                Vector3.up,
                avant
            );

        Vector3 cible =
            (avant * axe.y +
             droite * axe.x) *
            vitesseMarche;

        Vector3 horizontal =
            Vector3.ProjectOnPlane(
                vitesse,
                Vector3.up
            );

        horizontal =
            Vector3.MoveTowards(
                horizontal,
                cible,
                accelMarche * dt
            );

        return new Vector3(
            horizontal.x,
            0f,
            horizontal.z
        );
    }

    // ==================================================
    // SOL / COLLISIONS
    // ==================================================

    bool DetecterSol()
    {
        float rayon =
            rayonCorps * 0.90f;

        Vector3 origine =
            rb.position +
            Vector3.up *
            (rayonCorps + 0.02f);

        float distance =
            (rayonCorps + 0.02f)
            - rayon
            + distanceDetectionSol;

        RaycastHit[] hits =
            Physics.SphereCastAll(
                origine,
                rayon,
                Vector3.down,
                distance,
                masqueSol,
                QueryTriggerInteraction.Ignore
            );

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == capsule)
                continue;

            if (hit.normal.y >= normaleSolMinY)
                return true;
        }

        return false;
    }

    void OnCollisionEnter(
        Collision collision
    )
    {
        if (!supprimerRebondCollisions ||
            collision.contactCount == 0)
        {
            return;
        }

        Vector3 vitesse =
            rb.linearVelocity;

        foreach (ContactPoint contact in collision.contacts)
        {
            float composanteDansSurface =
                Vector3.Dot(
                    vitesse,
                    contact.normal
                );

            if (composanteDansSurface < 0f)
            {
                vitesse -=
                    contact.normal *
                    composanteDansSurface;
            }
        }

        rb.linearVelocity =
            vitesse;
    }

    // ==================================================
    // CAMERA / CALIBRATION
    // ==================================================

    void AjusterHauteurYeux()
    {
        Vector3 position =
            objetCameraOffset.localPosition;

        position.y =
            hauteurYeuxOiseau
            - hauteurTeteCalibree
            + decalageVertical;

        float yeux =
            position.y +
            teteControl.localPosition.y;

        if (yeux < margeYeuxSol)
        {
            position.y +=
                margeYeuxSol - yeux;
        }

        objetCameraOffset.localPosition =
            position;
    }

    // ==================================================
    // SNAP TURN
    // ==================================================

    void RotationParCrans()
    {
        if (!rotationParCrans)
            return;

        XRNode autreMain =
            mainMarche == XRNode.LeftHand
            ? XRNode.RightHand
            : XRNode.LeftHand;

        Vector2 axe =
            LireAction(
                actionRotationCrans
            );

        if (axe == Vector2.zero)
            axe = LireAxe(autreMain, false);

        if (cranArme &&
            Mathf.Abs(axe.x) > 0.7f)
        {
            cranArme = false;

            float angle =
                Mathf.Sign(axe.x) *
                angleCran;

            Quaternion rotation =
                Quaternion.Euler(
                    0f,
                    angle,
                    0f
                );

            Vector3 pivot =
                teteControl.position;

            rb.position =
                pivot +
                rotation *
                (rb.position - pivot);

            rb.rotation =
                rotation *
                rb.rotation;

            rb.linearVelocity =
                rotation *
                rb.linearVelocity;
        }
        else if (Mathf.Abs(axe.x) < 0.3f)
        {
            cranArme = true;
        }
    }

    // ==================================================
    // HELPERS INPUT
    // ==================================================

    static Vector2 LireAction(
        InputActionReference reference
    )
    {
        if (reference == null ||
            reference.action == null)
        {
            return Vector2.zero;
        }

        return reference.action.ReadValue<Vector2>();
    }

    Vector2 LireAxe(
        XRNode main,
        bool exigeClic
    )
    {
        InputDevice device =
            InputDevices.GetDeviceAtXRNode(
                main
            );

        if (!device.isValid)
            return Vector2.zero;

        if (exigeClic)
        {
            bool clicValide =
                device.TryGetFeatureValue(
                    CommonUsages.primary2DAxisClick,
                    out bool clic
                );

            if (!clicValide || !clic)
                return Vector2.zero;
        }

        return device.TryGetFeatureValue(
            CommonUsages.primary2DAxis,
            out Vector2 axe
        )
            ? axe
            : Vector2.zero;
    }

    // ==================================================
    // HELPERS GEOMETRIE
    // ==================================================

    Vector3 PositionLocaleOiseau(
        Transform element
    )
    {
        return transform.InverseTransformPoint(
            element.position
        );
    }

    Vector3 DirectionOiseau()
    {
        Vector3 direction =
            Vector3.ProjectOnPlane(
                transform.forward,
                Vector3.up
            );

        return direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : Vector3.forward;
    }

    Vector3 DirectionRegardHorizontale()
    {
        Vector3 direction =
            Vector3.ProjectOnPlane(
                teteControl.forward,
                Vector3.up
            );

        return direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : DirectionOiseau();
    }

    // ==================================================
    // VALIDATION INSPECTOR
    // ==================================================

    void OnValidate()
    {
        if (capsule == null)
            capsule = GetComponent<CapsuleCollider>();

        if (capsule != null)
            ConfigurerCapsule();

        amplitudeMaxRatio =
            Mathf.Max(
                amplitudeMaxRatio,
                amplitudeMinRatio + 0.01f
            );

        reculMaxRatio =
            Mathf.Max(
                reculMaxRatio,
                reculMinRatio + 0.01f
            );

        virageMaxRatio =
            Mathf.Max(
                virageMaxRatio,
                seuilVirage + 0.01f
            );

        vitesseBattementMax =
            Mathf.Max(
                vitesseBattementMax,
                0.01f
            );

        cooldownBattement =
            Mathf.Max(
                cooldownBattement,
                0f
            );

        mainsBassesSousTete =
            Mathf.Max(
                mainsBassesSousTete,
                mainsHautesSousTete + 0.01f
            );

        angleDecollageMax =
            Mathf.Max(
                angleDecollageMax,
                angleDecollageMin
            );

        angleVolMax =
            Mathf.Max(
                angleVolMax,
                angleVolMin
            );
    }
}
