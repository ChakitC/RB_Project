#if UNITY_EDITOR
public interface IPlayerParryTimelineSource
{
    bool PlayerParryEnabled { get; }
    void SetPlayerParryEnabled(bool enabled);
}
#endif
