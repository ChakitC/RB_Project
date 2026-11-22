using System;
using NUnit.Framework;

public sealed class ProjectileParryAuthoringTests
{
    [Test] public void Action06TimelineRoundTrip()
    {
        Type.GetType("ProjectileParryChecks, Assembly-CSharp-Editor", true)
            .GetMethod("Timeline").Invoke(null, null);
    }
}
