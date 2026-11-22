using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal static class WeaponRecoilBaker
{
    [MenuItem("Assets/Animation/Bake weapon recoil", true)]
    static bool CanBake() => Selection.activeObject is CharacterStats;

    [MenuItem("Assets/Animation/Bake weapon recoil")]
    static void BakeSelected() => Bake((CharacterStats)Selection.activeObject);

    public static void Bake(CharacterStats character)
    {
        var profile = character.animProfile;
        string path = AssetDatabase.GetAssetPath(character.CharacterPrefab);
        var model = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var map = model.GetComponentInChildren<ThirdPersonAimBoneMap>(true);
            if (!map || !map.rightMount && !map.leftMount)
                throw new InvalidOperationException($"Assign weapon mounts on {model.name} before baking recoil.");
            var entries = new List<WeaponRecoilSample>();
            foreach (var clip in new[] { profile.shootPulse?.Clip, profile.shootHoldLoop?.Clip })
            {
                if (!clip || entries.Exists(entry => entry.clip == clip)) continue;
                int count = Mathf.Max(2, Mathf.CeilToInt(clip.length * Mathf.Max(60f, clip.frameRate)) + 1);
                var entry = new WeaponRecoilSample
                {
                    clip = clip,
                    right = map.rightMount ? new Quaternion[count] : null,
                    left = map.leftMount ? new Quaternion[count] : null
                };
                Transform firingMount = map.rightMount;
                if (map.rightFiringHand)
                {
                    // Sample the actual hand-relative path in the firing clip on the gameplay rig.
                    string handPath = AnimationUtility.CalculateTransformPath(map.rightFiringHand, map.transform);
                    string mountPath = handPath + "/" + map.rightMount.name;
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(clip));
                    var authored = source ? source.transform.Find(mountPath) : null;
                    if (!authored || !map.Spine || map.primaryChain[0].transform != map.Spine)
                        throw new InvalidOperationException($"Check firing grip {mountPath} and the first spine bone for {clip.name}.");
                    firingMount = new GameObject(map.rightMount.name).transform;
                    firingMount.SetParent(map.rightFiringHand, false);
                    firingMount.SetLocalPositionAndRotation(authored.localPosition, authored.localRotation);
                    firingMount.localScale = authored.localScale;
                    entry.rightGrip = new WeaponRecoilSample.GripPose[count];
                }
                Quaternion rightRest = Quaternion.identity, leftRest = Quaternion.identity;
                for (int i = 0; i < count; i++)
                {
                    clip.SampleAnimation(map.gameObject, clip.length * i / (count - 1));
                    Record(firingMount, entry.right, i, ref rightRest);
                    Record(map.leftMount, entry.left, i, ref leftRest);
                    if (map.rightFiringHand)
                        entry.rightGrip[i] = new WeaponRecoilSample.GripPose
                        {
                            spineInRig = Quaternion.Inverse(map.transform.rotation) * map.Spine.rotation,
                            positionInHand = firingMount.localPosition,
                            rotationInHand = firingMount.localRotation
                        };
                }
                if (firingMount != map.rightMount) UnityEngine.Object.DestroyImmediate(firingMount.gameObject);
                entries.Add(entry);
            }
            Undo.RecordObject(profile, "Bake weapon recoil");
            profile.firingRecoil = entries.ToArray();
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }
        finally { PrefabUtility.UnloadPrefabContents(model); }

        void Record(Transform mount, Quaternion[] samples, int i, ref Quaternion rest)
        {
            if (!mount) return;
            Quaternion rotation = Quaternion.Inverse(model.transform.rotation) * mount.rotation;
            if (i == 0) rest = rotation;
            samples[i] = Quaternion.Inverse(rest) * rotation;
        }
    }
}
