// Local presentation state. Reason codes are sent only by the server, never free text.
internal sealed class DisconnectNoticeState
{
    internal const byte Integrity = 1, Movement = 2, MapSync = 3;
    internal bool Connected { get; private set; }
    internal bool Recovering { get; private set; }
    private byte _reason;
    private bool _show;
    internal string Message => !_show ? null : _reason == Integrity
        ? "Disconnected because game file verification failed. Please restore the original game files and try again."
        : _reason == Movement ? "Disconnected because your movement exceeded the server's allowed limits."
        : _reason == MapSync ? "Could not synchronize the match map. Check that everyone is using the same build and try again."
        : "Connection to the server was lost.";

    internal void BeginAttempt() { Connected = false; Dismiss(); }
    internal void Authenticate() { Connected = true; }
    internal void ReceiveReason(byte reason)
    {
        if (Connected && !Recovering && (reason == Integrity || reason == Movement || reason == MapSync)) _reason = reason;
    }
    internal bool BeginRecovery(bool intentional)
    {
        if (Recovering || (!Connected && !intentional)) return false;
        Recovering = true;
        Connected = false;
        _show = !intentional;
        if (intentional) _reason = 0;
        return true;
    }
    internal void CompleteRecovery() { Recovering = false; }
    internal void Dismiss() { _show = false; _reason = 0; }
}
