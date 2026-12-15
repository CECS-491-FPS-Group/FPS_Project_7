using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using System.Collections;
using TMPro;
using System.Collections.Generic;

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
    public int experience;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        getPlayerExperience();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // Unused custom-ID experiment.
    void LoginCustomId()
    {
        var request = new LoginWithCustomIDRequest
        {
            CustomId = SystemInfo.deviceUniqueIdentifier,
            CreateAccount = true
        };

        PlayFabClientAPI.LoginWithCustomID(
            request,
            OnCustomIdLoginSuccess,
            OnError
        );
    }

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

    // Register a new account
    public void RegisterEmail(string email, string password, string displayName)
    {
        var request = new RegisterPlayFabUserRequest
        {
            Email = email,
            Password = password,
            DisplayName = displayName,
            RequireBothUsernameAndEmail = false
        };

        PlayFabClientAPI.RegisterPlayFabUser(
            request,
            OnRegisterSuccess,
            OnRegisterError
        );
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

    // Login to an existing account
    public void LoginEmail(string email, string password, AccountLoginRegister loginManager)
    {
        var request = new LoginWithEmailAddressRequest
        {
            Email = email,
            Password = password,
            InfoRequestParameters = new GetPlayerCombinedInfoRequestParams
            {
                GetPlayerProfile = true
            }
        };

        int attempt = ++_loginAttempt;

        PlayFabClientAPI.LoginWithEmailAddress(
            request,
            result => OnLoginSuccess(result, loginManager, attempt),
            error => OnLoginError(error, loginManager, attempt)
        );
    }

    // Successful login
    void OnLoginSuccess(LoginResult result, AccountLoginRegister menu, int attempt)
    {
        if (this == null || attempt != _loginAttempt ||
            result == null || menu == null ||
            !menu.isActiveAndEnabled)
        {
            return;
        }

        // Remove the original request containing credentials
        result.Request = null;
        login = result;

        menu.OnSuccessfulLogin(username);

        // Request the profile if the display name is missing
        if (string.IsNullOrWhiteSpace(username))
        {
            StartCoroutine(RequestMissingProfile(result));
        }
    }

    // Retrieve a missing player profile
    private IEnumerator RequestMissingProfile(LoginResult account)
    {
        foreach (int delay in new[] { 1, 4, 10 })
        {
            yield return new WaitForSecondsRealtime(delay);

            if (login != account ||
                !string.IsNullOrWhiteSpace(username) ||
                account.AuthenticationContext?.IsClientLoggedIn() != true)
            {
                yield break;
            }

            var request = new GetPlayerProfileRequest
            {
                AuthenticationContext = account.AuthenticationContext,
                PlayFabId = account.PlayFabId,
                ProfileConstraints = new PlayerProfileViewConstraints
                {
                    ShowDisplayName = true
                }
            };

            bool pending = true;

            PlayFabClientAPI.GetPlayerProfile(
                request,
                result =>
                {
                    pending = false;
                    ApplyProfile(account, result?.PlayerProfile);
                },
                error => pending = false
            );

            while (pending && login == account)
            {
                yield return null;
            }
        }
    }

    private void ApplyProfile(LoginResult account, PlayerProfileModel profile)
    {
        if (this == null || account == null ||
            login != account ||
            !string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(profile?.DisplayName))
        {
            return;
        }

        if (!string.IsNullOrEmpty(profile.PlayerId) &&
            profile.PlayerId != account.PlayFabId)
        {
            return;
        }

        login.InfoResultPayload ??= new GetPlayerCombinedInfoResultPayload();
        login.InfoResultPayload.PlayerProfile = profile;

        DisplayNameAvailable?.Invoke();
    }

    void OnLoginError(PlayFabError error, AccountLoginRegister menu, int attempt)
    {
        if (this == null || attempt != _loginAttempt ||
            menu == null || !menu.isActiveAndEnabled)
        {
            return;
        }

        showToast("Error when Logging in!");
        OnError(error);
    }

    // Change player display name
    public void ChangeDisplayName(string newDisplayName)
    {
        var request = new UpdateUserTitleDisplayNameRequest
        {
            DisplayName = newDisplayName
        };

        PlayFabClientAPI.UpdateUserTitleDisplayName(
            request,
            OnDisplayNameChangeSuccess,
            OnError
        );
    }

    void OnDisplayNameChangeSuccess(UpdateUserTitleDisplayNameResult result)
    {
        if (login == null || result == null) return;

        login.InfoResultPayload ??= new GetPlayerCombinedInfoResultPayload();
        login.InfoResultPayload.PlayerProfile ??= new PlayerProfileModel();

        login.InfoResultPayload.PlayerProfile.DisplayName = result.DisplayName;

        DisplayNameAvailable?.Invoke();

        showToast("Successfully changed display name!");
    }

    // Upload match results
    public void UploadMatchResult(int expToAdd)
    {
        // var request = new ExecuteCloudScriptRequest
        // {
        //     FunctionName = "updatePlayerMatchHistory",
        //     FunctionParameter = new
        //     {
        //         inputValue = matchScoreboardJson
        //     }
        // };

        // PlayFabClientAPI.ExecuteCloudScript(
        //     request,
        //     UploadMatchResultSuccess,
        //     OnError
        // );
        getPlayerExperience();
        int previousExperienceValue = experience;
        var properties = new UpdateProperty
        {
            Name = "experience",
            Value = (previousExperienceValue + expToAdd).ToString()
        };
        var request = new UpdatePlayerCustomPropertiesRequest
        {
            Properties = new List<UpdateProperty>{properties}
        };
        PlayFabClientAPI.UpdatePlayerCustomProperties(request, UploadMatchResultSuccess, OnError);
        
    }

    public void getPlayerExperience()
    {
        var propertyRequest = new GetPlayerCustomPropertyRequest
        {
            PropertyName = "experience"
        };
        PlayFabClientAPI.GetPlayerCustomProperty(propertyRequest, (GetPlayerCustomPropertyResult result) =>
        {
            experience = (int)result.Property.Value;
        },
        // if the player doesn't have the experience property yet, set it to 0
        // not a great way to handle this ngl
        (PlayFabError error) => {experience = 0;});
    }

    void UploadMatchResultSuccess(UpdatePlayerCustomPropertiesResult result)
    {
        Debug.Log("PlayFab match result request completed.");
    }

    // Display successful login message
    void showLoginToast(string uname)
    {
        GameObject mainMenuCanvas = GameObject.Find("MainMenuCanvas");

        if (mainMenuCanvas == null || loginToast == null)
            return;

        GameObject toastInstance = Instantiate(
            loginToast,
            mainMenuCanvas.transform
        );

        toastInstance.GetComponent<TextMeshProUGUI>().text =
            "Successfully logged into Playfab\nHello, " + uname + "!";

        Destroy(toastInstance, 3.0f);
    }

    // Display general notification
    public void showToast(string displayMessage)
    {
        GameObject mainMenuCanvas = GameObject.Find("MainCanvas");

        if (mainMenuCanvas == null || loginToast == null)
            return;

        Transform firstActiveChild = null;

        for (int i = 0; i < mainMenuCanvas.transform.childCount; i++)
        {
            if (mainMenuCanvas.transform.GetChild(i).gameObject.activeSelf)
            {
                firstActiveChild = mainMenuCanvas.transform.GetChild(i);
            }
        }

        if (firstActiveChild == null)
            return;

        GameObject toastInstance = Instantiate(
            loginToast,
            firstActiveChild
        );

        var text = toastInstance.GetComponent<TextMeshProUGUI>();

        text.richText = false;
        text.parseCtrlCharacters = false;
        text.text = displayMessage;

        Destroy(toastInstance, 3.0f);
    }
}