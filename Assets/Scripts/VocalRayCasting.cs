using UnityEngine;
using UnityEngine.Windows.Speech;

public class VocalRayCasting : MonoBehaviour
{
    private KeywordRecognizer recognizer;



    public float distance = 15f;
    public LayerMask layers = ~0;          // tous les layers par défaut
    public LineRenderer line;              // pour voir le rayon dans le casque (créé automatiquement si vide)

    [Header("Indicateur de zone (LineRenderer)")]
    public Color couleurHorsZone = new Color(1f, 1f, 1f, 0.15f);   // rien à portée : rayon discret
    public Color couleurDansZone = new Color(0.2f, 1f, 0.3f, 0.9f); // ver / oisillon à portée : dites "Hi"
    public Color couleurActif = new Color(1f, 0.85f, 0.1f, 1f);     // "Hi" entendu : rayon actif
    public float largeurRayon = 0.01f;
    public bool afficherHorsZone = true;  // false = le rayon n'apparaît que quand une cible est à portée

    public int minSickTime;
    public float maxSickTime;

    private GameManager GM;

    public float timeRemaining = 0f; //je le mets en public comme ça on peut debug ;)

    public float timeRemainingSickness = 0f;
    public bool playerSick = false;
    private string[] mots = { "Hi" };
    private bool hiDetected = false;

    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");
        PreparerLigne();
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

        if(timeRemainingSickness>0)
        {timeRemainingSickness -= Time.deltaTime;}
        else
        {
            timeRemaining = 0;
            playerSick = false;
        }

        Vector3 origin = transform.position;
        Vector3 dir = transform.forward;

        // Le rayon est lancé en permanence pour savoir si une cible est à portée,
        // mais il n'agit (ver mangé / oisillon nourri) que si "Hi" a été entendu.
        bool toucheQuelqueChose = Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers);
        bool cibleValide = toucheQuelqueChose &&
            (hit.collider.CompareTag("Worm") || hit.collider.CompareTag("BabyBird"));

        Vector3 fin = toucheQuelqueChose ? hit.point : origin + dir * distance;
        DrawLine(origin, fin);

        if (hiDetected) SetCouleur(couleurActif);
        else if (cibleValide) SetCouleur(couleurDansZone);
        else SetCouleur(couleurHorsZone);

        if (line != null) line.enabled = hiDetected || cibleValide || afficherHorsZone;

        if (hiDetected && cibleValide)
        {
            if (hit.collider.CompareTag("Worm"))
            {
                Debug.Log("touche un ver");
                WormCollect(hit.collider.gameObject);
            }
            else if (hit.collider.CompareTag("SuperWorm"))
            {
                Debug.Log("touche le Super Ver!!!!!!!!!!");
                SuperWormCollect(hit.collider.gameObject);
            }
            else
            {
                Debug.Log("touche un oisillon");
                BabyBirdGiver(hit.collider);
            }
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

    // Crée / configure le LineRenderer (doc Unity : positionCount à fixer explicitement,
    // useWorldSpace pour passer des positions monde, et un matériau qui affiche les couleurs de sommet).
    void PreparerLigne()
    {
        if (line == null)
        {
            GameObject go = new GameObject("RayonVocal");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
        }

        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = largeurRayon;
        line.endWidth = largeurRayon * 0.5f;
        line.numCapVertices = 4;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;

        if (line.sharedMaterial == null)
        {
            // Sprites/Default : transparent, respecte les couleurs de sommet (exemple de la doc Unity)
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            line.material = new Material(s);
        }
    }

    void SetCouleur(Color c)
    {
        if (line == null) return;
        line.startColor = c;
        Color finTransparente = c;
        finTransparente.a *= 0.4f;
        line.endColor = finTransparente;
    }

    void DrawLine(Vector3 a, Vector3 b)
    {
        if (line == null) return;
        // légèrement sous l'œil pour que le rayon soit visible dans le casque
        line.SetPosition(0, a + Vector3.down * 0.05f);
        line.SetPosition(1, b);
    }

    private void WormCollect(GameObject ver)
    {
        if (ver.GetComponent<wormPropriety>().isSick == true)
        {Debug.Log($"le ver est malade!!");
        timeRemainingSickness = Random.Range(minSickTime, maxSickTime);
     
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

    private void BabyBirdGiver(Collider other)
    {
        if (GM.getScore() > 0)
        {
            AnimateBabyBirds bebe = other.GetComponent<AnimateBabyBirds>();
            if (bebe != null && bebe.wantFood)
            {
                GM.feedBabyBirds(1);
                bebe.wantFood = false;
            }
        }
        hiDetected = false;
    }
}