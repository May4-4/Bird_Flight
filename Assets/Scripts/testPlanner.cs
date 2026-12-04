using System.Collections;
using UnityEngine;


public class test_planner : MonoBehaviour
{
    [Header("Références XR")]
    public Transform teteControl;
    public Transform aileGaucheControl;   // Left Controller
    public Transform aileDroiteControl;  // Right Controller

    [Header("Références vistesse")]

    public float angleForwardOk= 50f;
    public float angleBackOk = 100f;
    public float angleMaxForward= 0f;
    public float angleMaxBack= 180f;

    public float vitesseMax;
    public float vitesseMin;
    public float vitesseNormale;


    [Header("Références chute")]  //un prenant 0 ves le haut et en tournant dans le sens inverse des aiguilles d'une montre
    public float angleNormal= 30f;
    public float angleMax= 230f;
    public float angleMin =200f ;

    public float chuteMax = 60f;
    public float chuteMin = 10f;

    public float chuteNormale = 30f;



    [Header("Résultats")] //on mets ça pour lire comme ça on debeug facimement
    public float angleAvantGauche;
    public float angleAvantDroite;

    public float angleChuteGauche;
    public float angleChuteDroite;
    public float vitesseChute;
    public float vitesseAvant;

    void Update()
    {


        angleAvantGauche = CalculerAngleAvantGauche();
        angleAvantDroite = CalculerAngleAvantDroite();
        vitesseAvant = CalculerVitesseAvant(angleAvantGauche,angleAvantDroite);

        angleChuteGauche = CalculerAngleChuteGauche();
        angleChuteDroite = CalculerAngleChuteDroite();
        vitesseChute = CalculerVitesseChute(angleChuteGauche,angleChuteDroite);
    }

    // ---------- VITESSE AVANT ----------

    // Angle entre le "forward" de la tête et la position de la manette, vue de dessus.
    // 0° = manette devant la ligne du casque, 180° = derrière.
    float CalculerAngleAvantGauche()
    {
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, Vector3.up).normalized;
        Vector3 bras = Vector3.ProjectOnPlane(aileGaucheControl.position - teteControl.position, Vector3.up);

        if (forwardPlat.sqrMagnitude < 0.0001f || bras.sqrMagnitude < 0.0001f)
            return angleAvantGauche; // valeur pas interprétable: on garde la dernière valeur

        return Vector3.Angle(forwardPlat, bras.normalized);
    }
    float CalculerAngleAvantDroite()
    {
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, Vector3.up).normalized;
        Vector3 bras = Vector3.ProjectOnPlane(aileDroiteControl.position - teteControl.position, Vector3.up);

        if (forwardPlat.sqrMagnitude < 0.0001f || bras.sqrMagnitude < 0.0001f)
            return angleAvantDroite; // valeur pas interprétable: on garde la dernière valeur

        return Vector3.Angle(forwardPlat, bras.normalized);
    }


    float CalculerVitesseAvant(float angleGauche, float angleDroit)
    {
        if (angleGauche <= angleForwardOk || angleDroit <= angleForwardOk)
        {
            // devant -> zone OK : de vitesseMin à vitesseBase
            float t = Mathf.InverseLerp(angleMaxForward, angleForwardOk, angleGauche);
            return Mathf.Lerp(vitesseMin, vitesseNormale, t);
        }
        else if (angleDroit <= angleBackOk &&  angleGauche <= angleBackOk)
        {

            return vitesseNormale;
        }

        float t2 = Mathf.InverseLerp(angleBackOk, angleMaxBack, Mathf.Min(angleGauche, angleDroit));
        return Mathf.Lerp(vitesseNormale, vitesseMax, t2);
    }

    // ---------- CHUTE ----------

    // Angle signé entre le up du monde (0°) et l'axe du trackpad,
    // mesuré dans le plan latéral (celui où l'aile bat, perpendiculaire au forward du corps).
    float CalculerAngleChuteGauche()
    {
        Vector3 axeTrackpad = aileGaucheControl.up;
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, Vector3.up).normalized;



        return  Vector3.SignedAngle(Vector3.up, axeTrackpad, forwardPlat);
    }

      float CalculerAngleChuteDroite()
    {
        Vector3 axeTrackpad = aileDroiteControl.up;
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, Vector3.up).normalized;

        return  -Vector3.SignedAngle(Vector3.up, axeTrackpad, forwardPlat);
    }

    
    float CalculerVitesseChute(float angleGauche, float  angleDroit)
    {

        // On ne compare jamais les angles bruts : on mesure l'ECART SIGNE entre chaque angle
        //    et angleNormal, par le chemin le plus court (résultat entre -180 et +180).
        //    Mathf.DeltaAngle gère tout seul le passage 360 -> 0 et les valeurs négatives
        //    ou supérieures à 360 que l'utilisateur pourrait entrer (ex : -30, 330 et 690 sont le même angle).
        float ecartGauche = Mathf.DeltaAngle(angleNormal, angleGauche);
        float ecartDroit  = Mathf.DeltaAngle(angleNormal, angleDroit);
        // Même chose pour les deux bornes : de quel côté du Normal se trouvent Max et Min,
        //    et à quelle distance. Ces écarts servent de "bout de l'échelle".
        float ecartMax = Mathf.DeltaAngle(angleNormal, angleMax);   //   (chute lente)
        float ecartMin = Mathf.DeltaAngle(angleNormal, angleMin);   // (chute rapide)

        // Pour chaque aile on calcule "à quel point" elle est dans le lent ou dans le rapide :
        //    0 = sur le Normal, 1 = sur la borne (Max ou Min) ou au-delà.
        //    Une aile ne peut être que d'un seul côté : l'autre valeur reste à 0.
        float tLentGauche = 0f;
        float tLentDroit = 0f;
        float tRapideGauche = 0f;
        float tRapideDroit = 0f;

        // Produit de deux écarts > 0  <=>  ils sont du même côté du Normal.
        if (ecartGauche * ecartMax > 0f)
        {
            tLentGauche = Mathf.InverseLerp(0f, ecartMax, ecartGauche);   // InverseLerp borne le résultat entre 0 et 1
        }
        else if (ecartGauche * ecartMin > 0f)
        {
            tRapideGauche = Mathf.InverseLerp(0f, ecartMin, ecartGauche);
        }

        if (ecartDroit * ecartMax > 0f)
        {
            tLentDroit = Mathf.InverseLerp(0f, ecartMax, ecartDroit);
        }
        else if (ecartDroit * ecartMin > 0f)
        {
            tRapideDroit = Mathf.InverseLerp(0f, ecartMin, ecartDroit);
        }

        if (tRapideGauche > 0f && tRapideDroit > 0f)
                { //  - deux rapides        -> on garde le pire, donc celle qui est le plus loin vers Min

                    float t = Mathf.Min(tRapideGauche, tRapideDroit);
                     return Mathf.Lerp(chuteNormale, chuteMin, t);}

        else if (tRapideGauche > 0f || tRapideDroit > 0f)
        {
            // Au moins une aile est dans le rapide :
            //  - un rapide + un lent -> on ne garde que le plus lent

            float t = Mathf.Min(tRapideGauche, tRapideDroit);
            return Mathf.Lerp(chuteNormale, chuteMax, t);
        }
        else
        {
            // Aucune aile dans le rapide : moyenne des deux (une aile pile sur le Normal compte pour 0).
            float t = (tLentGauche + tLentDroit) / 2f;
            return Mathf.Lerp(chuteNormale, chuteMin, t);
        }
    }

}