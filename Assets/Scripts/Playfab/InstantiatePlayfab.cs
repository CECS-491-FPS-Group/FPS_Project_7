using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class InstantiatePlayfab : MonoBehaviour
{
    // scene changes can kinda be buggy in github, so hopefully just adding a script to the main menu will make things run more smoothly
    // this script should be living on the MainMenuCanvas
    public PlayfabLoginManager plm;
    [SerializeField]
    public GameObject loginCanvas;
    [SerializeField]
    public GameObject mainMenuCanvas;
    void Start()
    {
        
    }
    void Awake()
    {
        // check if there's a login instance already
        bool loginInstanceExists = FindFirstObjectByType<PlayfabLoginManager>() != null;

        // if there isn't, ask the player to log in
        if (!loginInstanceExists)
            DontDestroyOnLoad(Instantiate(plm));
        
        // if there is, just load the main menu
        else
        {
            loginCanvas.SetActive(false);
            mainMenuCanvas.SetActive(true);
        }
    }
}
