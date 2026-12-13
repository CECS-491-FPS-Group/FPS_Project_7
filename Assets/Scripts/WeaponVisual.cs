
using UnityEngine;

public class WeaponVisuals : MonoBehaviour
{
    public HitscanShooter shooter;

    public GameObject sidearm;
    public GameObject rifle;
    public GameObject shotgun;

    void Update()
    {
        if (shooter == null)
            return;

        bool show = shooter.IsClientInitialized && shooter.IsOwner;
        int selected = shooter.SelectedWeaponIndex;

        sidearm.SetActive(show && selected == 0);
        rifle.SetActive(show && selected == 1);
        shotgun.SetActive(show && selected == 2);
    }
}
