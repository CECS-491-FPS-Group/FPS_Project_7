using UnityEngine;

public class InstantiatePlayfab : MonoBehaviour
{
    public PlayfabLoginManager plm;

    void Awake()
    {
        // MainMenu puts this installer on the persistent NetworkManager. Its child
        // survives rounds and is retired with that manager on local menu recovery.
        if (plm != null && PlayfabLoginManager.Instance == null)
            Instantiate(plm, transform);
    }
}
