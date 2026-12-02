using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace LibMMD.Unity3D.Timeline
{
    [TrackColor(.25f, .7f, .65f)]
    [TrackClipType(typeof(MmdMotionClip))]
    [TrackBindingType(typeof(MmdTimelinePlayer))]
    public sealed class MmdMotionTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<MmdMotionMixer>.Create(graph, inputCount);
        }
    }
    public sealed class MmdMotionMixer : PlayableBehaviour
    {
        private MmdTimelinePlayer target;
        private MmdMotionClip previous;
        private PlayableDirector director;
        public override void OnPlayableCreate(Playable playable)
        {
            director = playable.GetGraph().GetResolver() as PlayableDirector;
            if (director != null) director.stopped += Stopped;
        }
        private void Stopped(PlayableDirector source) { if (target != null) target.Release(this); previous = null; }
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var bound = playerData as MmdTimelinePlayer;
            if (target != bound) { if (target != null) target.Release(this); target = bound; previous = null; }
            if (target == null || !target.isActiveAndEnabled) return;
            var index = -1; var weight = 0f;
            for (var i = 0; i < playable.GetInputCount(); i++)
                if (playable.GetInputWeight(i) > weight) { index = i; weight = playable.GetInputWeight(i); }
            if (index < 0) { target.Hide(this); previous = null; return; }
            var input = (ScriptPlayable<MmdMotionBehaviour>)playable.GetInput(index);
            var clip = input.GetBehaviour().clip;
            var physics = Application.isPlaying && info.evaluationType == FrameData.EvaluationType.Playback &&
                !info.seekOccurred && !info.timeLooped && info.effectiveSpeed > 0 && previous == clip && clip.physicsDuringPlayback;
            target.Evaluate(this, clip, input.GetTime(), physics);
            previous = clip;
        }
        public override void OnGraphStop(Playable playable) { previous = null; }
        public override void OnPlayableDestroy(Playable playable)
        {
            if (director != null) director.stopped -= Stopped;
            if (target != null) target.Release(this);
            target = null;
        }
    }
}
