using UnityEngine;
using UnityEngine.Windows.Speech;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class VocalRayCasting : MonoBehaviour
{
    private KeywordRecognizer recognizer;

    public float distance = 15f;
    public LayerMask layers = ~0;          // tous les layers par défaut
    private LayerMask layerMask;           // seulement le layer "Grabbable" (vers, oisillons)

    [Header("Viseur RawImage (World Space VR)")]
    [Tooltip("RawImage placé sur un Canvas en World Space devant la caméra")]
    public RawImage viseurRawImage;
    public Texture2D cursorImage;
    [Tooltip("Distance du viseur devant l'origine du regard")]
    public float distanceViseur = 2f;



    private GameManager GM;
    public float timeRemaining = 0f; // public pour debug

    public float timeRemainingSickness = 0f;
    private bool estMalade = false;
    private string[] mots = { "Hi" };
    private bool hiDetected = false;

    [Header("variables de l'effet maladie")]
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

    public int minSickTime = 10;
    public float maxSickTime = 30;

    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");

        layerMask = LayerMask.GetMask("Grabbable");

        if (viseurRawImage != null)
        {
            viseurRawImage.gameObject.SetActive(false);
            if (cursorImage != null)
            {
                viseurRawImage.texture = cursorImage;
            }
        }
        else
        {
            Debug.LogWarning("viseurRawImage non assigné dans l'Inspector");
        }

        recognizer = new KeywordRecognizer(mots, ConfidenceLevel.Medium);
        recognizer.OnPhraseRecognized += OnPhrase;
        recognizer.Start();

        if (volume != null && volume.profile != null)
        {
            volume.profile.TryGet(out ca);
            volume.profile.TryGet(out dof);
        }

        DebutMaladie();
    }

    void Update()
    {
        Vector3 origin = transform.position;
        // Direction du regard, inclinée un peu vers le bas (rotation autour de l'axe "droite" de la tête)
        Vector3 dir =  transform.forward;

        if (timeRemaining > 0)
        {
            timeRemaining -= Time.deltaTime;
            if (viseurRawImage != null)
            {
                viseurRawImage.gameObject.SetActive(true);
                viseurRawImage.transform.position = origin + dir * distanceViseur;
                viseurRawImage.transform.rotation = Quaternion.LookRotation(viseurRawImage.transform.position - origin);
            }
        }
        else
        {
            timeRemaining = 0;
            hiDetected = false;
            if (viseurRawImage != null)
            {
                viseurRawImage.gameObject.SetActive(false);
            }
        }

        if (timeRemainingSickness > 0)
        {
            timeRemainingSickness -= Time.deltaTime;
            colorChange();
        }
        else if (estMalade)
        {
            FinMaladie();
        }

        
       
        if (hiDetected && Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers))

        {   Collider cible = hit.collider;
            

            if (cible.CompareTag("Worm"))
            {
                Debug.Log("touche un ver");
                WormCollect(cible.gameObject);
                
            }
            else if (cible.CompareTag("SuperWorm"))
            {
                Debug.Log("touche le Super Ver!!!!!!!!!!");
                SuperWormCollect(cible.gameObject);
                
            }
            else
            {
                Debug.Log("touche un oisillon");
                Debug.Log($"touche un oisillon :"+ cible.gameObject.name);
                BabyBirdGiver(cible);
            }

            cible = null;
            
        }

        Debug.DrawRay(origin, dir * distance, Color.red);
    }

    // Collider ChercherCible(Vector3 origin, Vector3 dir)
    // {
    //     Collider meilleure = null;
        

    //     foreach (Collider c in Physics.OverlapSphere(origin, distance, layerMask, QueryTriggerInteraction.Collide))
    //     {
    //         Vector3 versCible = c.bounds.center - origin;
    //         float angle = Vector3.Angle(dir, versCible);
            
    //         if (Physics.Raycast(origin, versCible.normalized, out RaycastHit h, versCible.magnitude - 0.3f, layers,
    //                             QueryTriggerInteraction.Ignore)
    //             && h.collider != c && !h.collider.transform.IsChildOf(c.transform)
    //             && !c.transform.IsChildOf(h.collider.transform))
    //             continue;

    //         meilleure = c;
           
    //     }

    //     return meilleure;
    // }

    void OnPhrase(PhraseRecognizedEventArgs args)
    {
        Debug.Log($"Commande : {args.text} (confiance : {args.confidence})");
        switch (args.text)
        {
            case "Hi":
                Debug.Log("le on Hi est est détecté");
                hiDetected = true;
                timeRemaining = 30f;
                updateCursor(cursorImage);
                break;
        }
    }

    void updateCursor(Texture2D newCursor)
    {
        if (viseurRawImage == null || newCursor == null) return;
        viseurRawImage.texture = newCursor;
        viseurRawImage.gameObject.SetActive(true);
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

    // scripts de collecte

    private void WormCollect(GameObject ver)
    {
        if (ver.GetComponent<wormPropriety>().isSick == true)
        {
            Debug.Log($"le ver est malade!!");
            GM.SickWormCollect();
            timeRemainingSickness = Random.Range(minSickTime, maxSickTime);
            DebutMaladie();
            
        }
        else
        {
            GM.scoreModify(1);
        }

        Destroy(ver);
        hiDetected = false;
    }

    private void SuperWormCollect(GameObject ver)
    {
        GM.scoreModify(3);
        if (ver.transform.parent == null)
        {
            Debug.Log($"{ver.name} has no parent.");
            Destroy(ver);
        }
        else
        {
            Debug.Log($"{ver.name} has a parent: {ver.transform.parent.name}");
            Destroy(ver.transform.parent);
        }
        
        hiDetected = false;
    }

    private void BabyBirdGiver(Collider other)
    {
       
        if (GM.getScore() > 0)
        {   Debug.Log($"nourir :"+ other.gameObject.name);
            AnimateBabyBirds bebe = other.GetComponent<AnimateBabyBirds>();
            if (bebe != null && bebe.wantFood)
            {
                GM.feedBabyBirds(1);
                bebe.wantFood = false;
                
            }
        }
        hiDetected = false;
       
    }

    void DebutMaladie()
    {
        estMalade = true;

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
        colorChange();
    }

    void FinMaladie()
    {
        estMalade = false;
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