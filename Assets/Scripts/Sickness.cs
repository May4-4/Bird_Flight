using UnityEngine;

using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class Sickness : MonoBehaviour
{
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



    void Start()
    {
        if (volume.profile.TryGet(out ca))
        {
            ca.colorFilter.overrideState = true;
            ca.saturation.overrideState = true;


        }
        if (volume.profile.TryGet(out dof))
        {
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.overrideState = true;
            dof.focusDistance.value = 0;
        }
    }

    void Update()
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
