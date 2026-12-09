using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// Déplacement "ver de terre" sur le NavMesh vers des destinations aléatoires autour de la tête.
/// La tête mène et laisse une trace au sol ; chaque partie du corps est posée sur cette trace.
/// Mouvement péristaltique : Extension (queue ancrée, la tête avance)
/// puis Regroupement (tête ancrée, la queue rattrape).
/// 
/// 
/// ce script a été en partie rédigé par l'IA générative claude pour que l'annimation soit + fluide
[RequireComponent(typeof(NavMeshAgent))]
public class SuperWormMove : MonoBehaviour
{
    [Header("Références")]
    [Tooltip("Tête du ver (vide = worm_head)")]
    public Transform head;
    [Tooltip("Parties du ver, dans l'ordre de la tête (0) à la queue (dernier). Vide = rempli automatiquement")]
    public Transform[] wormPart;
    [Tooltip("Partie centrale (vide = seg_center)")]
    public Transform centerPart;

    [Header("Paramètres de déplacement")]
    public float maxStretch = 1.4f;
    public float extensionDuration = 0.8f;
    public float regroupementDuration = 0.7f;
    [Range(0f, 3f)] public float TempsPropagation = 0.8f;
    [Tooltip("Affinement du corps quand il s'étire (0 = aucun, 0.5 = volume conservé)")]
    [Range(0f, 0.5f)] public float amincissement = 0.25f;
    [Tooltip("Allongement des segments par rapport à l'écart (1 = identique, >1 = restent emboîtés)")]
    [Range(1f, 3f)] public float surAllongement = 1.5f;
    public float turnHeadRate = 120f;
    public float waitTime = 1f;

    [Header("Destination aléatoire")]
    public float alentourRadius = 5f;
    public float minDistance = 1.5f;
    public int maxTry = 10;

    const float HeadStep = 0.05f;     // pas d'avancée de la tête (m)
    const float StopRadius = 0.3f;    // distance à laquelle un point du chemin est validé

    enum Phase { Idle, Extension, Regroupement }

    NavMeshAgent agent;
    NavMeshPath path;
    Vector3[] nextStop;               // points de passage du chemin
    int stopIndex;
    bool hasPath;

    // Corps, rangé de la tête (0) à la queue (nbWormPart - 1)
    int nbWormPart;
    Vector3[] restLocalPos, restLocalScale;
    Quaternion[] restLocalRot, rotOffset;
    int[] lengthAxis;
    float[] baseHeight;                        // hauteur du centre de la partie au-dessus du sol
    float[] gap;                               // gap[i] : distance au repos entre les parties i-1 et i
    float[] headDistNorm;                      // position le long du corps (0 = tête, 1 = queue)
    float[] allongement, allongementStart;     // allongement actuel / en début de phase
    float[] posPartChemin;                     // distance de chaque partie le long de la trace
    int centerIndex;

    // Trace laissée par la tête
    readonly List<Vector3> Chemin = new List<Vector3>();
    readonly List<float> distQueueChemin = new List<float>();
    Vector3 headPos, heading;

    Phase phase = Phase.Idle;
    float progress, waitTimer = 0.5f, anchorArc;
    Transform startParent;

    float HeadArc => distQueueChemin[distQueueChemin.Count - 1];

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updatePosition = false;   // c'est ce script qui place le ver
        agent.updateRotation = false;
        path = new NavMeshPath();
        startParent = transform.parent;

        if (head == null) head = FindChild("worm_head");
        if (centerPart == null) centerPart = FindChild("seg_center");
        if (wormPart == null || wormPart.Length == 0) wormPart = AutoParts();

        nbWormPart = wormPart.Length;
        if (head == null || nbWormPart < 2)
        {
            Debug.LogError("SuperWormMove : tête ou parties du ver manquantes", this);
            enabled = false;
            return;
        }
        centerIndex = System.Array.IndexOf(wormPart, centerPart);
        if (centerIndex < 0) centerIndex = nbWormPart / 2;

        Vector3 forward = head.position - wormPart[nbWormPart - 1].position;   // orientation du ver au départ
        forward.y = 0f;
        forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : transform.forward;
        Quaternion invRest = Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.up));

        restLocalPos = new Vector3[nbWormPart]; restLocalScale = new Vector3[nbWormPart];
        restLocalRot = new Quaternion[nbWormPart]; rotOffset = new Quaternion[nbWormPart];
        lengthAxis = new int[nbWormPart]; baseHeight = new float[nbWormPart];
        gap = new float[nbWormPart]; headDistNorm = new float[nbWormPart];
        allongement = new float[nbWormPart]; allongementStart = new float[nbWormPart];
        posPartChemin = new float[nbWormPart];
        for (int i = 0; i < nbWormPart; i++)
        {
            Transform s = wormPart[i];
            restLocalPos[i] = s.localPosition;
            restLocalRot[i] = s.localRotation;
            restLocalScale[i] = s.localScale;
            rotOffset[i] = invRest * s.rotation;   // rotation de la partie par rapport à la direction du ver
            lengthAxis[i] = DominantAxis(Quaternion.Inverse(s.rotation) * forward);
            baseHeight[i] = s.TryGetComponent<Renderer>(out var rend) ? rend.bounds.extents.y : 0f;
            allongement[i] = allongementStart[i] = 1f;

            // Le corps est piloté par ce script, plus par la physique (gravité, joints, impulsions)
            if (s.TryGetComponent<Rigidbody>(out var rb)) rb.isKinematic = true;
            foreach (var tip in s.GetComponents<WormTipControl>()) tip.enabled = false;
        }

        float restLength = 0f;
        for (int i = 1; i < nbWormPart; i++)
        {
            // Écart mesuré sur les positions réelles (à plat), surtout pas sur le NavMesh :
            // une projection sur le NavMesh peut renvoyer deux segments voisins à des endroits très différents
            Vector3 d = wormPart[i - 1].position - wormPart[i].position;
            d.y = 0f;
            gap[i] = d.magnitude;
            restLength += gap[i];
        }
        float headDist = 0f;
        for (int i = 1; i < nbWormPart; i++)
        {
            headDist += gap[i];
            headDistNorm[i] = headDist / Mathf.Max(restLength, 1e-4f);
        }

        // Trace initiale : ligne droite derrière la tête (seule la tête est projetée sur le NavMesh)
        headPos = Ground(wormPart[0].position);
        float a = 0f;
        for (int i = nbWormPart - 1; i >= 0; i--)
        {
            if (i < nbWormPart - 1) a += gap[i + 1];
            posPartChemin[i] = a;
        }
        for (int i = nbWormPart - 1; i >= 0; i--)
        {
            Chemin.Add(headPos - forward * (posPartChemin[0] - posPartChemin[i]));
            distQueueChemin.Add(posPartChemin[i]);
        }

        heading = forward;
        agent.nextPosition = headPos;
        if (!agent.isOnNavMesh) Debug.LogWarning("SuperWormMove : le ver n'est pas sur le NavMesh", this);

        Place();
    }

    void LateUpdate()
    {
        if (nbWormPart == 0 || wormPart[0] == null) return;

        // Ver attrapé par l'oiseau : on rend la main
        if (transform.parent != startParent) { Release(); return; }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        switch (phase)
        {
            case Phase.Idle:
                if ((waitTimer -= dt) <= 0f && PickDestination()) StartPhase(Phase.Extension);
                break;

            case Phase.Extension:
                progress += dt / extensionDuration;
                UpdateStretch(maxStretch);
                float bodyLength = 0f;
                for (int i = 1; i < nbWormPart; i++) bodyLength += gap[i] * allongement[i];
                bool arrived = MoveHead(anchorArc + bodyLength - HeadArc);
                if (arrived || progress >= 1f) StartPhase(Phase.Regroupement);
                break;

            case Phase.Regroupement:
                progress += dt / regroupementDuration;
                UpdateStretch(1f);
                if (progress >= 1f)
                {
                    if (hasPath) StartPhase(Phase.Extension);
                    else { phase = Phase.Idle; waitTimer = waitTime; }
                }
                break;
        }

        ComputeArcs();
        Place();
        agent.nextPosition = headPos;
    }

    void StartPhase(Phase p)
    {
        phase = p;
        progress = 0f;
        System.Array.Copy(allongement, allongementStart, nbWormPart);
        anchorArc = posPartChemin[nbWormPart - 1];
    }

    // L'onde démarre à la tête et descend vers la queue
    void UpdateStretch(float target)
    {
        float t = Mathf.Clamp01(progress);
        for (int i = 1; i < nbWormPart; i++)
        {
            float f = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * (1f + TempsPropagation) - headDistNorm[i] * TempsPropagation));
            allongement[i] = Mathf.Lerp(allongementStart[i], target, f);
        }
    }

    // Position de chaque partie le long de la trace
    void ComputeArcs()
    {
        float headArc = HeadArc;

        if (phase == Phase.Extension)
        {
            // Depuis la queue (ancrée) vers la tête
            float a = anchorArc;
            for (int i = nbWormPart - 1; i >= 1; i--)
            {
                posPartChemin[i] = Mathf.Max(posPartChemin[i], Mathf.Min(a, headArc));
                a += gap[i] * allongement[i];
            }
        }
        else
        {
            // Depuis la tête (ancrée) vers la queue
            float a = headArc;
            for (int i = 1; i < nbWormPart; i++)
            {
                a -= gap[i] * allongement[i];
                posPartChemin[i] = Mathf.Max(posPartChemin[i], a);   // une partie ne recule jamais
            }
        }
        posPartChemin[0] = headArc;

        // Oublie la trace déjà dépassée par la queue
        int drop = 0;
        while (drop + 2 < distQueueChemin.Count && distQueueChemin[drop + 1] < posPartChemin[nbWormPart - 1] - 1f) drop++;
        if (drop > 0) { Chemin.RemoveRange(0, drop); distQueueChemin.RemoveRange(0, drop); }
    }

    void Place()
    {
        transform.position = Sample(posPartChemin[centerIndex]);   // la racine accompagne le corps

        for (int i = 0; i < nbWormPart; i++)
        {
            float etirement = i == 0 ? allongement[1]
                            : i == nbWormPart - 1 ? allongement[nbWormPart - 1]
                            : 0.5f * (allongement[i] + allongement[i + 1]);
            float epaisseur = 1f / Mathf.Pow(etirement, amincissement);        // affinement doux
            float longueur = 1f + (etirement - 1f) * surAllongement;           // segment plus long que l'écart : reste emboîté

            Vector3 direction = i == 0 ? heading
                : Sample(posPartChemin[i] + 0.1f) - Sample(posPartChemin[i] - 0.1f);
            if (direction.sqrMagnitude < 1e-6f) direction = heading;

            Vector3 position = Sample(posPartChemin[i]) + Vector3.up * baseHeight[i] * epaisseur;
            wormPart[i].SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up) * rotOffset[i]);

            Vector3 taille = restLocalScale[i];
            for (int axe = 0; axe < 3; axe++) taille[axe] *= axe == lengthAxis[i] ? longueur : epaisseur;
            wormPart[i].localScale = taille;
        }
    }

    // Fait avancer la tête de 'dist' mètres. Renvoie true à l'arrivée.
    bool MoveHead(float dist)
    {
        if (!hasPath) return true;

        while (dist > 1e-5f)
        {
            Vector3 to = nextStop[stopIndex] - headPos; to.y = 0f;
            bool last = stopIndex == nextStop.Length - 1;
            if (!last && to.magnitude < StopRadius) { stopIndex++; continue; }

            float d = to.magnitude;
            float step = Mathf.Min(dist, HeadStep);
            if (last && d <= step)
            {
                headPos = Ground(nextStop[stopIndex]);
                AppendChemin(headPos, d);
                hasPath = false;
                return true;
            }
            dist -= step;

            // La tête tourne progressivement vers le prochain point (plus vite si elle en est proche)
            float maxDeg = turnHeadRate * step * Mathf.Max(1f, 0.5f / d);
            heading = Vector3.RotateTowards(heading, to / d, maxDeg * Mathf.Deg2Rad, 0f);
            heading.y = 0f;
            heading.Normalize();

            headPos = Ground(headPos + heading * step);
            AppendChemin(headPos, step);
        }
        return false;
    }

    bool PickDestination()
    {
        waitTimer = 0.5f;   // nouvel essai dans 0.5 s si aucun chemin
        if (!agent.isOnNavMesh) return false;

        for (int attempt = 0; attempt < maxTry; attempt++)
        {
            Vector2 r = Random.insideUnitCircle * alentourRadius;
            if (r.magnitude < minDistance) continue;

            Vector3 candidate = headPos + new Vector3(r.x, 0f, r.y);
            if (!NavMesh.SamplePosition(candidate, out var hit, 1f, agent.areaMask)) continue;

            if (agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete && path.corners.Length >= 2)
            {
                nextStop = path.corners;
                stopIndex = 1;
                hasPath = true;
                return true;
            }
        }
        return false;
    }

    // Le ver attrapé redevient un objet posé, corps droit
    void Release()
    {
        Vector3 center = wormPart[centerIndex].localPosition;
        for (int i = 0; i < nbWormPart; i++)
        {
            if (wormPart[i] == null) continue;
            wormPart[i].localPosition = center + restLocalPos[i] - restLocalPos[centerIndex];
            wormPart[i].localRotation = restLocalRot[i];
            wormPart[i].localScale = restLocalScale[i];
        }
        agent.enabled = false;
        enabled = false;
    }

    void AppendChemin(Vector3 p, float ds)
    {
        Chemin.Add(p);
        distQueueChemin.Add(HeadArc + ds);
    }

    // Point de la trace à la distance s
    Vector3 Sample(float s)
    {
        int last = Chemin.Count - 1;
        if (s >= distQueueChemin[last]) return Chemin[last];
        if (s <= distQueueChemin[0])
        {
            Vector3 dir = (Chemin[1] - Chemin[0]).normalized;
            return Chemin[0] + dir * (s - distQueueChemin[0]);
        }
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (distQueueChemin[mid] <= s) lo = mid; else hi = mid;
        }
        return Vector3.Lerp(Chemin[lo], Chemin[hi], Mathf.InverseLerp(distQueueChemin[lo], distQueueChemin[hi], s));
    }

    Vector3 Ground(Vector3 p)
    {
        return NavMesh.SamplePosition(p, out var hit, 10f, agent.areaMask) ? hit.position : p;
    }

    Transform FindChild(string name)
    {
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name.Trim() == name) return t;
        return null;
    }

    // Parties visibles du ver, triées de la tête vers la queue
    Transform[] AutoParts()
    {
        var list = new List<Transform>();
        if (head == null) return list.ToArray();
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r.transform != transform) list.Add(r.transform);
        list.Sort((a, b) => (a.position - head.position).sqrMagnitude.CompareTo((b.position - head.position).sqrMagnitude));
        return list.ToArray();
    }

    static int DominantAxis(Vector3 v)
    {
        v = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return v.x > v.y && v.x > v.z ? 0 : (v.y > v.z ? 1 : 2);
    }

    void OnDrawGizmosSelected()
    {
        if (!hasPath || nextStop == null) return;
        Gizmos.color = Color.yellow;
        for (int i = stopIndex; i < nextStop.Length; i++)
            Gizmos.DrawLine(i == stopIndex ? headPos : nextStop[i - 1], nextStop[i]);
    }
}
