using System;
using System.Reflection;
using System.Runtime.Serialization;
using LibMMD.Model;
using LibMMD.Motion;
using LibMMD.Unity3D.BonePose;
using LibMMD.Util;
using UnityEngine;

// Run with: Tests/Run-VmdIkTests.ps1 -TestSource Tests/PoseInterpolationTests.cs
// The physics worker produces poses on a 1/120 s grid; at 60 FPS the display
// must follow its own clock instead of snapping to the nearest grid frame.
class PoseInterpolationTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    const double Step = 1.0 / 120;
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    static void Set(object target, string field, object value) { typeof(BonePosePreCalculator).GetField(field, Flags).SetValue(target, value); }
    static object Get(object target, string field) { return typeof(BonePosePreCalculator).GetField(field, Flags).GetValue(target); }

    static BonePosePreCalculator Calculator()
    {
        // Poser's constructor calls engine code; only the bone count is needed.
        var poser = (Poser) FormatterServices.GetUninitializedObject(typeof(Poser));
        poser.BoneImages = new BoneImage[1];
        var calculator = (BonePosePreCalculator) FormatterServices.GetUninitializedObject(typeof(BonePosePreCalculator));
        Set(calculator, "_poser", poser);
        Set(calculator, "_worker", new BonePoseCalculatorWorker());
        Set(calculator, "_takePosLock", new object());
        var frameType = typeof(BonePosePreCalculator).GetNestedType("BonePoseFrame", BindingFlags.NonPublic);
        var queueType = typeof(SynchronizedQueue<>).MakeGenericType(frameType);
        Set(calculator, "_bonePoseImagesStore", Activator.CreateInstance(queueType));
        Set(calculator, "_freeFrames", Activator.CreateInstance(queueType));
        return calculator;
    }

    // Pose x position equals its time, rotation turns 90 degrees per second about Y.
    static void Enqueue(BonePosePreCalculator calculator, double time)
    {
        var frameType = typeof(BonePosePreCalculator).GetNestedType("BonePoseFrame", BindingFlags.NonPublic);
        var angle = time * Math.PI / 4; // half angle of 90 deg/s
        var image = new BonePoseImage {Position = new Vector3((float) time, 0, 0),
            Rotation = new Quaternion(0, (float) Math.Sin(angle), 0, (float) Math.Cos(angle))};
        var frame = Activator.CreateInstance(frameType, time, new[] {image});
        var store = Get(calculator, "_bonePoseImagesStore");
        store.GetType().GetMethod("Enqueue").Invoke(store, new[] {frame});
    }

    static void Main()
    {
        var calculator = Calculator();
        for (var i = 0; i <= 240; i++) Enqueue(calculator, i * Step);
        var buffer = new BonePoseImage[1];
        bool missed;
        double poseTime;
        // A clock offset by a third of a step: nearest-frame selection would
        // alternate 1- and 3-step jumps here.
        var previous = double.NaN;
        for (var f = 0; f < 100; f++)
        {
            var t = f / 60.0 + Step / 3;
            Check(calculator.TryTakeInterpolatedInto(t, buffer, out missed, out poseTime), "No pose at " + t);
            Check(!missed, "Missed with frames queued");
            Check(Math.Abs(buffer[0].Position.x - t) < 1e-5, "Position not interpolated: " + buffer[0].Position.x + " vs " + t);
            var expectedY = (float) Math.Sin(t * Math.PI / 4);
            Check(Math.Abs(buffer[0].Rotation.y - expectedY) < 1e-4, "Rotation not interpolated at " + t);
            if (!double.IsNaN(previous)) Check(Math.Abs(buffer[0].Position.x - previous - 1.0 / 60) < 1e-5, "Uneven step");
            previous = buffer[0].Position.x;
        }
        // Repeating the same time does not consume frames.
        var t2 = 99 / 60.0 + Step / 3;
        Check(calculator.TryTakeInterpolatedInto(t2, buffer, out missed, out poseTime) && Math.Abs(buffer[0].Position.x - t2) < 1e-5, "Repeat failed");
        // Going backwards is rejected, as before.
        Check(!calculator.TryTakeInterpolatedInto(0.5, buffer, out missed, out poseTime), "Backward take accepted");
        // Past the last calculated frame: report missed, show the latest pose.
        Check(calculator.TryTakeInterpolatedInto(10, buffer, out missed, out poseTime) && missed, "Missing frames not reported");
        Check(Math.Abs(buffer[0].Position.x - 240 * Step) < 1e-5, "Latest pose not shown when behind");
        // Frames are recycled, not leaked.
        var free = Get(calculator, "_freeFrames");
        var count = (int) free.GetType().GetMethod("Count").Invoke(free, null);
        Check(count >= 238, "Frames not recycled: " + count);
        // Shortest-arc nlerp.
        var q = BonePosePreCalculator.Nlerp(new Quaternion(0, 0, 0, 1), new Quaternion(0, 0, 0, -1), 0.5f);
        Check(Math.Abs(q.w - 1) < 1e-6, "Nlerp took the long arc");
        Console.WriteLine("PASS: physics poses interpolated to the frame clock, repeat, rewind, starvation and recycling");
    }
}
