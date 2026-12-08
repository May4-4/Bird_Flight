using UnityEngine;
using UnityEngine.Windows.Speech;

public class VocalRayCasting : MonoBehaviour
{
    private KeywordRecognizer recognizer;

    //TODO ça fonctionne mais il reste à vérifier que ça supprime bien le vers et pas juste son collider (j'ai une petite incertitude)

    public float distance = 5f; // je l'ai mis à 5 on verra si en jouant on le bouge (pour debug mets à 10 comme ça on touche direct le nid sans bouger)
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
    private float distanceConfirmation;

    private Transform croix;               // objet parent du viseur, placé là où vise le regard
    private LineRenderer brancheH, brancheV, point;

    private GameManager GM;

    public float timeRemaining = 0f; //je le mets en public comme ça on peut debug ;)

    private string[] mots = { "Hi" };
    private bool hiDetected = false;

    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");
        PreparerCroix();
        recognizer = new KeywordRecognizer(mots, ConfidenceLevel.Medium);
        recognizer.OnPhraseRecognized += OnPhrase;
        recognizer.Start();
    }

    void Update()
    {
        if (timeRemaining > 0)
        {
            timeRemaining -= Time.deltaTime;
        }
        else
        {
            timeRemaining = 0;
            hiDetected = false; // la fenêtre de 30 s est écoulée
        }

        Vector3 origin = transform.position;
        Vector3 dir = transform.forward;

        // Le rayon est lancé en permanence pour savoir si une cible est à portée,
        // mais il n'agit (ver mangé / oisillon nourri) que si "Hi" a été entendu.
        bool toucheQuelqueChose = Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers);
        bool cibleValide = toucheQuelqueChose &&
            (hit.collider.CompareTag("Worm") || hit.collider.CompareTag("BabyBird"));

        float d = toucheQuelqueChose ? hit.distance : distance;

        if (hiDetected && cibleValide)
        {
            bool reussi;
            if (hit.collider.CompareTag("Worm"))
            {
                Debug.Log("touche un ver");
                WormCollect(hit.collider.gameObject);
                reussi = true;
            }
            else
            {
                Debug.Log("touche un oisillon");
                reussi = BabyBirdGiver(hit.collider);
            }

            if (reussi)
            {
                // La prise est immédiate : on garde la croix verte un instant pour la confirmer
                confirmationRestante = dureeConfirmation;
                distanceConfirmation = d;
            }
        }

        if (confirmationRestante > 0f)
        {
            // Confirmation : croix verte à l'endroit de la prise (la cible a disparu)
            confirmationRestante -= Time.deltaTime;
            PlacerCroix(origin, dir, distanceConfirmation);
            AfficherCroix(true);
            SetCouleur(couleurActif);
        }
        else
        {
            PlacerCroix(origin, dir, d);
            // Croix seulement quand une cible est à portée, sinon simple point.
            AfficherCroix(cibleValide);
            SetCouleur(hiDetected ? couleurActif : (cibleValide ? couleurDansZone : couleurPoint));
        }

        Debug.DrawRay(origin, dir * distance, Color.red); // visible dans la vue Scene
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
    // matériau qui affiche les couleurs de sommet (Sprites/Default).
    void PreparerCroix()
    {
        croix = new GameObject("CroixVocale").transform;
        croix.SetParent(transform, false);

        Shader s = Shader.Find("Sprites/Default");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material mat = new Material(s);

        brancheH = CreerBranche("BrancheH", new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), mat);
        brancheV = CreerBranche("BrancheV", new Vector3(0f, -0.5f, 0f), new Vector3(0f, 0.5f, 0f), mat);
        // Le point : un segment quasi nul avec des bouts arrondis = un petit disque
        point = CreerBranche("Point", new Vector3(-0.0001f, 0f, 0f), new Vector3(0.0001f, 0f, 0f), mat);
        point.numCapVertices = 8;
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

    // Place la croix là où le regard touche (ou au bout de la portée), face à la caméra.
    // Les branches s'allongent avec la distance pour que la croix garde la même taille à l'écran,
    // tout en étant à la bonne profondeur pour les deux yeux en VR.
    void PlacerCroix(Vector3 origin, Vector3 dir, float d)
    {
        d = Mathf.Max(d - 0.02f, 0.1f); // un peu devant la surface touchée pour ne pas passer dedans
        croix.position = origin + dir * d;
        croix.rotation = transform.rotation;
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
        GM.scoreModify(1);
        Destroy(ver);
        hiDetected = false;
    }

    // Renvoie true si l'oisillon a vraiment été nourri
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
}