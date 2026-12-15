using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
public class MainMenuButtons : MonoBehaviour
{
    public GameObject accountButton;
    public GameObject changeDisplayNameButton;
    public GameObject displayNameReadout;
    public GameObject displayNameInput;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        accountButton.GetComponent<Button>().onClick.AddListener(LoadDisplayName);
        changeDisplayNameButton.GetComponent<Button>().onClick.AddListener(ChangeDisplayName);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    void LoadDisplayName()
    {
        PlayfabLoginManager loginManager = GameObject.Find("PlayfabLoginManager(Clone)").GetComponent<PlayfabLoginManager>();
        displayNameReadout.GetComponent<TextMeshProUGUI>().text = loginManager.username;
    }

    void ChangeDisplayName()
    {
        PlayfabLoginManager loginManager = GameObject.Find("PlayfabLoginManager(Clone)").GetComponent<PlayfabLoginManager>();
        string newDisplayName = displayNameInput.GetComponent<TMP_InputField>().text;
        loginManager.ChangeDisplayName(newDisplayName);
    }

    public void OpenLobby()
    {
        SceneManager.LoadScene("LobbyScene_v1");
    }

    public void OpenMainMenu()
    {
        ClientDisconnectRecovery.ReturnToMenu();
    }
}
