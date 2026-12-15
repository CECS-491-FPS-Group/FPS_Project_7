using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AccountRegister : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    TMP_InputField emailField;
    TMP_InputField passwordField;
    TMP_InputField displayNameField;
    void Start()
    {
        emailField = GameObject.Find("RegisterEmailInput").GetComponent<TMP_InputField>();
        passwordField = GameObject.Find("RegisterPasswordInput").GetComponent<TMP_InputField>();
        displayNameField = GameObject.Find("DisplayNameInput").GetComponent<TMP_InputField>();

        GameObject.Find("CreateAccountButton").GetComponent<Button>().onClick.AddListener(OnRegisterPress);
    }

    void OnRegisterPress()
    {
        PlayfabLoginManager.Instance.RegisterEmail(emailField.text, passwordField.text, displayNameField.text);
    }
}
