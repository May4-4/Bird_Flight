using System.Collections;
using UnityEngine;

// Contrôleur de vol VR (remplace XRBirdController) : les bras du joueur sont les ailes.
//  - Battement : les deux mains descendent vite → impulsion en cloche (sinus) AJOUTÉE à la vitesse.
//  - Plané : bras écartés → gravité réduite + vitesse de chute limite (on ne tombe plus de plus en plus vite).
//  - Piqué : bras écartés et mains derrière la tête → gravité forte, grande vitesse vers l'avant.
//  - Bras baissés : l'oiseau garde son élan (freinage lent) et tombe.
//  - Virage : une main plus haute que l'autre → le rig tourne (la vue suit), autour de la tête.
// Tous les seuils de gestes sont en LONGUEURS DE BRAS, calibrées sur la taille du joueur.
// À placer sur XR Origin (VR), avec un CharacterController (et sans Rigidbody).
[RequireComponent(typeof(CharacterController))]
public class ControleurVolOiseauXR : MonoBehaviour
{
    [Header("Références XR")]
    public Transform cameraTete;        // Main Camera
    public Transform controleurGauche;
    public Transform controleurDroit;
    [Tooltip("Camera Offset : parent de la caméra et des manettes")]
    public Transform cameraOffset;
    [Tooltip("Optionnel : modèle 3D de l'oiseau, enfant du XR Origin")]
    public Transform modeleOiseau;

    [Header("Morphologie (calibration)")]
    [Tooltip("Hauteur des yeux de l'oiseau au-dessus du sol (m)")]
    public float hauteurYeuxOiseau = 0.4f;
    [Tooltip("Longueur de bras ≈ hauteur des yeux × ce ratio")]
    public float ratioBrasSurYeux = 0.47f;

    [Header("Battement d'ailes")]
    [Tooltip("Vitesse de descente des DEUX mains pour déclencher un battement (bras/s, négatif)")]
    public float seuilVitesseBattement = -1.9f;
    [Tooltip("Durée d'un battement (s)")]
    public float dureeBattement = 0.55f;
    [Tooltip("Vitesse verticale gagnée par un battement complet (m/s)")]
    public float portanceBattement = 7f;
    [Tooltip("Bonus de vitesse vers l'avant au milieu du battement (m/s)")]
    public float propulsionAvantBattement = 6f;
    [Tooltip("Portance × ce facteur quand on bat depuis le sol")]
    public float bonusDecollage = 1.5f;

    [Header("Vol plané & piqué")]
    [Tooltip("Écart entre les mains pour planer (bras)")]
    public float envergureMinPlane = 1.15f;
    [Tooltip("Mains derrière la tête pour piquer (bras, négatif)")]
    public float seuilBrasArriere = -0.2f;
    public float vitesseCroisiereBase = 4.5f;
    public float vitessePiqueAvant = 12f;

    [Header("Gravité & chute")]
    public float graviteNormale = -9.81f;
    public float gravitePlane = -1.8f;
    public float gravitePique = -14f;
    [Tooltip("Vitesse de chute limite bras relâchés ou en piqué (m/s, négatif)")]
    public float vitesseChuteMax = -18f;
    [Tooltip("Vitesse de chute limite en plané (m/s, négatif)")]
    public float vitesseChutePlane = -1.5f;

    [Header("Virage & inertie")]
    [Tooltip("Vitesse de virage maximale (°/s)")]
    public float vitesseRotation = 65f;
    [Tooltip("Différence de hauteur des mains ignorée (bras)")]
    public float zoneMorteInclinaison = 0.1f;
    [Tooltip("Différence de hauteur des mains pour le virage maximal (bras)")]
    public float diffHauteurMaxVirage = 0.6f;
    [Tooltip("Vitesse d'adaptation de la vitesse avant en vol (1/s)")]
    public float lissageVitesse = 3.5f;
    [Tooltip("Freinage bras baissés sans battre (1/s) : petit = l'oiseau garde son élan")]
    public float freinageBrasBaisses = 0.4f;
    [Tooltip("Freinage au sol (1/s)")]
    public float frottementSol = 6f;

    [Header("Debug (lecture seule)")]
    [SerializeField] private bool auSol;
    [SerializeField] private bool estEnPlane;
    [SerializeField] private bool estEnPique;
    [SerializeField] private Vector3 vitesseActuelle;
    [SerializeField] private float vitesseAvant;
    [SerializeField] private float entreeVirage;
    [SerializeField] private float longueurBras;

    private CharacterController controleurPersonnage;
    private bool calibre;
    private Vector3 posGauchePrec, posDroitePrec;
    private Quaternion decalageCap = Quaternion.identity;   // rig → direction de vol (regard à la calibration)
    private float chronoBattement = -1f;
    private float intensiteBattement = 1f;

    // Lu par FlightComfort / NestMiniMap / FlightRecorder
    public float Speed => vitesseActuelle.magnitude;
    public float TurnInput => entreeVirage;             // -1 (gauche) ... 1 (droite)
    public bool IsGrounded => auSol;
    public float BirdHeading => transform.eulerAngles.y + decalageCap.eulerAngles.y;

    // ==================================================
    // INITIALISATION
    // ==================================================
    IEnumerator Start()
    {
        controleurPersonnage = GetComponent<CharacterController>();
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        yield return new WaitForSeconds(0.5f);   // attendre le tracking
        Calibrer();
    }

    // Rappelable à tout moment pour recentrer (cap = direction du regard)
    public void Calibrer()
    {
        if (cameraTete == null || controleurGauche == null || controleurDroit == null)
        {
            Debug.LogError("[Vol] Références XR manquantes sur " + name);
            enabled = false;
            return;
        }

        Vector3 f = transform.InverseTransformDirection(cameraTete.forward);
        decalageCap = Quaternion.Euler(0f, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 0f);
        if (modeleOiseau != null) modeleOiseau.localRotation = decalageCap;

        float hauteurYeux = cameraTete.localPosition.y;
        longueurBras = Mathf.Max(hauteurYeux * ratioBrasSurYeux, 0.3f);   // 0 sans tracking → division par zéro

        if (cameraOffset != null)
        {
            Vector3 p = cameraOffset.localPosition;
            p.y = hauteurYeuxOiseau - hauteurYeux;
            cameraOffset.localPosition = p;
        }

        posGauchePrec = Local(controleurGauche);
        posDroitePrec = Local(controleurDroit);
        chronoBattement = -1f;
        Physics.SyncTransforms();   // le rig a pu être déplacé (FlightRecorder) : le CharacterController doit le savoir
        calibre = true;

        Debug.Log($"[Vol] Calibré : yeux={hauteurYeux:F2} bras={longueurBras:F2} cap={decalageCap.eulerAngles.y:F0}°");
    }

    // Position dans l'espace du XR Origin (ne dépend ni du déplacement ni de la rotation du rig)
    Vector3 Local(Transform t) => transform.InverseTransformPoint(t.position);

    Vector3 DirectionVol() => transform.rotation * decalageCap * Vector3.forward;

    // ==================================================
    // VOL (chaque frame)
    // ==================================================
    void Update()
    {
        float dt = Time.deltaTime;
        if (!calibre || dt <= 0f) return;

        Vector3 gauche = Local(controleurGauche);
        Vector3 droite = Local(controleurDroit);
        Vector3 tete = Local(cameraTete);

        // 1. Vitesse verticale des mains (bras/s)
        float vitesseYGauche = (gauche.y - posGauchePrec.y) / dt / longueurBras;
        float vitesseYDroite = (droite.y - posDroitePrec.y) / dt / longueurBras;
        posGauchePrec = gauche;
        posDroitePrec = droite;

        // 2. Battement : les deux mains descendent vite
        bool battementVersLeBas = vitesseYGauche < seuilVitesseBattement && vitesseYDroite < seuilVitesseBattement;
        if (battementVersLeBas && (chronoBattement < 0f || chronoBattement > dureeBattement * 0.6f))
        {
            float vitesseMoyenne = -(vitesseYGauche + vitesseYDroite) * 0.5f;
            intensiteBattement = Mathf.Clamp(vitesseMoyenne / -seuilVitesseBattement, 0.8f, 1.6f);
            chronoBattement = 0f;
        }
        bool enBattement = chronoBattement >= 0f;

        // 3. Posture : envergure et position des mains devant / derrière la tête
        bool brasEcartes = Vector3.Distance(gauche, droite) / longueurBras >= envergureMinPlane;

        Vector3 avantTete = transform.InverseTransformDirection(cameraTete.forward);
        avantTete.y = 0f;
        avantTete.Normalize();
        float decalageAvant = Vector3.Dot((gauche + droite) * 0.5f - tete, avantTete) / longueurBras;

        estEnPique = brasEcartes && decalageAvant < seuilBrasArriere;
        estEnPlane = brasEcartes && !estEnPique;

        // 4. Virage : main droite plus haute → l'oiseau penche à gauche → tourne à gauche
        entreeVirage = 0f;
        if (brasEcartes && !enBattement && !auSol)
        {
            float diff = (droite.y - gauche.y) / longueurBras;
            if (Mathf.Abs(diff) > zoneMorteInclinaison)
            {
                float diffEffective = diff - Mathf.Sign(diff) * zoneMorteInclinaison;
                entreeVirage = -Mathf.Clamp(diffEffective / (diffHauteurMaxVirage - zoneMorteInclinaison), -1f, 1f);
            }
        }

        // Le rig tourne autour de la tête (sinon la tête décrit un cercle si le joueur n'est pas au centre)
        Vector3 deplacementRotation = Vector3.zero;
        if (entreeVirage != 0f)
        {
            Quaternion q = Quaternion.Euler(0f, entreeVirage * vitesseRotation * dt, 0f);
            Vector3 pivot = cameraTete.position;
            pivot.y = transform.position.y;
            deplacementRotation = pivot + q * (transform.position - pivot) - transform.position;
            transform.rotation = q * transform.rotation;
            vitesseActuelle = q * vitesseActuelle;
        }

        // 5. Vitesse verticale : gravité selon la posture + impulsion du battement (ajoutée, pas imposée)
        float graviteActive = enBattement || estEnPlane ? gravitePlane
                            : estEnPique ? gravitePique
                            : graviteNormale;
        float vitesseVerticale = vitesseActuelle.y + graviteActive * dt;

        float ondeBattement = 0f;
        if (enBattement)
        {
            chronoBattement += dt;
            float t = Mathf.Clamp01(chronoBattement / dureeBattement);
            ondeBattement = Mathf.Sin(t * Mathf.PI);   // cloche 0 → 1 → 0
            // Accélération dont l'intégrale sur le battement vaut portanceBattement
            float boost = auSol ? bonusDecollage : 1f;
            float acceleration = portanceBattement * intensiteBattement * boost * Mathf.PI / (2f * dureeBattement);
            vitesseVerticale += acceleration * ondeBattement * dt;
            if (chronoBattement >= dureeBattement) chronoBattement = -1f;
        }

        // Traînée de l'air (en descente) : la chute tend vers une vitesse limite selon la posture
        if (vitesseVerticale < 0f)
        {
            float limite = enBattement || estEnPlane ? vitesseChutePlane : vitesseChuteMax;
            float k = Mathf.Abs(graviteActive) / (limite * limite);   // à la vitesse limite : traînée = gravité
            vitesseVerticale += k * vitesseVerticale * vitesseVerticale * dt;
            vitesseVerticale = Mathf.Max(vitesseVerticale, vitesseChuteMax);
        }

        // 6. Vitesse avant : cible selon l'état, bras baissés = on garde l'élan
        float vitesseCible;
        float lissage = lissageVitesse;
        if (enBattement)     vitesseCible = vitesseCroisiereBase + ondeBattement * propulsionAvantBattement * intensiteBattement;
        else if (estEnPique) vitesseCible = vitessePiqueAvant;
        else if (estEnPlane) vitesseCible = vitesseCroisiereBase;
        else               { vitesseCible = 0f; lissage = freinageBrasBaisses; }

        if (auSol && !enBattement) { vitesseCible = 0f; lissage = frottementSol; }

        vitesseAvant = Mathf.Lerp(vitesseAvant, vitesseCible, 1f - Mathf.Exp(-lissage * dt));

        // 7. Déplacement
        vitesseActuelle = DirectionVol() * vitesseAvant + Vector3.up * vitesseVerticale;
        Vector3 deplacement = vitesseActuelle * dt + deplacementRotation;

        if (controleurPersonnage.enabled)
        {
            CollisionFlags contacts = controleurPersonnage.Move(deplacement);
            auSol = (contacts & CollisionFlags.Below) != 0;
            if (auSol && vitesseActuelle.y < 0f) vitesseActuelle.y = 0f;
            if ((contacts & CollisionFlags.Above) != 0 && vitesseActuelle.y > 0f) vitesseActuelle.y = 0f;
        }
        else
        {
            transform.position += deplacement;
            auSol = false;
        }
    }
}
