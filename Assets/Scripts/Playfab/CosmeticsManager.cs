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

    public void changeHat(hatsList newHat)
    {
        currentHat = newHat;
    }
}
