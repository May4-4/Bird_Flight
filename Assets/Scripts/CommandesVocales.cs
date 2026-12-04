using UnityEngine;
using UnityEngine.Windows.Speech;

public class CommandesVocales : MonoBehaviour
{
    private KeywordRecognizer recognizer;
    private string[] mots = { "cuicui", "ouvre", "couicoui","cui-cui", "quiqui","kwikwi", "kwaks", "cuire", "cuit", "Hi" };

    void Start()
    {
        recognizer = new KeywordRecognizer(mots, ConfidenceLevel.Medium);
        recognizer.OnPhraseRecognized += OnPhrase;
        recognizer.Start();
    }

    void OnPhrase(PhraseRecognizedEventArgs args)
    {
        Debug.Log($"Commande : {args.text} (confiance : {args.confidence})");
        switch (args.text)
        {
            case "ouvrir":  Debug.Log("Le son OUVRIR est reconnu"); break;
            case "fermer":  Debug.Log("Le son FERMER est reconnu"); break;
            case "cuicui":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "cui-cui":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "kwaks":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "quiqui":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "cuit cuit":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "couicoui":  Debug.Log("Le son CuiCui est reconnu"); break;
            case "cuire":  Debug.Log("Le son cuire est reconnu"); break;
            case "cuit":  Debug.Log("Le son cuit est reconnu"); break;
            case "Hi": Debug.Log("le on Hi est est détecté");break;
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
}
