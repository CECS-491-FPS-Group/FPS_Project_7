using UnityEngine;
using UnityEngine.UI;

public class ReturnToLobby : MonoBehaviour
{
    public Button returnButton;
    void Start()
    {
        returnButton.onClick.AddListener(OpenMainMenu);
    }
    public void OpenMainMenu()
    {
        ClientDisconnectRecovery.ReturnToMenu();
    }
}
