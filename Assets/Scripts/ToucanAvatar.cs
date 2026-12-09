using UnityEngine;

/*
 * Corps visible de l'oiseau en première personne : le toucan (Animal pack deluxe v2).
 *
 * À placer sur le XR Origin, à côté de XRBirdControllerV2.
 * Au lancement, le toucan est créé comme enfant de la caméra (la tête) : son bec reste
 * toujours dans le bas du champ de vision et suit les mouvements de tête.
 *
 * Animations (états du Tucano_bird_anim_controller) :
 *  - au sol : idle / walk ; en vol : fly après un battement, fly idle sinon ;
 *  - "bite" (coup de bec) quand un ver est attrapé (le score du GameManager augmente),
 *    quel que soit le script qui attrape le ver (VocalRayCasting, RayCasting, WormCollect).
 */
public class ToucanAvatar : MonoBehaviour
{
    [Header("Modèle")]
    public GameObject prefabToucan;          // Tucano_bird_v1 ou Tucano_bird_v2
    public Transform tete;                   // Main Camera
    public float echelle = 1.75f;            // toucan d'origine : yeux à ~0.28 m ; x1.75 -> ~0.5 m (HauteurYeuxOiseauxVoulue)

    [Tooltip("Position de l'œil (la caméra) par rapport à l'os de la tête, en m, repère de la caméra. " +
             "y plus grand ou z plus négatif = bec plus bas / plus loin dans le champ de vision.")]
    public Vector3 oeilParRapportTete = new Vector3(0f, 0.14f, 0.04f); // œil à l'avant de la tête : la tête ne cache pas la vue
    public string nomOsTete = "Head3212";    // os de la tête dans le rig du toucan
    [Tooltip("Relève le toucan (°) autour de l'œil : plus grand = bec plus haut dans le champ de vision.")]
    public float releverBec = 14f;
    [Tooltip("1 = la tête du toucan reste fixe devant les yeux malgré les animations (bec stable). " +
             "0 = l'animation bouge librement la tête.")]
    [Range(0f, 1f)] public float stabiliserTete = 1f;
    [Tooltip("Stabilisation pendant le coup de bec : plus faible = on voit le bec plonger vers le ver.")]
    [Range(0f, 1f)] public float stabiliserTetePendantBecquee = 0.4f;

    [Header("Animations (noms d'états de l'Animator)")]
    public string etatRepos = "idle";
    public string etatMarche = "walk";
    public string etatVolBattu = "fly";
    public string etatVolPlane = "fly idle";
    public string etatBecquee = "bite";
    public float vitesseMarcheMin = 0.3f;    // m/s : au-delà, on marche
    public float dureeVolBattu = 1.2f;       // s : animation de vol battu après un battement
    public float fondu = 0.15f;              // s : fondu entre deux animations

    [Header("Debug (lecture seule)")]
    [SerializeField] private string etatActuel;

    private XRBirdControllerV2 oiseau;
    private GameManager gm;
    private Animator animator;
    private Transform modele;
    private int dernierScore;
    private float finBecquee;
    private float dernierBattement = -10f;
    private float dureeBecquee = 0.8f;
    private Transform osTete;
    private Vector3 osTetePosVoulue;        // position de l'os de tête dans le repère de la caméra (pose de départ)
    private Quaternion osTeteRotVoulue;     // rotation de l'os de tête dans le repère de la caméra

    void Start()
    {
        oiseau = GetComponent<XRBirdControllerV2>();
        gm = FindAnyObjectByType<GameManager>();
        if (gm != null) dernierScore = gm.getScore();
        if (oiseau != null) oiseau.OnBattement += SurBattement;

        if (prefabToucan == null || tete == null)
        {
            Debug.LogWarning("[Toucan] prefabToucan ou tete non renseigné : pas de corps visible.");
            enabled = false;
            return;
        }

        modele = Instantiate(prefabToucan, tete).transform;
        modele.name = "Toucan (corps visible)";
        modele.localRotation = Quaternion.identity;
        modele.localScale = Vector3.one * echelle;
        modele.localPosition = Vector3.zero;
        PlacerOeil();

        // Le corps ne doit ni bloquer les rayons (vers, viseur), ni projeter d'ombre devant les yeux
        foreach (Collider c in modele.GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (Renderer r in modele.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true; // pas de disparition près de la caméra
        }

        animator = modele.GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (animator.runtimeAnimatorController != null)
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name.ToLower().Contains("bite")) dureeBecquee = clip.length;
        }
    }

    void OnDestroy()
    {
        if (oiseau != null) oiseau.OnBattement -= SurBattement;
    }

    void SurBattement(float force) => dernierBattement = Time.time;

    // Décale le modèle pour que la caméra soit à la place de l'œil du toucan
    void PlacerOeil()
    {
        Transform os = TrouverOs(modele, nomOsTete);
        if (os == null)
        {
            Debug.LogWarning($"[Toucan] os \"{nomOsTete}\" introuvable : placement approximatif.");
            modele.localPosition = new Vector3(0f, -0.55f, -0.6f);
            return;
        }

        Vector3 osLocal = tete.InverseTransformPoint(os.position); // position de l'os de tête vue de la caméra
        modele.localPosition = -osLocal - oeilParRapportTete;

        // Rotation autour de l'œil (la caméra) pour remonter le bec dans le champ de vision
        Quaternion r = Quaternion.Euler(-releverBec, 0f, 0f);
        modele.localPosition = r * modele.localPosition;
        modele.localRotation = r;

        // Pose de la tête à conserver devant les yeux
        osTete = os;
        osTetePosVoulue = tete.InverseTransformPoint(os.position);
        osTeteRotVoulue = Quaternion.Inverse(tete.rotation) * os.rotation;
    }

    // Après l'Animator : on recale tout le corps pour que la tête (et donc le bec) reste
    // à sa place devant les yeux ; les ailes, le corps et le bec gardent leur animation.
    void LateUpdate()
    {
        if (osTete == null) return;
        float k = Time.time < finBecquee ? stabiliserTetePendantBecquee : stabiliserTete;
        if (k <= 0f) return;

        Quaternion rotVoulue = tete.rotation * osTeteRotVoulue;
        Quaternion correction = Quaternion.Slerp(Quaternion.identity, rotVoulue * Quaternion.Inverse(osTete.rotation), k);
        modele.rotation = correction * modele.rotation;

        Vector3 posVoulue = tete.TransformPoint(osTetePosVoulue);
        modele.position += (posVoulue - osTete.position) * k;
    }

    static Transform TrouverOs(Transform racine, string nom)
    {
        foreach (Transform t in racine.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains(nom)) return t;
        return null;
    }

    void Update()
    {
        if (animator == null) return;

        // Ver attrapé : coup de bec
        if (gm != null)
        {
            int score = gm.getScore();
            if (score > dernierScore) finBecquee = Time.time + dureeBecquee;
            dernierScore = score;
        }

        Jouer(EtatVoulu());
    }

    string EtatVoulu()
    {
        if (Time.time < finBecquee) return etatBecquee;
        if (oiseau == null) return etatRepos;

        if (oiseau.SurSol)
        {
            Vector3 v = oiseau.Vitesse;
            return new Vector2(v.x, v.z).magnitude > vitesseMarcheMin ? etatMarche : etatRepos;
        }
        return Time.time - dernierBattement < dureeVolBattu ? etatVolBattu : etatVolPlane;
    }

    void Jouer(string etat)
    {
        if (etat == etatActuel && !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).IsName(etat))
            return;
        if (animator.IsInTransition(0) && etat == etatActuel) return;

        // La becquée repart du début à chaque ver
        if (etat == etatBecquee && etatActuel != etatBecquee)
            animator.CrossFadeInFixedTime(etat, fondu, 0, 0f);
        else
            animator.CrossFadeInFixedTime(etat, fondu);
        etatActuel = etat;
    }
}
