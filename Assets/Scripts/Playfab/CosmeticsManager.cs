using UnityEngine;
using UnityEngine.Rendering.Universal.Internal;

public class CosmeticsManager : MonoBehaviour
{
    public enum hatsList
    {
        topHat,
        beanie,
        none
    }
    public hatsList currentHat;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void changeHat(hatsList newHat)
    {
        currentHat = newHat;
    }
}
