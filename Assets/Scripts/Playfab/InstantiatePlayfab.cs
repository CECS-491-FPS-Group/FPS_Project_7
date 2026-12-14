using UnityEngine;

public class InstantiatePlayfab : MonoBehaviour
{
    // scene changes can kinda be buggy in github, so hopefully just adding a script to the main menu will make things run more smoothly
    // this script should be living on the MainMenuCanvas
    public PlayfabLoginManager plm;
    public CosmeticsManager cm;
    void Start()
    {
        // wow that just works like that huh
        DontDestroyOnLoad(Instantiate(plm));

        // also instantiate the cosmetics manager
        DontDestroyOnLoad(Instantiate(cm));
    }
}
