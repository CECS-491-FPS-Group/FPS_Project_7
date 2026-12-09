using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using Unity.VisualScripting;
using System.Collections.Generic;
using TMPro;

public class PlayfabLoginManager : MonoBehaviour
{
    public LoginResult login;
    public GameObject loginToast;
    public string username;
    public bool loggedIn = false;

    // called on start, currently logs the player in with their device's unique identifier.
    // good for initial login, but doesn't create a proper account. 
    void Login()
    {
        var request = new LoginWithCustomIDRequest
        {
            CustomId = SystemInfo.deviceUniqueIdentifier,
            CreateAccount = true
        };
        PlayFabClientAPI.LoginWithCustomID(request, OnCustomIdLoginSuccess, OnError);
    }

    // if the user logs in with a custom ID, they don't have a username.
    // they'll set one when creating their actual account info.
    void OnCustomIdLoginSuccess(LoginResult result)
    {
        Debug.Log("Logged in! Hello user " + result.PlayFabId);
        login = result;
        loggedIn = true;
        showLoginToast("DefaultUser");
    }

    void OnError(PlayFabError error)
    {
        Debug.Log("Error when logging in!");
        Debug.Log(error.GenerateErrorReport());
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Login();
    }

    public void UploadMatchResult(string matchScoreboardJson)
    {
        var request = new ExecuteCloudScriptRequest
        {
            FunctionName = "updatePlayerMatchHistory",
            FunctionParameter = new
            {
                inputValue = matchScoreboardJson
            }
        };
        PlayFabClientAPI.ExecuteCloudScript(request, UploadMatchResultSuccess, OnError);
        return;
    }

    void UploadMatchResultSuccess(ExecuteCloudScriptResult result)
    {
        Debug.Log(result.FunctionName);
        Debug.Log(result.FunctionResult);
    }

    void showLoginToast(string uname)
    {
        GameObject mainMenuCanvas = GameObject.Find("MainMenuCanvas");
        GameObject toastInstance = Instantiate(loginToast, mainMenuCanvas.transform);
        toastInstance.GetComponent<TextMeshProUGUI>().text = "Successfully logged into Playfab\nHello, " + uname + "!";
        Destroy(toastInstance, 3.0f);
    }
}
