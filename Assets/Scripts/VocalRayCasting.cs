using UnityEngine;
using UnityEngine.Windows.Speech;

public class VocalRayCasting : MonoBehaviour
{
    private KeywordRecognizer recognizer;

    //TODO ça fonctionne mais il reste à vérifier que ça supprime bien le vers et pas juste son collider (j'ai une petite incertitude) 

     public float distance = 5f; // je l'ai mis à 5 on verra si en jouant on le bouge (pour debug mets à 10 comme ça on touche direct le nid sans bouger)
    public LayerMask layers = ~0;          // tous les layers par dÃ©faut
    public LineRenderer line;              // pour voir le rayon dans le casque
    private GameManager GM;


    public float timeRemaining = 0f; //je le mets en public comme ça on peut debug ;)

    private string[] mots = { "Hi" };
    private bool hiDetected = false;

    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");
        recognizer = new KeywordRecognizer(mots, ConfidenceLevel.Medium);
        recognizer.OnPhraseRecognized += OnPhrase;
        recognizer.Start();
    }

    void Update()
        {   if (timeRemaining > 0)
        {
            timeRemaining -= Time.deltaTime; }
        else
        {
            timeRemaining = 0;
        }
            if (hiDetected){
            Vector3 origin = transform.position;
            Vector3 dir = transform.forward;

            if (Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers))
            {
                if (hit.collider.CompareTag("Worm"))
                {
                    // Ce qui se passe quand le rayon touche le ver
                    
                    WormCollect(hit.collider.gameObject);
                    Debug.Log($"touche un ver");
                }
                if (hit.collider.CompareTag("BabyBird"))
                {
                    // Ce qui se passe quand le rayon touche le oisillon
                    Debug.Log($"touche un oisillon");
                    BabyBirdGiver(hit.collider);
                    
                }
                DrawLine(origin, hit.point);
            }
            else
            {
                DrawLine(origin, origin + dir * distance);
            }

            Debug.DrawRay(origin, dir * distance, Color.red); // visible dans la vue Scene
                
                
                
              

        }}
        

    void OnPhrase(PhraseRecognizedEventArgs args)
    {
        Debug.Log($"Commande : {args.text} (confiance : {args.confidence})");
        switch (args.text)
        {
            
            case "Hi": Debug.Log("le on Hi est est détecté");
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
    


        void DrawLine(Vector3 a, Vector3 b)
    {
        if (line == null) return;
        line.SetPosition(0, a);
        line.SetPosition(1, b);
    }

    private void WormCollect(GameObject ver)   
    {
            GM.scoreModify(1);
            Destroy(ver);
            hiDetected = false;
        }
    

    private void BabyBirdGiver(Collider other)
    
    {   if (GM.getScore()>0){

            
            if (other.GetComponent<AnimateBabyBirds>().wantFood){
            GM.feedBabyBirds(1);
            other.GetComponent<AnimateBabyBirds>().wantFood = false;
            }
            
        
       
    }
    hiDetected = false;
    }
}
