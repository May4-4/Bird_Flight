using Unity.VisualScripting;
using UnityEngine;

public class RayCasting : MonoBehaviour
{
    public float distance = 5f; //il était à 10 je l'ai mis à 5 on verra si en jouant on le bouge
    public LayerMask layers = ~0;          // tous les layers par dÃ©faut
    public LineRenderer line;              // pour voir le rayon dans le casque
    private GameManager GM;

    public float timeRemainingSickness = 0f;
    public bool playerSick = false;

    
    void Start()
    {
        GM = FindAnyObjectByType<GameManager>();
        if (GM == null) Debug.LogError("GameManager absent de la scène");
    }
    void Update()
    {
        Vector3 origin = transform.position;
        Vector3 dir = transform.forward;

        if (Physics.Raycast(origin, dir, out RaycastHit hit, distance, layers))
        {
            if (hit.collider.CompareTag("Worm"))
            {
                // Ce qui se passe quand le rayon touche le ver
                
                WormCollect(hit.collider);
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
    }

    void DrawLine(Vector3 a, Vector3 b)
    {
        if (line == null) return;
        line.SetPosition(0, a);
        line.SetPosition(1, b);
    }

    private void WormCollect(Collider ver)   
    {      if (ver.GetComponent<wormPropriety>().isSick)
        {
            playerSick = true;
        }
            else{GM.scoreModify(1);}
            
            Destroy(ver);
        }
    

    private void BabyBirdGiver(Collider other)
    
    {   if (GM.getScore()>0){

            
            if (other.GetComponent<AnimateBabyBirds>().wantFood){
            GM.feedBabyBirds(1);
            other.GetComponent<AnimateBabyBirds>().wantFood = false;
            }
            
        
       
    }
    }
}