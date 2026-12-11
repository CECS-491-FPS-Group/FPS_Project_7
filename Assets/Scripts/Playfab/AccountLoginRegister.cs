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

    TextMeshProUGUI emailField;
    TextMeshProUGUI passwordField;
    TextMeshProUGUI displayNameField;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        GameObject.Find("CreateAccountButton").GetComponent<Button>().onClick.AddListener(OnCreateAccountPress);
        GameObject.Find("LoginButton").GetComponent<Button>().onClick.AddListener(OnLoginPress);

        // oh good heavens
        emailField = GameObject.Find("EmailInput").transform.GetChild(0).Find("Text").GameObject().GetComponent<TextMeshProUGUI>();
        passwordField = GameObject.Find("PasswordInput").transform.GetChild(0).Find("Text").GameObject().GetComponent<TextMeshProUGUI>();
        displayNameField = GameObject.Find("DisplayNameInput").transform.GetChild(0).Find("Text").GameObject().GetComponent<TextMeshProUGUI>();
    }

    void OnCreateAccountPress()
    {
        GameObject.Find("PlayfabLoginManager(Clone)")
        .GetComponent<PlayfabLoginManager>()
        .RegisterEmail(emailField.text, passwordField.text, displayNameField.text);
    }

    void OnLoginPress()
    {
        GameObject.Find("PlayfabLoginManager(Clone)")
        .GetComponent<PlayfabLoginManager>()
        .LoginEmail(emailField.text, passwordField.text);
    }
}
