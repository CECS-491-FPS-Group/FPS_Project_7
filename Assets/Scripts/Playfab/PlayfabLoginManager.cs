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
    void LoginCustomId()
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

    // these 3 functions handle creating a new account with an email and password
    public void RegisterEmail(string email, string password, string displayName)
    {
        var request = new RegisterPlayFabUserRequest{
            Email = email,
            Password = password,
            DisplayName = displayName,
            RequireBothUsernameAndEmail = false
        };
        PlayFabClientAPI.RegisterPlayFabUser(request, OnRegisterSuccess, OnRegisterError);
    }

    void OnRegisterSuccess(RegisterPlayFabUserResult result)
    {
        showToast("Account successfully created!\nPlease login using your new account info");
    }

    void OnRegisterError(PlayFabError error)
    {
        showToast("Error when registering!\nDoes this account already exist?");
        Debug.Log("Error when registering!");
        Debug.Log(error.GenerateErrorReport());
    }

    // these functions handle logging into an already existing account
    public void LoginEmail(string email, string password)
    {
        var request = new LoginWithEmailAddressRequest
        {
            Email = email,
            Password = password,
            InfoRequestParameters = new GetPlayerCombinedInfoRequestParams {
                GetPlayerProfile = true
            }
        };
        PlayFabClientAPI.LoginWithEmailAddress(request, OnLoginSuccess, OnLoginError);
    }

    void OnLoginSuccess(LoginResult result)
    {
        login = result;
        loggedIn = true;
        showToast($"Successfully logged in! Hello {login.InfoResultPayload.PlayerProfile.DisplayName}!");
    }

    void OnLoginError(PlayFabError error)
    {
        showToast("Error when Logging in!");
        Debug.Log("Error when Logging in!");
        Debug.Log(error.GenerateErrorReport());
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // LoginCustomId();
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

    void showToast(string displayMessage)
    {
        // the aforementioned major issue: only works on account canvas
        // todo: find the current active canvas instead of specifying one
        // maybe add a parent canvas to draw onto that works on every menu?
        GameObject mainMenuCanvas = GameObject.Find("AccountMenuCanvas");
        GameObject toastInstance = Instantiate(loginToast, mainMenuCanvas.transform);
        toastInstance.GetComponent<TextMeshProUGUI>().text = displayMessage;
        Destroy(toastInstance, 3.0f);
    }
}
