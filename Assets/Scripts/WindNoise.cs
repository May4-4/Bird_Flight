using UnityEngine;

/*
 * Bruit de vent procédural : bruit blanc filtré passe-bas (2 pôles).
 * Doit être sur le même GameObject qu'un AudioSource en lecture.
 * Pas besoin de fichier audio. Piloté par FlightFeedback (gain et coupure).
 */
[RequireComponent(typeof(AudioSource))]
public class WindNoise : MonoBehaviour
{
    // Écrits depuis le thread principal, lus par le thread audio
    public volatile float gainCible;
    public volatile float coupureCible = 300f; // Hz

    private float gain;
    private float coupure = 300f;
    private float filtre1, filtre2;
    private int sampleRate;
    private System.Random alea;

    void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate;
        alea = new System.Random();
    }

    void OnAudioFilterRead(float[] data, int canaux)
    {
        if (alea == null) return;

        // Lissage par bloc pour éviter les clics
        float gCible = gainCible;
        float cCible = coupureCible;

        for (int i = 0; i < data.Length; i += canaux)
        {
            gain += (gCible - gain) * 0.0005f;
            coupure += (cCible - coupure) * 0.0005f;

            float a = 1f - Mathf.Exp(-2f * Mathf.PI * coupure / sampleRate);
            float bruit = (float)(alea.NextDouble() * 2.0 - 1.0);
            filtre1 += a * (bruit - filtre1);
            filtre2 += a * (filtre1 - filtre2);

            float s = filtre2 * gain * 4f; // le filtrage réduit fortement l'amplitude : on compense
            for (int c = 0; c < canaux; c++)
                data[i + c] = s;
        }
    }
}
