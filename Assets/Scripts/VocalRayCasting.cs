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
    private LayerMask layerMask;           // NOUVEAU : seulement le layer "Grabbable" (vers, oisillons)

    // NOUVEAU : les 3 viseurs, comme dans le TD (à glisser dans l'Inspector)
    public Texture2D cursorOff;            // rien à attraper
    public Texture2D cursorGrabbable;      // ver / oisillon visé
    public Texture2D cursorGrabbed;        // prise réussie
    public float tailleViseur = 0.04f;     // NOUVEAU : taille du viseur (vu à 1 m)

    [Tooltip("Durée pendant laquelle le viseur grabbed reste affiché après une prise (s)")]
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
    private Transform viseur;              // NOUVEAU : carré qui affiche la texture du viseur
    private Material matViseur;            // NOUVEAU : son matériau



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
        layerMask = LayerMask.GetMask("Grabbable");   // NOUVEAU : comme dans le TD
        PreparerViseur();                             // NOUVEAU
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
                // La prise est immédiate : on garde le viseur "grabbed" un instant, là où était la cible
                confirmationRestante = dureeConfirmation;
                positionConfirmation = centreCible;
            }
            cible = null;
            cibleValide = false;
        }

        // NOUVEAU : choix du viseur, comme le if/else du TD
        if (confirmationRestante > 0f)
        {
            confirmationRestante -= Time.deltaTime;
            PlacerViseur(origin, positionConfirmation);
            updateCursor(cursorGrabbed);
        }
        else if (cibleValide)
        {
            PlacerViseur(origin, cible.bounds.center);
            updateCursor(cursorGrabbable);
        }
        else
        {
            float d = Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers,
                                      QueryTriggerInteraction.Ignore) ? hit.distance : distance;
            PlacerViseur(origin, origin + dir * d);
            updateCursor(cursorOff);
        }

        Debug.DrawRay(origin, dir * distance, Color.red); // visible dans la vue Scene

  
    }

    // Ver ou oisillon à portée le plus proche de la direction du regard, dans un cône d'angleTolerance.
    // On vérifie aussi qu'aucun décor ne le cache.
    Collider ChercherCible(Vector3 origin, Vector3 dir)
    {
        Collider meilleure = null;
        float meilleurAngle = angleTolerance;
        // MODIFIÉ : layerMask au lieu des tags -> seuls les objets "Grabbable" sont trouvés
        foreach (Collider c in Physics.OverlapSphere(origin, distance, layerMask, QueryTriggerInteraction.Collide))
        {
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
        if (viseur != null) Destroy(viseur.gameObject);

        if (recognizer != null)
        {
            recognizer.OnPhraseRecognized -= OnPhrase;
            if (recognizer.IsRunning) recognizer.Stop();
            recognizer.Dispose();
        }
    }

    // NOUVEAU : crée le viseur = un carré (quad) posé dans le monde.
    // (En VR, le curseur souris du TD ne se voit pas dans le casque.)
    void PreparerViseur()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(go.GetComponent<Collider>());      // pas de collider : il ne doit pas bloquer les rayons
        viseur = go.transform;
        matViseur = materiauViseur != null ? materiauViseur : CreerMateriauURP();
        go.GetComponent<MeshRenderer>().material = matViseur;
    }

    // NOUVEAU : même rôle que updateCursor du TD : change l'image du viseur
    void updateCursor(Texture2D newCursor)
    {
        matViseur.SetTexture("_BaseMap", newCursor);
    }

    // Sprites/Default (exemple de la doc) ne gère pas le rendu VR "Single Pass Instanced" du projet :
    // le viseur s'affichait dans un seul œil / au mauvais endroit. On utilise le shader de particules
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

    // Place le viseur sur la cible (ou sur ce que touche le regard), tourné vers la tête.
    void PlacerViseur(Vector3 origin, Vector3 cible)
    {
        Vector3 versCible = cible - origin;
        float d = Mathf.Max(versCible.magnitude - 0.05f, 0.3f); // un peu devant la cible
        Vector3 dir = versCible.normalized;
        viseur.position = origin + dir * d;
        viseur.rotation = Quaternion.LookRotation(dir, transform.up);   // face à la tête
        viseur.localScale = Vector3.one * (tailleViseur * d);           // MODIFIÉ : même taille à l'écran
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