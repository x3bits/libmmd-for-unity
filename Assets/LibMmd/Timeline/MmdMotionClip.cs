using System;
using System.IO;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace LibMMD.Unity3D.Timeline
{
    [Serializable]
    public sealed class MmdMotionClip : PlayableAsset, ITimelineClipAsset
    {
        [Tooltip("VMD file: absolute path, or relative to StreamingAssets.")]
        public string motionPath;
        [Tooltip("Optional PMX/PMD override. Empty uses the bound player's model.")]
        public string modelPath;
        public bool physicsDuringPlayback = true;
        [HideInInspector] public double sourceDuration = 10;
        [HideInInspector] public string durationSourcePath;
        public ClipCaps clipCaps { get { return ClipCaps.ClipIn | ClipCaps.SpeedMultiplier; } }
        public override double duration { get { return sourceDuration; } }
        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<MmdMotionBehaviour>.Create(graph);
            playable.GetBehaviour().clip = this;
            return playable;
        }
        internal static string ResolvePath(string path)
        {
            return string.IsNullOrEmpty(path) ? null : Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(Application.streamingAssetsPath, path));
        }
    }
    public sealed class MmdMotionBehaviour : PlayableBehaviour { public MmdMotionClip clip; }
}
