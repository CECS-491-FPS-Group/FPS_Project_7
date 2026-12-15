using System;

internal static class DisconnectNoticeChecks
{
    private static int _passed;
    private static void Check(bool value, string name)
    {
        if (!value) throw new Exception(name);
        _passed++;
    }
    public static void Main()
    {
        const string lost = "Connection to the server was lost.";
        var state = new DisconnectNoticeState();
        Check(state.Message == null && !state.Recovering, "initial quiet state");
        Check(!state.BeginRecovery(false), "failed join is not established loss");
        state.ReceiveReason(DisconnectNoticeState.Integrity);
        state.Authenticate();
        Check(state.BeginRecovery(false), "established loss recovers");
        Check(state.Message == lost, "unauthenticated reason ignored");
        Check(!state.BeginRecovery(false), "duplicate stop suppressed");
        state.ReceiveReason(DisconnectNoticeState.Movement);
        Check(state.Message == lost, "late reason ignored");
        state.CompleteRecovery();
        Check(state.Message != null, "reason survives local scene recovery");
        state.Dismiss();
        Check(state.Message == null, "dismiss clears reason");
        state.BeginAttempt(); state.Authenticate(); state.ReceiveReason(DisconnectNoticeState.Integrity);
        Check(state.BeginRecovery(false), "new connection can recover");
        Check(state.Message == "Disconnected because game file verification failed. Please restore the original game files and try again.", "static exact message");
        state.CompleteRecovery(); state.BeginAttempt();
        Check(state.Message == null && !state.Connected, "new attempt clears old message");
        state.Authenticate(); state.ReceiveReason(255); state.BeginRecovery(false);
        Check(state.Message == lost, "unknown reason falls back");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        state.ReceiveReason(DisconnectNoticeState.Movement); state.BeginRecovery(false);
        Check(state.Message == "Disconnected because your movement exceeded the server's allowed limits.", "dynamic exact message");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        Check(state.BeginRecovery(false) && state.Message == lost, "ordinary loss after enforcement has no stale reason");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        state.ReceiveReason(DisconnectNoticeState.MapSync);
        Check(state.BeginRecovery(false), "map synchronization failure recovers");
        Check(state.Message == "Could not synchronize the match map. Check that everyone is using the same build and try again.", "map sync has its own reason");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        Check(state.BeginRecovery(false) && state.Message == lost, "map notice does not survive a new session");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        state.ReceiveReason(0); state.BeginRecovery(false);
        Check(state.Message == lost, "empty reason never implies enforcement");
        state.CompleteRecovery(); state.BeginAttempt(); state.Authenticate();
        state.ReceiveReason(DisconnectNoticeState.Integrity);
        Check(state.BeginRecovery(true), "intentional return recovers once");
        Check(state.Message == null, "intentional return never displays kick");
        Check(!state.BeginRecovery(false), "intentional callback cannot create second recovery");
        state.CompleteRecovery();
        Check(state.BeginRecovery(true), "offline intentional return allowed");
        Check(state.Message == null, "offline return quiet");
        Console.WriteLine("Passed " + _passed + " disconnect notice checks.");
    }
}
