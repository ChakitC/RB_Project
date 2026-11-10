using UnityEditor;
using bl4st.TimeScaleToolbar;

// The toolbar is in its own Editor assembly and cannot reference Assembly-CSharp.
[InitializeOnLoad]
public static class GameplayTimeScaleToolbarBridge
{
    static GameplayTimeScaleToolbarBridge()
    {
        TimeScaleToolbar.IsTimeScaleControlledExternally =
            () => GlobalTimeScaleManager.HasActiveTimeScaleOverride;
    }
}
