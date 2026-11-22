#if UNITY_EDITOR
using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("")]
internal sealed class SkillVfxPlaybackPreview : MonoBehaviour
{
    internal SkillVfxAuthoringEntry Owner { get; set; }
}
#endif
