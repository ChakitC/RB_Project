using System;
using System.Collections;
using System.Reflection;
using UnityEngine.TestTools;

public sealed class ItemIconPlayModeTests
{
    [UnityTest]
    public IEnumerator TransparentHostStillReceivesGraphicRaycasts()
    {
        var type = Type.GetType("InventoryRarityFrameTests, Assembly-CSharp-Editor", true);
        try
        {
            return (IEnumerator)type.GetMethod(nameof(TransparentHostStillReceivesGraphicRaycasts))
                .Invoke(Activator.CreateInstance(type), null);
        }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
}
