using System;

namespace LibMMD.Util
{
    // Audio/video clocks advance in audio-buffer steps (~20 ms), so at 60 FPS
    // some frames repeat a time and the next jumps two steps: the dance judders
    // even though rendering holds 60 FPS. This clock advances by frame time and
    // steers toward the media clock; seeks, loops and large drift snap to it.
    public sealed class MediaClockSmoother
    {
        public const double SnapThreshold = 0.1;
        public const double MaxOffset = 0.05;
        // Applied only on frames where the media clock advanced: a stalled
        // reading says nothing new. 0.1 every frame made per-frame steps vary
        // by about +-6%, a visible speed wobble; this keeps it near +-1%.
        public const double Correction = 0.02;

        private double _time = double.NaN;
        private double _lastMedia = double.NaN;

        public bool Enabled = true;

        public double Update(double mediaTime, double deltaTime)
        {
            // A repeated reading carries no new information about the media time.
            var stalled = !double.IsNaN(_lastMedia) && mediaTime == _lastMedia;
            _lastMedia = mediaTime;
            if (!Enabled || double.IsNaN(_time) || Math.Abs(mediaTime - _time) > SnapThreshold)
            {
                _time = mediaTime;
                return Math.Max(0, _time);
            }
            _time += deltaTime;
            if (!stalled) _time += (mediaTime - _time) * Correction;
            // A paused or stalled clock must not let the character run ahead.
            _time = Math.Min(Math.Max(_time, mediaTime - MaxOffset), mediaTime + MaxOffset);
            return Math.Max(0, _time);
        }

        public void Reset()
        {
            _time = double.NaN;
            _lastMedia = double.NaN;
        }
    }
}
