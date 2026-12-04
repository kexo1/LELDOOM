using UnityEngine;

public class RainChance : MonoBehaviour
{
    [SerializeField] private GameObject rain;

    void Start()
    {
        if (rain == null) return;
        int randomNumber = Random.Range(1, 4);
        if (randomNumber < 3)
            rain.SetActive(false);
    }
}
