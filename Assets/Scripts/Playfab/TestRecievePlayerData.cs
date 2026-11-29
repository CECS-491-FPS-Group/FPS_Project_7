using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using Unity.VisualScripting;
using System.Collections.Generic;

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

    // https://fish-networking.gitbook.io/docs/guides/high-level-overview/terminology/server-client-host
    // todo: check if the machine is running as server (and in testing environments, host).
    // if so, they're the ones that will upload the match instance to playfab for every player
    // maybe create a cloudscript in playfab for sending the whole scoreboard, then the cloud script can update each player's info
    LoginResult login;

    void testCloudScript()
    {
        var request = new ExecuteCloudScriptRequest
        {
            FunctionName = "helloWorld",
            FunctionParameter = new
            {
                inputValue = "Example Input. Hello!"
            }
        };
        PlayFabClientAPI.ExecuteCloudScript(request, testCloudScriptSuccess, OnError);
    }

    void testPlayerDataUpdate()
    {
        var request = new UpdateUserDataRequest
        {
            Data = new Dictionary<string, string>
            {
                { "coolnessLevel", "radical" }
            }
        };

        PlayFabClientAPI.UpdateUserData(request, testPlayerDataUpdateSuccess, OnError);
    }

    void testPlayerDataUpdateSuccess(UpdateUserDataResult result)
    {
        Debug.Log("Successfully updated player data!"); 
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
        if (Input.GetKeyDown(KeyCode.Space))
        {
            testPlayerDataUpdate();
        }
    }
}
