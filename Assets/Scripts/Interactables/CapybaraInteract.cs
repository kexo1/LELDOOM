using UnityEngine;

public class CapybaraInteract : MonoBehaviour, IInformable
{
    [SerializeField] private AudioManager audioManager;

    public string GetDescription()
    {
        return "Hello there! It seems you got lost out here while delivering those packages.\n"
             + "There's a weird zombie outbreak happening right now, and they're coming straight for you!\n"
             + "However, I can help you survive. You can pick up one of your dropped packages with 'E' for a permanent upgrade.\n"
             + "Be warned: once you grab a package, the zombies will emerge and you'll have to fight on your own!\n"
             + "Since everyone here is gone, feel free to barge into houses and camps to look for supplies that can help you survive.\n"
             + "You can also slide by pressing 'CTRL' to dodge enemy attacks—or even slam into zombies to hurt them!\n"
             + "If the zombies start catching up, try bunny-hopping to build up extra speed.\n"
             + "Before I leave, here's a gun I found. It's not much, but it's better than nothing—and you can always upgrade it.\n"
             + "Also, I've heard there's a hidden stash somewhere around here that opens at random!\n"
             + "Good luck!";
    }

    public void Interact()
    {
    }
}
