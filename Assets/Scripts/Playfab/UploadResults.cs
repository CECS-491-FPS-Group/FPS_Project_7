using UnityEngine;
using PlayFab;
using PlayFab.ClientModels;
using Unity.VisualScripting;
using System.Collections.Generic;

public class UploadResults : MonoBehaviour
{
    // TODO: when the game ends, receive a JSON version of the scoreboard, then send it to a cloudscript function for processing
    // LoginResult login;

    // void testCloudScript()
    // {
    //     var request = new ExecuteCloudScriptRequest
    //     {
    //         FunctionName = "helloWorld",
    //         FunctionParameter = new
    //         {
    //             inputValue = "Example Input. Hello!"
    //         }
    //     };
    //     PlayFabClientAPI.ExecuteCloudScript(request, testCloudScriptSuccess, OnError);
    // }

    // void testPlayerDataUpdate()
    // {
    //     var request = new UpdateUserDataRequest
    //     {
    //         Data = new Dictionary<string, string>
    //         {
    //             { "coolnessLevel", "radical" }
    //         }
    //     };

    //     PlayFabClientAPI.UpdateUserData(request, testPlayerDataUpdateSuccess, OnError);
    // }

    // void testPlayerDataUpdateSuccess(UpdateUserDataResult result)
    // {
    //     Debug.Log("Successfully updated player data!"); 
    // }

    // void testCloudScriptSuccess(ExecuteCloudScriptResult result)
    // {
    //     Debug.Log(result.FunctionName);
    //     Debug.Log(result.FunctionResult);
    // }
    // void Login()
    // {
    //     var request = new LoginWithCustomIDRequest
    //     {
    //         CustomId = SystemInfo.deviceUniqueIdentifier,
    //         CreateAccount = true
    //     };
    //     PlayFabClientAPI.LoginWithCustomID(request, OnSuccess, OnError);
    // }

    // void OnSuccess(LoginResult result)
    // {
    //     Debug.Log("Logged in! Hello user " + result.PlayFabId);
    //     Debug.Log("Your entity key is: " + result.EntityToken.EntityToken);
    //     login = result;
    //     testCloudScript();
    // }

    // void OnError(PlayFabError error)
    // {
    //     Debug.Log("Error when logging in!");
    //     Debug.Log(error.GenerateErrorReport());
    // }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // Login();
    }

    // Update is called once per frame
    void Update()
    {
        // if (Input.GetKeyDown(KeyCode.Space))
        // {
        //     testPlayerDataUpdate();
        // }
    }
}
