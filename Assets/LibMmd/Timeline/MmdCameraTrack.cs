using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace LibMMD.Unity3D.Timeline
{
    [TrackColor(.4f, .6f, .9f)]
    [TrackClipType(typeof(MmdCameraClip))]
    [TrackBindingType(typeof(Camera))]
    public sealed class MmdCameraTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<MmdCameraMixer>.Create(graph, inputCount);
        }
    }
    public sealed class MmdCameraMixer : PlayableBehaviour
    {
        private Camera target;
        private MmdCameraObject motion;
        private string loadedPath, failedPath;
        private Vector3 originalPosition;
        private Quaternion originalRotation;
        private float originalFov;
        private bool originalOrthographic, captured;
        private PlayableDirector director;
        public override void OnPlayableCreate(Playable playable)
        {
            director = playable.GetGraph().GetResolver() as PlayableDirector;
            if (director != null) director.stopped += Stopped;
        }
        private void Stopped(PlayableDirector source) { Restore(); DisposeMotion(); }
        private void Restore()
        {
            if (target != null && captured)
            {
                target.transform.SetPositionAndRotation(originalPosition, originalRotation);
                target.fieldOfView = originalFov; target.orthographic = originalOrthographic;
            }
            captured = false;
        }
        private void DisposeMotion()
        {
            if (motion != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(motion.gameObject);
                else UnityEngine.Object.DestroyImmediate(motion.gameObject);
            }
            motion = null; loadedPath = null;
        }
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var bound = playerData as Camera;
            if (target != bound) { Restore(); target = bound; }
            if (target == null) return;
            var index = -1; var weight = 0f;
            for (var i = 0; i < playable.GetInputCount(); i++)
                if (playable.GetInputWeight(i) > weight) { index = i; weight = playable.GetInputWeight(i); }
            if (index < 0) { Restore(); return; }
            var input = (ScriptPlayable<MmdCameraBehaviour>)playable.GetInput(index);
            var clip = input.GetBehaviour().clip;
            if (string.IsNullOrEmpty(clip.motionPath)) { Restore(); return; }
            if (failedPath != null && failedPath == clip.motionPath) return;
            try
            {
                var path = MmdMotionClip.ResolvePath(clip.motionPath);
                if (motion == null || loadedPath != path)
                {
                    DisposeMotion();
                    var obj = MmdCameraObject.CreateGameObject("MMD Timeline Camera Preview");
                    foreach (var child in obj.GetComponentsInChildren<Transform>(true)) child.gameObject.hideFlags = HideFlags.HideAndDontSave;
                    var source = obj.GetComponentInChildren<Camera>(); source.enabled = false;
                    motion = obj.GetComponent<MmdCameraObject>();
                    if (!motion.LoadCameraMotion(path)) throw new InvalidOperationException("VMD contains no camera keys: " + path);
                    loadedPath = path;
                }
                if (!captured)
                {
                    originalPosition = target.transform.position; originalRotation = target.transform.rotation;
                    originalFov = target.fieldOfView; originalOrthographic = target.orthographic; captured = true;
                }
                motion.SetPlayPos(input.GetTime());
                motion.transform.position *= clip.modelScale;
                motion.transform.localScale = Vector3.one * clip.modelScale;
                var camera = motion.GetComponentInChildren<Camera>();
                target.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                target.fieldOfView = camera.fieldOfView; target.orthographic = camera.orthographic;
                failedPath = null;
            }
            catch (Exception e) { failedPath = clip.motionPath; Restore(); DisposeMotion(); Debug.LogException(e); }
        }
        public override void OnPlayableDestroy(Playable playable)
        {
            if (director != null) director.stopped -= Stopped;
            Restore(); DisposeMotion(); target = null;
        }
    }
}
