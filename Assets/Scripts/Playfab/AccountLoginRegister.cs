using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AccountLoginRegister : MonoBehaviour
{
    public GameObject mainMenuCanvas;
    TMP_InputField emailField;
    TMP_InputField passwordField;

    void Start()
    {
        // The entry and Account prompts have identically named controls.
        transform.Find("LoginButton").GetComponent<Button>().onClick.AddListener(OnLoginPress);
        emailField = transform.Find("EmailInput").GetComponent<TMP_InputField>();
        passwordField = transform.Find("PasswordInput").GetComponent<TMP_InputField>();
        if (mainMenuCanvas == null)
            mainMenuCanvas = transform.parent.parent.Find("MainMenuCanvas").gameObject;
    }
    
    void OnLoginPress()
    {
        PlayfabLoginManager.Instance.LoginEmail(emailField.text, passwordField.text, this);
    }

    public void OnSuccessfulLogin(string displayName)
    {
        transform.parent.gameObject.SetActive(false);
        mainMenuCanvas.SetActive(true);
        PlayfabLoginManager.Instance.showToast(string.IsNullOrWhiteSpace(displayName)
            ? "Successfully logged in!" : $"Successfully logged in!\nHello, {displayName}!");
    }
}
