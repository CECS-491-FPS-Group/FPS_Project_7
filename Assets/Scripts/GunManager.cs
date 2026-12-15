using UnityEngine;

public class GunManager : MonoBehaviour
{
    [Range(0, 3)]
    public int Tactical_Type;
    [Range(0, 2)]
    public int Scopes_Type;
    [Range(0, 2)]
    public int Grip_Type;

    public GameObject[] Tacticals;
    public GameObject[] Scopes;
    public GameObject[] Grips;

    private void Update()
    {
        UpgradeGun();
    }

    public void UpgradeGun()
    {
        for (int i = 0; i < Tacticals.Length; i++)
        {
            Tacticals[i].SetActive(false);
        }
        for (int i = 0; i < Scopes.Length; i++)
        {
            Scopes[i].SetActive(false);
        }
        for (int i = 0; i < Grips.Length; i++)
        {
            Grips[i].SetActive(false);
        }

        if(Tactical_Type > 0)
        {
            Tacticals[0].SetActive(true);
            Tacticals[Tactical_Type].SetActive(true);
        }
        if (Scopes_Type > 0)
        {
            Scopes[0].SetActive(true);
            Scopes[Scopes_Type].SetActive(true);
        }
        if (Grip_Type > 0)
        {
            Grips[0].SetActive(true);
            Grips[Grip_Type].SetActive(true);
        }
    }
}
