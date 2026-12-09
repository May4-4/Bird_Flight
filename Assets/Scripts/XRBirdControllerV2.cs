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

    [Header("Poussée (m/s²)")]
    public float pousseeDuree = 0.3f;    // durée de la poussée pour un battement de 1 (s)
    public float maxPoussee = 5f;
    public float SupEnvolForce = 30f;    // vers le haut, au sol
    public float volHautForce = 30f;     // vers le haut, en vol
    public float volAvantForce = 10f;    // vers l'avant (direction du regard)
    public float maxAvantVitesse = 12f;  // vitesse horizontale max
    [Tooltip("Coché : poussée constante pendant force x pousseeDuree (effet proportionnel à la force).\n"
           + "Décoché : comportement du 8/12 (effet ~ force², les battements rapprochés s'empilent).")]
    public bool pousseeLineaire = true;
    [Tooltip("m/s : vitesse de montée max pendant la poussée (confort VR). 0 = pas de limite.")]
    public float vitesseMonteeMax = 3f;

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

    // ==================================================
    // ÉTAT EXPOSÉ (utilisé par FlightFeedback)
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

    // Détail d'un battement détecté aux bras (pas émis pour la touche clavier)
    public struct InfoBattement
    {
        public float force;          // 0..1 (0 = trop petit, ignoré)
        public float ratio;          // amplitude / tailleBras
        public float duree;          // s : durée de la descente des bras
        public Vector3 debutG, finG; // positions des mains dans le repère du rig
        public Vector3 debutD, finD;
    }
    public event System.Action<InfoBattement> OnBattementDetaille;

    [HideInInspector] public float decalageVertical; // décalage caméra additionnel (oscillation expérimentale)

    [Header("Debug (lecture seule)")]
    [SerializeField] private bool bSurSol;
    [SerializeField] private bool bPlane;
    [SerializeField] private float hauteurYeuxActuelle;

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

    void Battre(float force)
    {
        PousseeTimer = Mathf.Min(PousseeTimer + force, maxPoussee);
        directionPoussee = DirectionRegard();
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

        bSurSol = DetecterSol();
        Vector3 vitesse = rb.linearVelocity;

        if (PousseeTimer > 0f)
        {
            vitesse = ApplyPoussee(vitesse, dt);
            PousseeTimer = Mathf.MoveTowards(PousseeTimer, 0f, dt / pousseeDuree);
        }

        if (bSurSol && PousseeTimer <= 0f)
            vitesse = Marcher(vitesse, dt);
        else if (bPlane)
            vitesse = Planer(vitesse, dt);
        else if (!bSurSol)
            vitesse = Chuter(vitesse, dt);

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

        // Si on montait encore (après un battement), on termine la cloche puis on se stabilise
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
}
