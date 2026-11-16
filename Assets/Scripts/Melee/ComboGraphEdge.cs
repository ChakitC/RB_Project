using System;
using UnityEngine;

[Serializable]
public sealed class ComboGraphEdge
{
    public const string Start = "$start";
    public string id;
    public string from = Start;
    public string to;
    [Tooltip("Alternative physical buttons, e.g. <Mouse>/leftButton, <Keyboard>/1, <Gamepad>/buttonSouth.")]
    public string[] buttons = Array.Empty<string>();
    [Tooltip("Editor-only layout points along this connection, in graph coordinates.")]
    public Vector2[] reroutePoints = Array.Empty<Vector2>();
}
