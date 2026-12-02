using System;
using System.Collections.Generic;
using System.IO;
using LibMMD.Motion;
using UnityEditor;
using UnityEngine;

public static class MmdFractionalFrameTests
{
    static void Near(float actual, float expected, string label)
    {
        if (Math.Abs(actual - expected) > .001f)
            throw new Exception(label + ": " + actual + " != " + expected);
    }
    public static void Run()
    {
        try
        {
            // Every-frame keys reversing direction expose choosing the previous
            // interval: extrapolation cannot accidentally match the next interval.
            var motion = new MmdMotion();
            var bones = new List<KeyValuePair<int, BoneKeyframe>>();
            var morphs = new List<KeyValuePair<int, MorphKeyframe>>();
            for (var i = 0; i < 4; i++)
            {
                var value = i % 2 == 0 ? 0f : 1f;
                bones.Add(new KeyValuePair<int, BoneKeyframe>(i, new BoneKeyframe {
                    Translation = new Vector3(value * 10, 0, 0), Rotation = Quaternion.Euler(0, value * 90, 0),
                    XInterpolator = new Interpolator(), YInterpolator = new Interpolator(),
                    ZInterpolator = new Interpolator(), RInterpolator = new Interpolator()
                }));
                morphs.Add(new KeyValuePair<int, MorphKeyframe>(i, new MorphKeyframe {
                    Weight = value, WInterpolator = new Interpolator()
                }));
            }
            motion.BoneMotions["test"] = bones; motion.MorphMotions["test"] = morphs;
            foreach (var frame in new[] { -.5, 0, .25, .5, .75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4 })
            {
                var clamped = Math.Max(0, Math.Min(3, frame));
                var left = Math.Min(2, (int)clamped); var weight = (float)(clamped-left);
                var expected = Mathf.Lerp(bones[left].Value.Translation.x, bones[left+1].Value.Translation.x, weight);
                var pose = motion.GetBonePose("test", frame/30.0);
                Near(pose.Translation.x, expected, "Position at frame " + frame);
                Near(Quaternion.Angle(pose.Rotation, Quaternion.Lerp(bones[left].Value.Rotation, bones[left+1].Value.Rotation, weight)), 0, "Rotation at frame " + frame);
                Near(motion.GetMorphPose("test", frame/30.0).Weight, expected/10, "Morph at frame " + frame);
            }
            // Sparse keys must keep the same interpolation interval too.
            bones.RemoveAt(2); bones.RemoveAt(1); morphs.RemoveAt(2); morphs.RemoveAt(1);
            Near(motion.GetBonePose("test", 1.5/30).Translation.x, 5, "Sparse position");
            Near(motion.GetMorphPose("test", 1.5/30).Weight, .5f, "Sparse morph");
            File.WriteAllText("Logs/MmdFractionalFrame.result", "PASS: fractional bone position/rotation and morphs, exact keys, endpoints and sparse keys");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            File.WriteAllText("Logs/MmdFractionalFrame.result", e.ToString()); Debug.LogException(e); EditorApplication.Exit(1);
        }
    }
}
