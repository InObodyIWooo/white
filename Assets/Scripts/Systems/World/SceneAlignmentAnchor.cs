using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class SceneAlignmentAnchor : MonoBehaviour
{
    [Header("Anchors")]
    [SerializeField] private Transform parallaxAnchor;
    [SerializeField] private Transform cameraAnchor;

    [Header("Behavior")]
    [SerializeField] private bool applyToManagedCameraOnSceneLoaded = true;
    [SerializeField] private bool applyRotationToManagedCamera = false;
    [SerializeField] private bool applyToVirtualCameraFollowOnSceneLoaded = true;
    [SerializeField] private bool applyToVirtualCameraLookAtOnSceneLoaded = false;

    public Transform ParallaxAnchor => parallaxAnchor != null ? parallaxAnchor : transform;
    public Transform CameraAnchor => cameraAnchor != null ? cameraAnchor : transform;
    public bool ApplyToManagedCameraOnSceneLoaded => applyToManagedCameraOnSceneLoaded;
    public bool ApplyRotationToManagedCamera => applyRotationToManagedCamera;
    public bool ApplyToVirtualCameraFollowOnSceneLoaded => applyToVirtualCameraFollowOnSceneLoaded;
    public bool ApplyToVirtualCameraLookAtOnSceneLoaded => applyToVirtualCameraLookAtOnSceneLoaded;

    public static SceneAlignmentAnchor FindForScene(Scene scene)
    {
        if (!scene.IsValid())
            return null;

        SceneAlignmentAnchor[] anchors = FindObjectsOfType<SceneAlignmentAnchor>(true);
        for (int i = 0; i < anchors.Length; i++)
        {
            SceneAlignmentAnchor anchor = anchors[i];
            if (anchor == null || anchor.gameObject.scene != scene)
                continue;

            return anchor;
        }

        return null;
    }
}
