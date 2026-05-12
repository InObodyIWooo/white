using UnityEngine;

public sealed class TutorialCompleteTrigger : MonoBehaviour
{
    [Header("Trigger")]
    [SerializeField] private bool useTrigger2D = true;
    [SerializeField] private bool oneShot = true;

    private bool _triggered;
    private GameSessionManager _session;

    private void Awake()
    {
        _session = GameSessionManager.Instance;
    }

    public void CompleteTutorial()
    {
        if (oneShot && _triggered)
            return;

        if (_session == null)
            _session = GameSessionManager.Instance;
        if (_session == null)
        {
            Debug.LogWarning("[Tutorial] GameSessionManager not found.");
            return;
        }

        _session.CompleteTutorialAndEnterVillage();
        _triggered = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!useTrigger2D)
            return;
        if (oneShot && _triggered)
            return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null)
            return;

        CompleteTutorial();
    }
}
