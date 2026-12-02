using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace LibMMD.Unity3D.Timeline
{
    [Serializable]
    public sealed class MmdCameraClip : PlayableAsset, ITimelineClipAsset
    {
        [Tooltip("Camera VMD: absolute path, or relative to StreamingAssets.")]
        public string motionPath;
        public float modelScale = .1f;
        public ClipCaps clipCaps { get { return ClipCaps.ClipIn | ClipCaps.SpeedMultiplier; } }
        public override double duration { get { return 10; } }
        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<MmdCameraBehaviour>.Create(graph);
            playable.GetBehaviour().clip = this;
            return playable;
        }
    }
    public sealed class MmdCameraBehaviour : PlayableBehaviour { public MmdCameraClip clip; }

}
