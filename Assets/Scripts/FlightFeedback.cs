using UnityEngine;
using UnityEngine.XR;

/*
 * Indices sensoriels du vol, sans bouger la caméra (sauf option expérimentale).
 * À placer sur le XR Origin, à côté de XRBirdControllerV2.
 *
 *  - Vent : son procédural dont le volume et la "brillance" suivent la vitesse.
 *  - Souffle : bouffée de vent à chaque battement.
 *  - Vibrations : impulsion dans les deux manettes à chaque battement, vibration légère en piqué.
 *  - Particules : poussières fixes dans le monde autour de la tête (parallaxe = sensation de vitesse).
 *  - Vignette de confort : champ de vision réduit en périphérie quand on va vite ou qu'on tourne.
 *  - Oscillation (expérimentale, désactivée) : petite bosse verticale de la caméra par battement.
 *
 * Chaque bloc s'active/désactive dans l'Inspector pour comparer au casque.
 */
[RequireComponent(typeof(XRBirdControllerV2))]
public class FlightFeedback : MonoBehaviour
{
    [Header("Vitesses de référence (m/s)")]
    public float vitesseMin = 1f;    // en dessous : aucun effet
    public float vitesseMax = 12f;   // effet maximal

    [Header("Vent (son procédural)")]
    public bool ventActif = true;
    [Range(0f, 1f)] public float volumeMax = 0.5f;
    public float coupureMin = 200f;   // Hz à vitesse faible (vent sourd)
    public float coupureMax = 1500f;  // Hz à vitesse max (vent sifflant)
    public float souffleBattement = 0.4f; // bouffée ajoutée par battement de force 1
    public float dureeSouffle = 0.5f;

    [Header("Vibrations des manettes")]
    public bool vibrationsActives = true;
    [Range(0f, 1f)] public float vibrationBattementMin = 0.2f;
    [Range(0f, 1f)] public float vibrationBattementMax = 0.7f;
    public float dureeVibrationBattement = 0.12f;
    public float vitesseChutePique = 4f;   // m/s vers le bas : début de la vibration de piqué
    [Range(0f, 1f)] public float vibrationPiqueMax = 0.3f;

    [Header("Particules de vitesse")]
    public bool particulesActives = true;
    public Material materiauParticules;   // vide : matériau URP Particles/Unlit créé automatiquement
    public float emissionMax = 120f;      // particules/s à vitesse max
    public Vector3 zoneEmission = new Vector3(8f, 5f, 8f);
    public float tailleParticule = 0.03f;

    [Header("Vignette de confort")]
    public bool vignetteActive = true;
    public GameObject prefabVignette;     // Samples/XR Interaction Toolkit/.../TunnelingVignette.prefab
    [Range(0f, 1f)] public float ouvertureMin = 0.6f; // 1 = pas de vignette
    [Range(0f, 1f)] public float poidsVirage = 0.6f;
    public float lissageVignette = 3f;

    [Header("Oscillation caméra (expérimental)")]
    public bool oscillationActive = false;
    public float amplitudeOscillation = 0.04f; // m pour un battement de force 1
    public float dureeOscillation = 0.4f;      // s

    private XRBirdControllerV2 bird;
    private Transform tete;

    private WindNoise vent;
    private float souffle;

    private ParticleSystem particules;
    private ParticleSystem.EmissionModule emission;

    private Material materiauVignette;
    private float ouverture = 1f;
    private static readonly int ApertureId = Shader.PropertyToID("_ApertureSize");

    private float tempsOscillation = -1f;
    private float forceOscillation;
    private float prochaineVibrationPique;

    void Awake()
    {
        bird = GetComponent<XRBirdControllerV2>();
    }

    void OnEnable()  { if (bird != null) bird.OnBattement += SurBattement; }
    void OnDisable() { if (bird != null) bird.OnBattement -= SurBattement; }

    void Start()
    {
        tete = bird.teteControl;
        if (ventActif) CreerVent();
        if (particulesActives) CreerParticules();
        if (vignetteActive && prefabVignette != null) CreerVignette();
    }

    // ==================================================
    // CRÉATION
    // ==================================================
    void CreerVent()
    {
        var go = new GameObject("Vent (FlightFeedback)");
        go.transform.SetParent(tete, false);

        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 1f;

        vent = go.AddComponent<WindNoise>();
        source.Play();
    }

    void CreerParticules()
    {
        var go = new GameObject("Particules vitesse (FlightFeedback)");
        go.transform.SetParent(tete, false);
        go.transform.localPosition = new Vector3(0f, 0f, zoneEmission.z * 0.5f);

        particules = go.AddComponent<ParticleSystem>();
        particules.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particules.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // fixes dans le monde
        main.startSpeed = 0f;
        main.startLifetime = 1.5f;
        main.startSize = tailleParticule;
        main.startColor = new Color(1f, 1f, 1f, 0.6f);
        main.maxParticles = 400;
        main.playOnAwake = false;

        emission = particules.emission;
        emission.rateOverTime = 0f;

        var forme = particules.shape;
        forme.shapeType = ParticleSystemShapeType.Box;
        forme.scale = zoneEmission;

        var couleur = particules.colorOverLifetime;
        couleur.enabled = true;
        var degrade = new Gradient();
        degrade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        couleur.color = degrade;

        var rendu = go.GetComponent<ParticleSystemRenderer>();
        if (materiauParticules == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s != null) materiauParticules = new Material(s);
        }
        if (materiauParticules != null) rendu.sharedMaterial = materiauParticules;

        particules.Play();
    }

    void CreerVignette()
    {
        GameObject v = Instantiate(prefabVignette, tete, false);
        v.name = "Vignette (FlightFeedback)";

        // Le prefab contient le contrôleur XRI qui piloterait l'ouverture lui-même : on le coupe
        foreach (var mb in v.GetComponentsInChildren<MonoBehaviour>())
            mb.enabled = false;

        var rendu = v.GetComponentInChildren<Renderer>();
        if (rendu != null)
        {
            rendu.enabled = true;
            materiauVignette = rendu.material; // instance propre à ce rig
            materiauVignette.SetFloat(ApertureId, 1f);
        }
    }

    // ==================================================
    // ÉVÉNEMENTS
    // ==================================================
    void SurBattement(float force)
    {
        if (ventActif) souffle = Mathf.Max(souffle, force * souffleBattement);

        if (vibrationsActives)
        {
            float amp = Mathf.Lerp(vibrationBattementMin, vibrationBattementMax, force);
            Vibrer(XRNode.LeftHand, amp, dureeVibrationBattement);
            Vibrer(XRNode.RightHand, amp, dureeVibrationBattement);
        }

        if (oscillationActive)
        {
            tempsOscillation = 0f;
            forceOscillation = force;
        }
    }

    static void Vibrer(XRNode main, float amplitude, float duree)
    {
        InputDevice d = InputDevices.GetDeviceAtXRNode(main);
        if (d.isValid) d.SendHapticImpulse(0u, amplitude, duree);
    }

    // ==================================================
    // MISE À JOUR
    // ==================================================
    void Update()
    {
        if (!bird.Calibre) return;

        Vector3 v = bird.Vitesse;
        float intensite = Mathf.InverseLerp(vitesseMin, vitesseMax, v.magnitude);

        // Vent
        souffle = Mathf.MoveTowards(souffle, 0f, Time.deltaTime * souffleBattement / Mathf.Max(dureeSouffle, 0.01f));
        if (vent != null)
        {
            float niveau = Mathf.Clamp01(intensite + souffle);
            vent.gainCible = ventActif ? niveau * volumeMax : 0f;
            vent.coupureCible = Mathf.Lerp(coupureMin, coupureMax, niveau);
        }

        // Vibration de piqué
        if (vibrationsActives && !bird.SurSol && -v.y > vitesseChutePique && Time.time >= prochaineVibrationPique)
        {
            float amp = vibrationPiqueMax * Mathf.InverseLerp(vitesseChutePique, vitesseChutePique * 2f, -v.y);
            Vibrer(XRNode.LeftHand, amp, 0.1f);
            Vibrer(XRNode.RightHand, amp, 0.1f);
            prochaineVibrationPique = Time.time + 0.1f;
        }

        // Particules : émises en avant dans le sens du déplacement
        if (particules != null)
        {
            emission.rateOverTime = particulesActives ? intensite * emissionMax : 0f;
            Vector3 dirLocale = v.sqrMagnitude > 0.01f ? tete.InverseTransformDirection(v.normalized) : Vector3.forward;
            particules.transform.localPosition = dirLocale * (zoneEmission.z * 0.5f);
        }

        // Vignette
        if (materiauVignette != null)
        {
            float besoin = vignetteActive && !bird.SurSol
                ? Mathf.Max(intensite, Mathf.Abs(bird.TauxVirage) * poidsVirage)
                : 0f;
            float cible = Mathf.Lerp(1f, ouvertureMin, besoin);
            ouverture = Mathf.MoveTowards(ouverture, cible, lissageVignette * Time.deltaTime);
            materiauVignette.SetFloat(ApertureId, ouverture);
        }

        // Oscillation expérimentale : une seule demi-sinusoïde par battement, jamais en continu
        if (oscillationActive && tempsOscillation >= 0f)
        {
            tempsOscillation += Time.deltaTime;
            float t = tempsOscillation / Mathf.Max(dureeOscillation, 0.01f);
            if (t >= 1f)
            {
                bird.decalageVertical = 0f;
                tempsOscillation = -1f;
            }
            else
            {
                bird.decalageVertical = amplitudeOscillation * forceOscillation * Mathf.Sin(Mathf.PI * t);
            }
        }
        else if (!oscillationActive)
        {
            bird.decalageVertical = 0f;
        }
    }
}
