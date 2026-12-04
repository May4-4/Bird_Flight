using System.Security.Cryptography;
using Unity.VisualScripting;
using UnityEngine;

public class testPlannerAtomique : MonoBehaviour
{
    [Header("Références XR")]
    public Transform teteControl;         // Main Camera
    public Transform aileGaucheControl;   // Left Controller
    public Transform aileDroiteControl;   // Right Controller

    [Header("Résultats")] // pour lire et débugger facilement
    public float angleAvantGauche;
    public float angleAvantDroite;

    [Header("Réglages")]
    public float reculCorps = 0.25f;

    void Update()
    {
        angleAvantGauche = CalculerAngleAvantGauche();
        angleAvantDroite = CalculerAngleAvantDroite();

        Debug.Log($"Dist tête gauche :{Vector3.Distance(teteControl.position, aileGaucheControl.position):F2}" +
        $"Haut du parent:{(teteControl.parent ? teteControl.up : Vector3.up)}");

        Debug.DrawRay(teteControl.position, teteControl.forward, Color.blue);
        Debug.DrawLine(teteControl.position, aileGaucheControl.position, Color.green);
    }

    // ---------- VITESSE AVANT ----------

    // Angle entre le "forward" de la tête et la position de la manette, vue de dessus.
    // 0° = devant, 90° = sur le côté, 180° = derrière.
    float CalculerAngleAvantGauche()
    {
        Vector3 haut = teteControl.parent != null ? teteControl.parent.up : Vector3.up; // haut du rig, pas du monde
        
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, haut);
        Vector3 centreCorps = teteControl.position - forwardPlat * reculCorps;
        Vector3 bras = Vector3.ProjectOnPlane(aileGaucheControl.position - centreCorps, haut);

        if (forwardPlat.sqrMagnitude < 0.0001f || bras.sqrMagnitude < 0.0025f) // regard vertical ou main < 5 cm de l'axe
            return angleAvantGauche; // valeur pas interprétable : on garde la dernière

        

        return Vector3.Angle(forwardPlat, bras);
    }

    float CalculerAngleAvantDroite()
    {
        Vector3 haut = teteControl.parent != null ? teteControl.parent.up : Vector3.up;
        
        Vector3 forwardPlat = Vector3.ProjectOnPlane(teteControl.forward, haut);
        Vector3 bras = Vector3.ProjectOnPlane(aileDroiteControl.position - teteControl.position, haut);

        if (forwardPlat.sqrMagnitude < 0.0001f || bras.sqrMagnitude < 0.0025f)
            return angleAvantDroite;

        return Vector3.Angle(forwardPlat, bras);
    }
}
