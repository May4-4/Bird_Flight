using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

public class WormGenerator : MonoBehaviour
{
    public GameObject worm;

    public float sickChance; //proba de chance qu'un ver soit malade
    private Bounds groundBounds;
    private Bounds wormBounds;
    public int maxWorm = 10;
    private float wormOffsetX, wormOffsetZ;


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
        Debug.Log("[Génération] " + maxWorm + " vers");
    }

    // Update is called once per frame
    void Update()
    {

    }

    void createWorm()
    {
        float rand = Random.Range(0f, 100f);
        // variable locale : "worm" doit rester le prefab, sinon chaque ver copie le précédent (et sa maladie)
        GameObject nouveauVer = Instantiate(worm, new Vector3(Random.Range(groundBounds.min.x+wormOffsetX, groundBounds.max.x-wormOffsetX), 0.5f, Random.Range(groundBounds.min.z+wormOffsetZ, groundBounds.max.z-wormOffsetZ)), transform.rotation);

        if (rand < sickChance)
        {  nouveauVer.GetComponent<wormPropriety>().isSick = true;
        }


    }


}