using Android.Content;
using Android.Provider;

namespace LageBuch.App.Android.Services;

/// <summary>
/// Android's "Animationen entfernen", for people whom motion makes ill (#1061). Avalonia does not
/// read it. The setting is the animator duration scale at zero; reading it needs no permission.
/// </summary>
internal static class AndroidMotion
{
    public static bool IsRemoved(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 1 where the device has never set it. ValueAnimator.AreAnimatorsEnabled says the same from API 26; minSdk is 24.
        return Settings.Global.GetFloat(context.ContentResolver, Settings.Global.AnimatorDurationScale, 1f) <= 0f;
    }
}
