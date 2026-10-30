using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using Unity.VisualScripting;

public class TestRecievePlayerData : MonoBehaviour
{
    // TODO: at end of game, have the server call a function in here. That function gets the match scoreboard (singleton) and gets a snapshot of the scoreboard
    // will probably need to make the snapshot function public, or create a new public version to return a simple list
    // or just pass in _scores in the function call
    // the server will need to recieve all players' playfab authentication in order to update each of their individual playerdata
    // the LoginResult has most of the required data

    // https://learn.microsoft.com/en-us/rest/api/playfab/client/authentication/login-with-playfab?view=playfab-rest#loginresult
    // https://learn.microsoft.com/en-us/rest/api/playfab/cloudscript/server-side-cloud-script/execute-function?view=playfab-rest
    // loginresult contains the entitykey, which can be passed in a request to run the cloudscript function to execute that function on the player. 

    LoginResult login;

    void testCloudScript()
    {
        var request = new ExecuteCloudScriptRequest
        {
            FunctionName = "helloWorld",
            FunctionParameter = new
            {
                // these dumbasses at microsoft fucked up a null check
                inputValue = "hey man the food truck's here we gotta go\nyea lemme just bang out this example function real quick"
            }
        };
        PlayFabClientAPI.ExecuteCloudScript(request, testCloudScriptSuccess, OnError);
    }

    void testCloudScriptSuccess(ExecuteCloudScriptResult result)
    {
        Debug.Log(result.FunctionName);
        Debug.Log(result.FunctionResult);
    }
    void Login()
    {
        var request = new LoginWithCustomIDRequest
        {
            CustomId = SystemInfo.deviceUniqueIdentifier,
            CreateAccount = true
        };
        PlayFabClientAPI.LoginWithCustomID(request, OnSuccess, OnError);
    }

    void OnSuccess(LoginResult result)
    {
        Debug.Log("Logged in! Hello user " + result.PlayFabId);
        Debug.Log("Your entity key is: " + result.EntityToken.EntityToken);
        login = result;
        testCloudScript();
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

    // Update is called once per frame
    void Update()
    {
        
    }
}
