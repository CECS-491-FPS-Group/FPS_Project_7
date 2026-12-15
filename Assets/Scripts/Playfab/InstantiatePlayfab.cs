using UnityEngine;

public class InstantiatePlayfab : MonoBehaviour
{
    [SerializeField]
    public GameObject loginMenu;
    [SerializeField]
    public GameObject mainMenu;
    public PlayfabLoginManager plm;

    void Awake()
    {
        // MainMenu puts this installer on the persistent NetworkManager. Its child
        // survives rounds and is retired with that manager on local menu recovery.
        if (plm != null && PlayfabLoginManager.Instance == null)
            DontDestroyOnLoad(Instantiate(plm));
        else
        {
            loginMenu.SetActive(false);
            mainMenu.SetActive(true);
        }

    }
}
