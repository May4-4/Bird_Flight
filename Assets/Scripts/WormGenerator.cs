using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

public class WormGenerator : MonoBehaviour
{
    public GameObject worm;

    public float sickChance; //proba en
    private Bounds groundBounds;
    private Bounds wormBounds;
    public int maxWorm = 10;
    private float wormOffsetX, wormOffsetZ;

    [Header("Zone autour du nid (optionnel)")]
    [Tooltip("Si renseigné (ex. l'arbre du nid), les vers apparaissent dans un anneau autour de ce point "
           + "au lieu de tout le sol. Laisser vide = ancien comportement (tout le Ground).")]
    public Transform centre;
    public float rayonMin = 15f;   // m : pas collé au tronc
    public float rayonMax = 35f;   // m : aller-retour court (cf. Tools/SimVol)

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

        groundBounds = GameObject.Find("Ground").GetComponent<Renderer>().bounds;
        wormBounds = worm.GetComponent<Renderer>().bounds;
        wormOffsetX = wormBounds.size.x / 2f;
        wormOffsetZ = wormBounds.size.z / 2f;
        for (int i = 0;i < maxWorm; i++)
        {
            createWorm();
        }
        Debug.Log("[Génération] " + maxWorm + " vers"
            + (centre != null ? " entre " + rayonMin + " et " + rayonMax + " m de " + centre.name : ""));
    }

    // Update is called once per frame
    void Update()
    {

    }

    void createWorm()
    {
        Vector3 position;
        if (centre != null)
        {
            // tirage uniforme en surface dans l'anneau [rayonMin, rayonMax]
            float angle = Random.Range(0f, 2f * Mathf.PI);
            float r = Mathf.Sqrt(Random.Range(rayonMin * rayonMin, rayonMax * rayonMax));
            position = new Vector3(centre.position.x + r * Mathf.Cos(angle), 0.5f, centre.position.z + r * Mathf.Sin(angle));
        }
        else
        {
            position = new Vector3(Random.Range(groundBounds.min.x+wormOffsetX, groundBounds.max.x-wormOffsetX), 0.5f, Random.Range(groundBounds.min.z+wormOffsetZ, groundBounds.max.z-wormOffsetZ));
        }
        Instantiate(worm, position, transform.rotation);

    }


}
