using System;
using LibMMD.Util;

// Run with: Tests/Run-VmdIkTests.ps1 -TestSource Tests/MediaClockTests.cs
class MediaClockTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    static void Main()
    {
        const double frame = 1.0 / 60;
        const double buffer = 1024.0 / 48000; // Typical DSP update step.
        var clock = new MediaClockSmoother();
        double previous = clock.Update(0, frame), maxStep = 0, minStep = 1;
        for (var i = 1; i < 600; i++)
        {
            var real = i * frame;
            var media = Math.Floor(real / buffer) * buffer; // Quantized like AudioSettings.dspTime.
            var time = clock.Update(media, frame);
            Check(Math.Abs(time - media) <= MediaClockSmoother.MaxOffset + 1e-9, "Clock drifted from media");
            if (i > 60) { maxStep = Math.Max(maxStep, time - previous); minStep = Math.Min(minStep, time - previous); }
            previous = time;
        }
        // Speed must not visibly wobble with the audio buffer beat.
        Check(minStep > frame * 0.98 && maxStep < frame * 1.02, "Smoothed steps uneven: " + minStep / frame + ".." + maxStep / frame);

        // Seeking or looping snaps immediately.
        Check(Math.Abs(clock.Update(3.0, frame) - 3.0) < 1e-9, "Seek must snap");
        Check(Math.Abs(clock.Update(0.0, frame)) < 1e-9, "Loop must snap");

        // A paused clock does not let the character run away.
        for (var i = 0; i < 120; i++) previous = clock.Update(1.0, frame);
        Check(previous <= 1.0 + MediaClockSmoother.MaxOffset + 1e-9, "Paused clock ran ahead");

        // Disabled smoothing passes the media time through.
        clock.Enabled = false;
        Check(Math.Abs(clock.Update(1.02, frame) - 1.02) < 1e-9, "Disabled smoothing must pass through");
        Console.WriteLine("PASS: media clock smoothing, snapping, pause clamp and pass-through");
    }
}
