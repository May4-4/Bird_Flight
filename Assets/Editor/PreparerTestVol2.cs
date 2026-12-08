using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/*
 * Menu Bird Flight :
 *  - "Préparer TestVol2 (simulation PC)" : ajoute FlightFeedback, branche les actions XRI
 *    (marche / rotation par crans) et le prefab de vignette, et place un XR Device Simulator actif.
 *  - "Simulateur XR : activer/désactiver" : à désactiver avant un test avec le vrai casque.
 */
public static class PreparerTestVol2
{
    const string CheminScene = "Assets/Scenes/TestVol2.unity";
    const string CheminActions = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/XRI Default Input Actions.inputactions";
    const string CheminVignette = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/TunnelingVignette/TunnelingVignette.prefab";
    const string CheminSimulateur = "Assets/Samples/XR Interaction Toolkit/3.3.2/XR Device Simulator/XR Device Simulator.prefab";
    const string NomSimulateur = "XR Device Simulator";

    [MenuItem("Bird Flight/Préparer TestVol2 (simulation PC)")]
    public static void Preparer()
    {
        if (!OuvrirTestVol2()) return;

        var bird = Object.FindFirstObjectByType<XRBirdControllerV2>(FindObjectsInactive.Include);
        if (bird == null)
        {
            EditorUtility.DisplayDialog("Bird Flight", "Aucun XRBirdControllerV2 dans TestVol2.", "OK");
            return;
        }

        // 1. Actions Input System (fonctionnent avec le simulateur ET le casque)
        Undo.RecordObject(bird, "Préparer TestVol2");
        bird.actionMarche = TrouverAction("XRI Left Locomotion", "Move");
        bird.actionRotationCrans = TrouverAction("XRI Right Locomotion", "Snap Turn");
        bird.clavierActif = true;
        EditorUtility.SetDirty(bird);

        // 2. Retours sensoriels
        var feedback = bird.GetComponent<FlightFeedback>();
        if (feedback == null) feedback = Undo.AddComponent<FlightFeedback>(bird.gameObject);
        Undo.RecordObject(feedback, "Préparer TestVol2");
        if (feedback.prefabVignette == null)
            feedback.prefabVignette = AssetDatabase.LoadAssetAtPath<GameObject>(CheminVignette);
        EditorUtility.SetDirty(feedback);

        // 3. XR Device Simulator
        GameObject simu = TrouverSimulateur();
        if (simu == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CheminSimulateur);
            if (prefab != null)
            {
                simu = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
                simu.name = NomSimulateur;
                Undo.RegisterCreatedObjectUndo(simu, "Ajouter XR Device Simulator");
            }
        }
        if (simu != null) simu.SetActive(true);

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[Bird Flight] TestVol2 prête pour la simulation PC.\n" +
                  $"Marche : {Nom(bird.actionMarche)} | Rotation : {Nom(bird.actionRotationCrans)} | " +
                  $"Vignette : {(feedback.prefabVignette != null ? "OK" : "introuvable")} | " +
                  $"Simulateur : {(simu != null ? "actif" : "introuvable")}");
    }

    [MenuItem("Bird Flight/Simulateur XR : activer-désactiver")]
    public static void BasculerSimulateur()
    {
        if (!OuvrirTestVol2()) return;

        GameObject simu = TrouverSimulateur();
        if (simu == null)
        {
            Debug.LogWarning("[Bird Flight] Pas de XR Device Simulator dans la scène : lancez d'abord « Préparer TestVol2 ».");
            return;
        }

        Undo.RecordObject(simu, "Basculer simulateur");
        simu.SetActive(!simu.activeSelf);
        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[Bird Flight] XR Device Simulator {(simu.activeSelf ? "ACTIVÉ (test PC)" : "DÉSACTIVÉ (test casque)")}.");
    }

    static bool OuvrirTestVol2()
    {
        if (SceneManager.GetActiveScene().path == CheminScene) return true;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        EditorSceneManager.OpenScene(CheminScene);
        return true;
    }

    static GameObject TrouverSimulateur()
    {
        return SceneManager.GetActiveScene().GetRootGameObjects()
            .FirstOrDefault(go => go.name.StartsWith(NomSimulateur));
    }

    static InputActionReference TrouverAction(string map, string action)
    {
        var reference = AssetDatabase.LoadAllAssetsAtPath(CheminActions)
            .OfType<InputActionReference>()
            .FirstOrDefault(r => r.action != null && r.action.name == action && r.action.actionMap?.name == map);
        if (reference == null)
            Debug.LogWarning($"[Bird Flight] Action introuvable : {map}/{action}");
        return reference;
    }

    static string Nom(InputActionReference r) => r != null && r.action != null ? $"{r.action.actionMap?.name}/{r.action.name}" : "aucune";
}
