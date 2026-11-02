using UnityEngine;

/// <summary>Collision settings supplied by the behaviour requesting displacement.</summary>
public struct CharacterMovementSettings
{
    public int CollisionMask;
    public float Padding;
    public QueryTriggerInteraction Triggers;
    public bool Slide;
    public int IgnoreLayers;
    public Collider FallbackBody;
    public bool AllowAgentShape;
    public bool PushCharacters;
    public int CharacterPushLayers;

    public static CharacterMovementSettings Default => new CharacterMovementSettings
    {
        CollisionMask = ~0,
        Padding = 0.02f,
        CharacterPushLayers = ~0,
        Triggers = QueryTriggerInteraction.Ignore
    };
}
