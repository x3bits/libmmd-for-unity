using System;
using UnityEngine;

namespace LibMMD.Unity3D.Timeline
{
#if UNITY_2018_3_OR_NEWER
    [ExecuteAlways]
#else
    [ExecuteInEditMode]
#endif
    [AddComponentMenu("MMD/MMD Timeline Player")]
    public sealed class MmdTimelinePlayer : MonoBehaviour
    {
        [Tooltip("PMX/PMD file: absolute path, or relative to StreamingAssets.")]
        public string modelPath;
        public float modelScale = .1f;
        private MmdGameObject instance;
        private string loadedModel, loadedMotion, failedRequest;
        private object owner;
        public MmdGameObject Instance { get { return instance; } }

        internal void Evaluate(object source, MmdMotionClip clip, double time, bool physics)
        {
            if (owner != null && owner != source) return;
            owner = source;
            if (string.IsNullOrEmpty(clip.motionPath) || (string.IsNullOrEmpty(clip.modelPath) && string.IsNullOrEmpty(modelPath)))
            {
                Hide(source);
                return;
            }
            var request = (string.IsNullOrEmpty(clip.modelPath) ? modelPath : clip.modelPath) + "\n" + clip.motionPath;
            if (failedRequest == request) return;
            try
            {
                var model = MmdMotionClip.ResolvePath(string.IsNullOrEmpty(clip.modelPath) ? modelPath : clip.modelPath);
                var motion = MmdMotionClip.ResolvePath(clip.motionPath);
                if (string.IsNullOrEmpty(model) || string.IsNullOrEmpty(motion)) throw new InvalidOperationException("MMD Timeline requires a model path and a VMD path.");
                if (instance == null || loadedModel != model)
                {
                    DestroyInstance();
                    var obj = MmdGameObject.CreateGameObject("MMD Timeline Preview");
                    obj.hideFlags = HideFlags.HideAndDontSave;
                    obj.transform.SetParent(transform, false);
                    instance = obj.GetComponent<MmdGameObject>();
                    instance.PhysicsMode = MmdGameObject.PhysicsModeEnum.None;
                    if (!instance.LoadModel(model)) throw new InvalidOperationException("Could not load Timeline model: " + model);
                    // Bones and renderer parts are also transient preview objects.
                    foreach (var child in obj.GetComponentsInChildren<Transform>(true)) child.gameObject.hideFlags = HideFlags.HideAndDontSave;
                    loadedModel = model;
                }
                instance.transform.localScale = Vector3.one * modelScale;
                instance.gameObject.SetActive(true);
                if (loadedMotion != motion)
                {
                    instance.LoadMotion(motion);
                    loadedMotion = motion;
                }
                instance.EvaluateMotionAt(time, physics);
                failedRequest = null;
            }
            catch (Exception e)
            {
                failedRequest = request;
                DestroyInstance();
                Debug.LogException(e, this);
            }
        }
        internal void Hide(object source)
        {
            if (owner != source) return;
            if (instance != null) instance.gameObject.SetActive(false);
        }
        internal void Release(object source)
        {
            if (owner != source) return;
            DestroyInstance(); owner = null; failedRequest = null;
        }
        private void DestroyInstance()
        {
            if (instance != null)
            {
                instance.Dispose();
                var obj = instance.gameObject;
                obj.SetActive(false);
                if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
            }
            instance = null; loadedModel = loadedMotion = null;
        }
        private void OnDisable() { DestroyInstance(); owner = null; failedRequest = null; }
    }
}
