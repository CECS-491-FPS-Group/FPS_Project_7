using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class AccountLoginRegister : MonoBehaviour
{
    // ngl this whole thing is held together by duct tape but it works
    // there's probably a security hole in here somewhere but that's what a dev environment is for B)
    GameObject createAccountButton;
    GameObject loginButton;
    public GameObject mainMenuCanvas;
    TMP_InputField emailField;
    TMP_InputField passwordField;
    TMP_InputField displayNameField;
    PlayfabLoginManager loginManager;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // GameObject.Find("CreateAccountButton").GetComponent<Button>().onClick.AddListener(OnCreateAccountPress);
        GameObject.Find("LoginButton").GetComponent<Button>().onClick.AddListener(OnLoginPress);

        // oh good heavens
        emailField = GameObject.Find("EmailInput").GetComponent<TMP_InputField>();
        passwordField = GameObject.Find("PasswordInput").GetComponent<TMP_InputField>();
        // displayNameField = GameObject.Find("DisplayNameInput").GetComponent<TMP_InputField>();
    }
    
    void OnLoginPress()
    {
        // getting a reference to the loginManager here instead of in Start()
        // so that it will have initialized by the time the player logs in
        loginManager = GameObject.Find("PlayfabLoginManager(Clone)").GetComponent<PlayfabLoginManager>();
        loginManager.LoginEmail(emailField.text, passwordField.text, this);
    }

    public void OnSuccessfulLogin(string displayName)
    {
        GameObject.Find("LoginCanvas").SetActive(false);
        mainMenuCanvas.SetActive(true);
        loginManager.showToast($"Successfully logged in!\nHello, {displayName}!");
    }
}
