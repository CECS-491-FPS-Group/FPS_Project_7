using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

public class ChatToggle : MonoBehaviour
{
    public GameObject chatPanel;
    public TMP_InputField chatInputField;
    public TMP_Text chatDisplayOutput;

    private bool chatOpen = false;
    private bool refocusInput = false;

    void Start()
    {
        chatPanel.SetActive(false);
        chatDisplayOutput.text = "";

        chatInputField.onSubmit.AddListener(SendMessageToChat);
    }

    void Update()
    {
        if (Keyboard.current == null)
            return;

        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed ||
                         Keyboard.current.rightShiftKey.isPressed;

        // Shift + T opens chat
        if (!chatOpen && shiftHeld &&
            Keyboard.current.tKey.wasPressedThisFrame)
        {
            OpenChat();
        }

        // Escape closes chat
        else if (chatOpen &&
                 Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CloseChat();
        }
    }

    void LateUpdate()
    {
        if (refocusInput && chatOpen)
        {
            refocusInput = false;
            chatInputField.Select();
            chatInputField.ActivateInputField();
        }
    }

    public void OpenChat()
    {
        chatOpen = true;
        chatPanel.SetActive(true);

        chatInputField.Select();
        chatInputField.ActivateInputField();
    }

    public void CloseChat()
    {
        chatOpen = false;
        refocusInput = false;

        chatInputField.DeactivateInputField();
        chatPanel.SetActive(false);
    }

    void SendMessageToChat(string message)
    {
        if (!chatOpen)
            return;

        if (!string.IsNullOrWhiteSpace(message))
        {
            chatDisplayOutput.text += "Player: " + message + "\n";
        }

        chatInputField.text = "";

        // Keep the chat open and ready for another message
        refocusInput = true;
    }

    void OnDestroy()
    {
        if (chatInputField != null)
        {
            chatInputField.onSubmit.RemoveListener(SendMessageToChat);
        }
    }
}