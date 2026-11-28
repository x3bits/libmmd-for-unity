using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using LibMMD.Model;
using LibMMD.Motion;
using LibMMD.Pyhsics;
using LibMMD.Unity3D;
using LibMMD.Unity3D.BonePose;
using UnityEditor;
using UnityEngine;

// Run in an isolated editor with -executeMethod MmdPerformanceTests.Run.
public static class MmdPerformanceTests
{
    static readonly StringBuilder Report = new StringBuilder();
    static object retained;
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    static void Near(float actual, float expected, string message)
    {
        Check(Math.Abs(actual - expected) < .0001f, message + ": " + actual + " != " + expected);
    }
    static MmdModel Model(int boneCount)
    {
        var bones = new Bone[boneCount];
        for (var i = 0; i < boneCount; i++) bones[i] = new Bone {Name = "b" + i, ParentIndex = -1};
        return new MmdModel {Bones = bones, Vertices = new Vertex[0], Morphs = new Morph[0],
            Parts = new Part[0], Rigidbodies = new MmdRigidBody[0], Constraints = new Constraint[0]};
    }
    static MmdMotion Motion()
    {
        var motion = new MmdMotion {Length = 30};
        motion.BoneMotions["b0"] = new List<KeyValuePair<int, BoneKeyframe>>();
        motion.MorphMotions["face"] = new List<KeyValuePair<int, MorphKeyframe>>();
        foreach (var frame in new[] {0, 30})
        {
            motion.BoneMotions["b0"].Add(new KeyValuePair<int, BoneKeyframe>(frame, new BoneKeyframe {
                Translation = Vector3.right * frame, Rotation = Quaternion.Euler(0, frame * 2, 0),
                XInterpolator = new Interpolator(), YInterpolator = new Interpolator(),
                ZInterpolator = new Interpolator(), RInterpolator = new Interpolator()}));
            motion.MorphMotions["face"].Add(new KeyValuePair<int, MorphKeyframe>(frame,
                new MorphKeyframe {Weight = frame / 30f, WInterpolator = new Interpolator()}));
        }
        return motion;
    }
    static long Allocations(Action action)
    {
        action(); // Include JIT and buffer initialization in warm-up only.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static void Samplers()
    {
        var motion = Motion();
        var pose = new BonePose();
        foreach (var name in new[] {"b0", "missing"})
        foreach (var frame in new[] {-3, 0, 1, 15, 29, 30, 60})
        {
            motion.GetBonePose(name, frame / 30d, pose);
            var original = motion.GetBonePose(name, frame);
            Near((pose.Translation - original.Translation).sqrMagnitude, 0, "Bone sample");
            Near(Quaternion.Angle(pose.Rotation, original.Rotation), 0, "Rotation sample");
            Near(motion.GetMorphWeight("face", frame / 30d), motion.GetMorphPose("face", frame).Weight, "Morph sample");
        }
        var owned = motion.GetBonePose("b0", 0d);
        motion.GetBonePose("b0", 1d, pose);
        Near(owned.Translation.x, 0, "Public pose ownership");
        var allocating = Allocations(() => retained = motion.GetBonePose("b0", .5d));
        var reusable = Allocations(() => motion.GetBonePose("b0", .5d, pose));
        if (allocating > 0) Check(reusable == 0, "Bone sampler allocated");
        Report.AppendLine(allocating > 0 ? "Bone samples x1000: " + allocating + " -> " + reusable + " bytes"
            : "Allocation counter unavailable in this runtime; zero results are not measurements.");
        allocating = Allocations(() => retained = motion.GetMorphPose("face", .5d));
        reusable = Allocations(() => motion.GetMorphWeight("face", .5d));
        if (allocating > 0) Check(reusable == 0, "Morph sampler allocated");
        motion.GetBonePose("b0", .125d, pose);
        Near(pose.Translation.x, 3.75f, "Fractional bone time");
        Near(motion.GetMorphWeight("face", .125d), .125f, "Fractional morph time");
        Report.AppendLine("PASS: reusable bone/morph samplers and public pose ownership");
    }
    static void MorphCache()
    {
        var model = Model(0);
        model.Vertices = new[] {new Vertex(), new Vertex()};
        model.Morphs = new[] {
            new Morph {Name = "face", Type = Morph.MorphType.MorphTypeVertex, MorphDatas = new Morph.MorphData[] {
                new Morph.VertexMorph {VertexIndex = 1, Offset = Vector3.right * 2}}},
            new Morph {Name = "group", Type = Morph.MorphType.MorphTypeGroup, MorphDatas = new Morph.MorphData[] {
                new Morph.GroupMorph {MorphIndex = 0, MorphRate = .5f}}}};
        var motion = Motion();
        motion.MorphMotions["group"] = motion.MorphMotions["face"];
        var player = new MotionPlayer(motion, new Poser(model));
        var output = new Vector3[2];
        var expected = new Vector3[2];
        foreach (var time in new[] {0d, .5, 1, 0, 1, .25})
        {
            player.CalculateMorphVertexOffset(model, time, expected);
            Check(player.CalculateMorphVertexOffsetIfChanged(model, time, output), "Changed sample skipped");
            Near((output[1] - expected[1]).sqrMagnitude, 0, "Group/direct morph mismatch");
            output[0] = Vector3.one * 77; // Simulate absolute vertices added by the display path.
            Check(!player.CalculateMorphVertexOffsetIfChanged(model, time, output), "Unchanged morph recalculated");
            Near(output[0].x, 77, "Unchanged output overwritten");
        }
        player.InvalidateVertexMorphCache();
        Check(player.CalculateMorphVertexOffsetIfChanged(model, .25, output), "Reset was not invalidated");
        Check(player.CalculateMorphVertexOffsetIfChanged(model, .25, new Vector3[2]), "New destination skipped");
        var empty = new MotionPlayer(new MmdMotion(), new Poser(model));
        Check(empty.CalculateMorphVertexOffsetIfChanged(model, 0, output), "Motion switch must restore base vertices");
        Near(output[1].x, 0, "Previous motion deformation survived");
        Check(!empty.CalculateMorphVertexOffsetIfChanged(model, 1, output), "No-morph frame recalculated");
        Report.AppendLine("PASS: direct/group morphs, rewind, unchanged mesh, buffer reset and motion switch");
    }

    static void MeshUpdates()
    {
        var model = Model(0);
        model.Vertices = new[] {new Vertex {Coordinate = Vector3.up}};
        model.Morphs = new[] {new Morph {Name = "face", Type = Morph.MorphType.MorphTypeVertex,
            MorphDatas = new Morph.MorphData[] {new Morph.VertexMorph {VertexIndex = 0, Offset = Vector3.right * 2}}}};
        var go = new GameObject("Mesh update regression");
        go.SetActive(false);
        var character = go.AddComponent<MmdGameObject>();
        var mesh = new Mesh {vertices = new[] {Vector3.up}};
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Action<string, object> set = (name, value) => typeof(MmdGameObject).GetField(name, flags).SetValue(character, value);
        var update = typeof(MmdGameObject).GetMethod("UpdateMesh", flags);
        var reset = typeof(MmdGameObject).GetMethod("ResetMesh", flags);
        try
        {
            typeof(MmdGameObject).GetProperty("Mesh").SetValue(character, mesh, null);
            set("_model", model); set("_morphVertexCache", new Vector3[1]);
            set("_motionPlayer", new MotionPlayer(Motion(), new Poser(model)));
            update.Invoke(character, new object[] {.5d});
            Near(mesh.vertices[0].x, 1, "Mesh deformation");
            mesh.vertices = new[] {Vector3.one * 77}; // Detect an unnecessary second upload.
            update.Invoke(character, new object[] {.5d});
            Near(mesh.vertices[0].x, 77, "Unchanged mesh was uploaded again");
            reset.Invoke(character, null);
            update.Invoke(character, new object[] {.5d});
            Near(mesh.vertices[0].x, 1, "Mesh reset failed to invalidate cache");
            update.Invoke(character, new object[] {0d});
            Near(mesh.vertices[0].x, 0, "Mesh rewind");
            update.Invoke(character, new object[] {1d});
            set("_motionPlayer", new MotionPlayer(new MmdMotion(), new Poser(model)));
            update.Invoke(character, new object[] {0d});
            Near(mesh.vertices[0].x, 0, "Motion without morphs failed to restore mesh");
            Near(mesh.vertices[0].y, 1, "Base vertex was lost");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
        }
        Report.AppendLine("PASS: real mesh uploads skipped, reset, rewind and motion replacement");
    }
    static void BoneHierarchy()
    {
        var owner = new GameObject("Hierarchy test"); owner.SetActive(false);
        var controller = owner.AddComponent<MmdGameObject>();
        var skeleton = new GameObject("Skeleton"); skeleton.transform.SetParent(owner.transform, false);
        var bones = new[] {new GameObject("Child"), new GameObject("Parent"), new GameObject("Root")};
        bones[2].transform.SetParent(skeleton.transform, false);
        bones[1].transform.SetParent(bones[2].transform, false);
        bones[0].transform.SetParent(bones[1].transform, false);
        var model = Model(3);
        model.Bones[0].ParentIndex = 1; model.Bones[1].ParentIndex = 2;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(MmdGameObject).GetField("_model",flags).SetValue(controller,model);
        typeof(MmdGameObject).GetField("_bones",flags).SetValue(controller,bones);
        typeof(MmdGameObject).GetField("_boneRootGameObject",flags).SetValue(controller,skeleton);
        var poses = new[] {
            new BonePoseImage {Position=new Vector3(3,2,1),Rotation=Quaternion.Euler(15,20,10)},
            new BonePoseImage {Position=new Vector3(1,1,0),Rotation=Quaternion.Euler(0,40,0)},
            new BonePoseImage {Position=Vector3.zero,Rotation=Quaternion.Euler(0,60,0)}};
        try
        {
            foreach(var scale in new[] {.1f,2f})
            {
                owner.transform.SetPositionAndRotation(new Vector3(5,2,-3),Quaternion.Euler(10,30,5));
                owner.transform.localScale=Vector3.one*scale;
                typeof(MmdGameObject).GetMethod("UpdateBonesByBonePoseImage",flags).Invoke(controller,new object[] {poses});
                for(var i=0;i<bones.Length;i++)
                {
                    Near((bones[i].transform.position-skeleton.transform.TransformPoint(poses[i].Position)).sqrMagnitude,0,"Hierarchy position");
                    Check(Quaternion.Angle(bones[i].transform.rotation,skeleton.transform.rotation*poses[i].Rotation)<.1f,"Hierarchy rotation");
                }
            }
        }
        finally {UnityEngine.Object.DestroyImmediate(owner);}
        Report.AppendLine("PASS: parent-relative poses, child-before-parent ordering and transformed model roots");
    }
    public static void Run()
    {
        try
        {
            Samplers(); MorphCache(); MeshUpdates(); BoneHierarchy();
            // Existing rendering test also verifies opacity changes with no vertex morph.
            File.WriteAllText("Logs/MmdPerformance.result", Report + "PASS\n");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            File.WriteAllText("Logs/MmdPerformance.result", Report + e.ToString());
            Debug.LogException(e); EditorApplication.Exit(1);
        }
    }
}
