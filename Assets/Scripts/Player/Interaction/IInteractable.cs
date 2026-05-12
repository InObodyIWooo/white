using UnityEngine;

public interface IInteractable
{
    Transform InteractionTransform { get; }

    bool CanInteract(PlayerInteractor interactor);

    bool Interact(PlayerInteractor interactor);
}
