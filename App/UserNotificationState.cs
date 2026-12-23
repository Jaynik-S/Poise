using System.Runtime.InteropServices;

namespace Poise;

internal enum QueryUserNotificationState
{
    NotPresent = 1,
    Busy = 2,
    RunningD3dFullScreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7
}

internal static class UserNotificationState
{
    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QueryUserNotificationState state);

    internal static bool ShouldSuppress(QueryUserNotificationState state) => state is
        QueryUserNotificationState.Busy or
        QueryUserNotificationState.RunningD3dFullScreen or
        QueryUserNotificationState.PresentationMode or
        QueryUserNotificationState.QuietTime;

    internal static bool IsSuppressed()
    {
        try
        {
            return SHQueryUserNotificationState(out var state) == 0 && ShouldSuppress(state);
        }
        catch
        {
            return false;
        }
    }
}
