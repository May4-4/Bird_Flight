using UnityEngine;
using UnityEngine.Windows.Speech;

using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class VocalRayCasting : MonoBehaviour
{
    private KeywordRecognizer recognizer;
    private bool reussi =false;


    public float distance = 15f;
    public LayerMask layers = ~0;          // tous les layers par défaut
    // Code couleur du viseur :
    //   point blanc discret  = rien à portée, on vise juste
    //   croix JAUNE          = ver / oisillon à portée -> "dis Hi" (invitation, comme un survol)
    //   VERT (point ou croix) = "Hi" entendu, micro actif -> la cible visée sera prise
    [Header("Viseur : point (hors zone) / croix (cible à portée)")]
    public Color couleurPoint = new Color(1f, 1f, 1f, 0.5f);       // rien à portée
    public Color couleurDansZone = new Color(1f, 0.85f, 0.1f, 1f);  // cible à portée : dis "Hi"
    public Color couleurActif = new Color(0.2f, 1f, 0.3f, 1f);      // "Hi" entendu : actif
    [Tooltip("Taille apparente de la croix (en mètres, vue à 1 m de distance)")]
    public float tailleCroix = 0.03f;
    [Tooltip("Épaisseur des branches, relative à la taille de la croix")]
    public float epaisseurCroix = 0.12f;
    [Tooltip("Diamètre apparent du point (en mètres, vu à 1 m de distance)")]
    public float taillePoint = 0.006f;

    [Tooltip("Durée pendant laquelle la croix reste verte après une prise réussie (s)")]
    public float dureeConfirmation = 0.5f;
    private float confirmationRestante = 0f;
    private Vector3 positionConfirmation;

    [Header("Confort de visée")]
    [Tooltip("Le regard 'vise' un peu plus bas que le centre de la vue (degrés) : moins besoin de baisser la tête")]
    public float inclinaisonVersLeBas = 15f;
    [Tooltip("Tolérance : une cible compte comme visée si elle est à moins de cet angle du regard (degrés)")]
    public float angleTolerance = 12f;
    [Tooltip("Matériau du viseur (optionnel). Laisser vide : un matériau URP compatible VR est créé")]
    public Material materiauViseur;
    private Transform croix;               // objet parent du viseur, placé là où vise le regard
    private LineRenderer brancheH, brancheV, point;



    private GameManager GM;
    public float timeRemaining = 0f; //je le mets en public comme ça on peut debug ;)

    public float timeRemainingSickness = 0f;
    private string[] mots = { "Hi" };
    private bool hiDetected = false;

    [Header("variables de l'effet maladie")]
    //variables pour l"='effet sikness:
    public Volume volume;
    public float durationPerColor = 2f;   // secondes par couleur
    public float saturation = 40f;        // -100 à 100

    // rose, vert, jaune, orange
    public Color[] colors =
    {
        new Color(1f, 0.4f, 0.7f),
        new Color(0.3f, 1f, 0.3f),
        new Color(1f, 1f, 0.2f),
        new Color(1f, 0.55f, 0.1f)
    };

    private ColorAdjustments ca;
    private DepthOfField dof;

    public int minSickTime= 10;
    public float maxSickTime = 30;

    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");
        PreparerCroix();
        recognizer = new KeywordRecognizer(mots, ConfidenceLevel.Medium);
        recognizer.OnPhraseRecognized += OnPhrase;
        recognizer.Start();

        volume.profile.TryGet(out ca);
        volume.profile.TryGet(out dof);
        DebutMaladie();
        
    }

    void Update()
    {
        if (timeRemaining > 0)
        {
            timeRemaining -= Time.deltaTime;
            colorChange();
        }
        else
        {
            timeRemaining = 0;
            hiDetected = false; // la fenêtre de 30 s est écoulée
        }

        if(timeRemainingSickness>0)
        {timeRemainingSickness -= Time.deltaTime;}
        else
        {
            FinMaladie();
        }

        Vector3 origin = transform.position;
        // Direction du regard, inclinée un peu vers le bas (rotation autour de l'axe "droite" de la tête)
        Vector3 dir = Quaternion.AngleAxis(inclinaisonVersLeBas, transform.right) * transform.forward;

        // On cherche en permanence la cible la plus proche du regard (dans un cône),
        // mais on n'agit (ver mangé / oisillon nourri) que si "Hi" a été entendu.
        Collider cible = ChercherCible(origin, dir);
        bool cibleValide = cible != null;

        if (hiDetected && cibleValide)
        {
            Vector3 centreCible = cible.bounds.center;
            
            if (cible.CompareTag("Worm"))
            {
                Debug.Log("touche un ver");
                WormCollect(cible.gameObject);
                reussi = true;
            }
            else if (cible.CompareTag("SuperWorm"))
            {
                Debug.Log("touche le Super Ver!!!!!!!!!!");
                SuperWormCollect(cible.gameObject);
                reussi = true;
            }
           
            else
            {
                Debug.Log("touche un oisillon");
                reussi = BabyBirdGiver(cible);
            }

            if (reussi)
            {
                // La prise est immédiate : on garde la croix verte un instant, là où était la cible
                confirmationRestante = dureeConfirmation;
                positionConfirmation = centreCible;
            }
            cible = null;
            cibleValide = false;
        }

        if (confirmationRestante > 0f)
        {
            confirmationRestante -= Time.deltaTime;
            PlacerViseur(origin, positionConfirmation);
            AfficherCroix(true);
            SetCouleur(couleurActif);
        }
        else
        {
            if (cibleValide)
            {
                // La croix se colle sur la cible
                PlacerViseur(origin, cible.bounds.center);
            }
            else
            {
                // Le point suit le regard et se pose sur ce qu'il touche
                float d = Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers,
                                          QueryTriggerInteraction.Ignore) ? hit.distance : distance;
                PlacerViseur(origin, origin + dir * d);
            }
            AfficherCroix(cibleValide);
            SetCouleur(hiDetected ? couleurActif : (cibleValide ? couleurDansZone : couleurPoint));
        }

        Debug.DrawRay(origin, dir * distance, Color.red); // visible dans la vue Scene

  
    }

    // Ver ou oisillon à portée le plus proche de la direction du regard, dans un cône d'angleTolerance.
    // On vérifie aussi qu'aucun décor ne le cache.
    Collider ChercherCible(Vector3 origin, Vector3 dir)
    {
        Collider meilleure = null;
        float meilleurAngle = angleTolerance;
        foreach (Collider c in Physics.OverlapSphere(origin, distance, layers, QueryTriggerInteraction.Collide))
        {
            if (!c.CompareTag("Worm") && !c.CompareTag("BabyBird")) continue;
            Vector3 versCible = c.bounds.center - origin;
            float angle = Vector3.Angle(dir, versCible);
            if (angle > meilleurAngle) continue;

            // Visible ? Aucun obstacle solide ne doit se trouver nettement avant la cible
            // (marge de 0,3 m : un ver posé dans le sol ne doit pas être caché par le sol lui-même)
            if (Physics.Raycast(origin, versCible.normalized, out RaycastHit h, versCible.magnitude - 0.3f, layers,
                                QueryTriggerInteraction.Ignore)
                && h.collider != c && !h.collider.transform.IsChildOf(c.transform)
                && !c.transform.IsChildOf(h.collider.transform))
                continue;

            meilleure = c;
            meilleurAngle = angle;
        }
        return meilleure;
    }

    void OnPhrase(PhraseRecognizedEventArgs args)
    {
        Debug.Log($"Commande : {args.text} (confiance : {args.confidence})");
        switch (args.text)
        {
            case "Hi":
                Debug.Log("le on Hi est est détecté");
                hiDetected = true;
                timeRemaining = 30f;
                break;
        }
    }

    void OnDestroy()
    {
        if (croix != null) Destroy(croix.gameObject); // la croix n'est plus enfant de la caméra

        if (recognizer != null)
        {
            recognizer.OnPhraseRecognized -= OnPhrase;
            if (recognizer.IsRunning) recognizer.Stop();
            recognizer.Dispose();
        }
    }

    // Crée la croix : un objet "CroixVocale" avec deux LineRenderer (branche horizontale et verticale).
    // Doc Unity : positionCount à fixer explicitement ; useWorldSpace = false pour que les points
    // soient locaux à l'objet (on déplace/oriente l'objet, la croix suit) ;
    // matériau qui affiche les couleurs de sommet.
    void PreparerCroix()
    {
        // Pas d'enfant de la caméra : la croix est posée dans le monde, sur la cible.
        // (Enfant de la caméra, elle bougerait avec la tête entre Update et le rendu VR.)
        croix = new GameObject("CroixVocale").transform;

        Material mat = materiauViseur != null ? materiauViseur : CreerMateriauURP();

        brancheH = CreerBranche("BrancheH", new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), mat);
        brancheV = CreerBranche("BrancheV", new Vector3(0f, -0.5f, 0f), new Vector3(0f, 0.5f, 0f), mat);
        // Le point : un segment quasi nul avec des bouts arrondis = un petit disque
        point = CreerBranche("Point", new Vector3(-0.0001f, 0f, 0f), new Vector3(0.0001f, 0f, 0f), mat);
        point.numCapVertices = 8;
    }

    // Sprites/Default (exemple de la doc) ne gère pas le rendu VR "Single Pass Instanced" du projet :
    // la croix s'affichait dans un seul œil / au mauvais endroit. On utilise le shader de particules
    // URP (compatible VR, multiplie par la couleur des sommets) réglé en transparent.
    Material CreerMateriauURP()
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null)
        {
            Debug.LogWarning("Shader URP Particles/Unlit introuvable : assigne 'Materiau Viseur' dans l'Inspector");
            return new Material(Shader.Find("Sprites/Default"));
        }
        Material m = new Material(s);
        m.SetFloat("_Surface", 1f);   // Transparent
        m.SetFloat("_Blend", 0f);     // Alpha
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetColor("_BaseColor", Color.white);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    LineRenderer CreerBranche(string nom, Vector3 a, Vector3 b, Material mat)
    {
        GameObject go = new GameObject(nom);
        go.transform.SetParent(croix, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.positionCount = 2;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
        lr.alignment = LineAlignment.TransformZ; // la croix reste à plat face à la caméra
        lr.widthMultiplier = epaisseurCroix;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = mat;
        return lr;
    }

    // Place le viseur sur le point "cible" (centre de la cible, ou point touché par le regard),
    // tourné face à la tête. Les branches s'allongent avec la distance pour que la croix garde
    // la même taille à l'écran, tout en étant à la bonne profondeur pour les deux yeux en VR.
    void PlacerViseur(Vector3 origin, Vector3 cible)
    {
        Vector3 versCible = cible - origin;
        float d = Mathf.Max(versCible.magnitude - 0.05f, 0.3f); // un peu devant la cible pour ne pas passer dedans
        Vector3 dir = versCible.normalized;
        croix.position = origin + dir * d;
        croix.rotation = Quaternion.LookRotation(dir, transform.up);
        float demi = 0.5f * tailleCroix * d;
        brancheH.SetPosition(0, new Vector3(-demi, 0f, 0f));
        brancheH.SetPosition(1, new Vector3(demi, 0f, 0f));
        brancheV.SetPosition(0, new Vector3(0f, -demi, 0f));
        brancheV.SetPosition(1, new Vector3(0f, demi, 0f));
        float largeur = epaisseurCroix * tailleCroix * d;
        brancheH.widthMultiplier = largeur;
        brancheV.widthMultiplier = largeur;
        point.widthMultiplier = taillePoint * d;
    }

    void AfficherCroix(bool croixVisible)
    {
        brancheH.enabled = croixVisible;
        brancheV.enabled = croixVisible;
        point.enabled = !croixVisible;
    }

    void SetCouleur(Color c)
    {
        brancheH.startColor = brancheH.endColor = c;
        brancheV.startColor = brancheV.endColor = c;
        point.startColor = point.endColor = c;
    }

    private void WormCollect(GameObject ver)
    {
        if (ver.GetComponent<wormPropriety>().isSick == true)
        {Debug.Log($"le ver est malade!!");
        timeRemainingSickness = Random.Range(minSickTime, maxSickTime);
        DebutMaladie();
       }
        else{GM.scoreModify(1);}
        
        Destroy(ver);
        hiDetected = false;
    }

private void SuperWormCollect(GameObject ver)
    {
        
        GM.scoreModify(3);
        Destroy(ver);
        hiDetected = false;
        

    }

    private bool BabyBirdGiver(Collider other)
    {
        bool nourri = false;
        if (GM.getScore() > 0)
        {
            AnimateBabyBirds bebe = other.GetComponent<AnimateBabyBirds>();
            if (bebe != null && bebe.wantFood)
            {
                GM.feedBabyBirds(1);
                bebe.wantFood = false;
                nourri = true;
            }
        }
        hiDetected = false;
        return nourri;
    }

    void DebutMaladie()
{
    timeRemainingSickness = Random.Range(minSickTime, maxSickTime);
    if (ca != null)
    {
        ca.colorFilter.overrideState = true;
        ca.saturation.overrideState = true;
    }
    if (dof != null)
    {
        dof.mode.value = DepthOfFieldMode.Bokeh;
        dof.focusDistance.value = 0f;
        dof.mode.overrideState = true;
        dof.focusDistance.overrideState = true;
    }
}

void FinMaladie()
{
    timeRemainingSickness = 0f;
    if (ca != null)
    {
        ca.colorFilter.value = Color.white;
        ca.saturation.value = 0f;
        ca.colorFilter.overrideState = false;
        ca.saturation.overrideState = false;
    }
    if (dof != null)
    {
        dof.mode.overrideState = false;
        dof.focusDistance.overrideState = false;
    }
}

     void colorChange()
    {
        if (ca == null) return;

        float t = Time.time / durationPerColor;
        int i = Mathf.FloorToInt(t) % colors.Length;
        int j = (i + 1) % colors.Length;
        float f = Mathf.SmoothStep(0f, 1f, t - Mathf.Floor(t));

        ca.colorFilter.value = Color.Lerp(colors[i], colors[j], f);
        ca.saturation.value = saturation;
    }
}