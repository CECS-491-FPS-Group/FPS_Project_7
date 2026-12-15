using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using System.Collections;
using TMPro;

public class PlayfabLoginManager : MonoBehaviour
{
    public static PlayfabLoginManager Instance { get; private set; }
    public GameObject loginToast;
    // Runtime-only. Never serialize credentials into a prefab or a network message.
    public LoginResult login { get; private set; }
    public bool loggedIn => login != null;
    public string username => login?.InfoResultPayload?.PlayerProfile?.DisplayName;
    internal event System.Action DisplayNameAvailable;
    private int _loginAttempt;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Unused custom-ID experiment. The active menu requires email login.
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
        login = result;
        showLoginToast("DefaultUser");
    }

    void OnError(PlayFabError error)
    {
        Debug.Log("Error when logging in!");
        Debug.Log(error.GenerateErrorReport());
        showToast("Error when attempting request!");
        showToast(error.GenerateErrorReport());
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
        if (this == null) return;
        showToast("Account successfully created!\nPlease login using your new account info");
    }

    void OnRegisterError(PlayFabError error)
    {
        if (this == null) return;
        showToast("Error when registering!\nDoes this account already exist?");
        OnError(error);
    }

    // these functions handle logging into an already existing account
    public void LoginEmail(string email, string password, AccountLoginRegister loginManager)
    {
        var request = new LoginWithEmailAddressRequest
        {
            Email = email,
            Password = password,
            InfoRequestParameters = new GetPlayerCombinedInfoRequestParams {
                GetPlayerProfile = true
            }
        };
        // Keep the current account if a switch fails or the player backs out.
        // Only a successful response for the latest active prompt replaces it.
        int attempt = ++_loginAttempt;
        PlayFabClientAPI.LoginWithEmailAddress(request,
            result => OnLoginSuccess(result, loginManager, attempt),
            error => OnLoginError(error, loginManager, attempt));
    }

    void OnLoginSuccess(LoginResult result, AccountLoginRegister menu, int attempt)
    {
        if (this == null || attempt != _loginAttempt || result == null || menu == null || !menu.isActiveAndEnabled) return;
        // The SDK attaches the original email/password request to the result.
        result.Request = null;
        login = result;
        loggedIn = true;
        username = login.InfoResultPayload.PlayerProfile.DisplayName;
        manager.OnSuccessfulLogin(username);
    }

    // A new account can authenticate before its public profile is available.
    // Keep this lookup local, bounded, and tied to that specific login.
    private IEnumerator RequestMissingProfile(LoginResult account)
    {
        foreach (int delay in new[] { 1, 4, 10 })
        {
            yield return new WaitForSecondsRealtime(delay);
            if (login != account || !string.IsNullOrWhiteSpace(username) ||
                account.AuthenticationContext?.IsClientLoggedIn() != true) yield break;

            var request = new GetPlayerProfileRequest
            {
                AuthenticationContext = account.AuthenticationContext,
                PlayFabId = account.PlayFabId,
                ProfileConstraints = new PlayerProfileViewConstraints { ShowDisplayName = true }
            };
            bool pending = true;
            PlayFabClientAPI.GetPlayerProfile(request, result =>
            {
                pending = false;
                ApplyProfile(account, result?.PlayerProfile);
            }, error => pending = false);
            while (pending && login == account) yield return null;
        }
    }

    private void ApplyProfile(LoginResult account, PlayerProfileModel profile)
    {
        if (this == null || account == null || login != account || !string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(profile?.DisplayName)) return;
        if (!string.IsNullOrEmpty(profile.PlayerId) && profile.PlayerId != account.PlayFabId) return;
        login.InfoResultPayload ??= new GetPlayerCombinedInfoResultPayload();
        login.InfoResultPayload.PlayerProfile = profile;
        DisplayNameAvailable?.Invoke();
    }

    void OnLoginError(PlayFabError error, AccountLoginRegister menu, int attempt)
    {
        if (this == null || attempt != _loginAttempt || menu == null || !menu.isActiveAndEnabled) return;
        showToast("Error when Logging in!");
        OnError(error);
    }

    public void ChangeDisplayName(string newDisplayName)
    {
        var request = new UpdateUserTitleDisplayNameRequest
        {
            DisplayName = newDisplayName
        };
        PlayFabClientAPI.UpdateUserTitleDisplayName(request, OnDisplayNameChangeSuccess, OnError);
    }

    void OnDisplayNameChangeSuccess(UpdateUserTitleDisplayNameResult result)
    {
        showToast("Successfully changed display name!");
        username = result.DisplayName;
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
        Debug.Log("PlayFab match result request completed.");
    }

    void showLoginToast(string uname)
    {
        GameObject mainMenuCanvas = GameObject.Find("MainMenuCanvas");
        GameObject toastInstance = Instantiate(loginToast, mainMenuCanvas.transform);
        toastInstance.GetComponent<TextMeshProUGUI>().text = "Successfully logged into Playfab\nHello, " + uname + "!";
        Destroy(toastInstance, 3.0f);
    }

    public void showToast(string displayMessage)
    {
        GameObject mainMenuCanvas = GameObject.Find("MainCanvas");
        if (mainMenuCanvas == null) return;
        // find first active child of the main canvas (current active menu)
        Transform firstActiveChild = null;
        for (int i = 0; i < mainMenuCanvas.transform.childCount; i++)
        {
            if(mainMenuCanvas.transform.GetChild(i).gameObject.activeSelf == true)
            {
                firstActiveChild = mainMenuCanvas.transform.GetChild(i);
            }   
        }
        if (firstActiveChild == null)
            return;
        
        GameObject toastInstance = Instantiate(loginToast, firstActiveChild);
        var text = toastInstance.GetComponent<TextMeshProUGUI>();
        text.richText = false;
        text.parseCtrlCharacters = false;
        text.text = displayMessage;
        Destroy(toastInstance, 3.0f);
    }
}
