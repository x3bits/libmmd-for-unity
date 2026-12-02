using UnityEditor;
using UnityEngine;
using System;
using System.IO;
using System.Linq;
using LibMMD.Reader;
#if UNITY_2019_1_OR_NEWER
using UnityEditor.Timeline;
#endif
using UnityEngine.Timeline;

namespace LibMMD.Unity3D.Timeline.Editor
{
    internal static class MmdTimelinePathField
    {
        internal static void Browse(SerializedObject serialized, string property, string label, string extension)
        {
            if (!GUILayout.Button(label)) return;
            var path = EditorUtility.OpenFilePanel(label, Application.streamingAssetsPath, extension);
            if (string.IsNullOrEmpty(path)) return;
            var root = Application.streamingAssetsPath.Replace('\\', '/').TrimEnd('/') + "/";
            serialized.Update();
            serialized.FindProperty(property).stringValue = path.StartsWith(root, System.StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length) : path;
            serialized.ApplyModifiedProperties();
        }
    }
    [CustomEditor(typeof(MmdTimelinePlayer))]
    public sealed class MmdTimelinePlayerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            MmdTimelinePathField.Browse(serializedObject, "modelPath", "Select PMX/PMD", "");
        }
    }
    [CustomEditor(typeof(MmdMotionClip))]
    public sealed class MmdMotionClipEditor : UnityEditor.Editor
    {
        private void OnEnable()
        {
            var clip = target as MmdMotionClip;
            if (clip != null && !string.IsNullOrEmpty(clip.motionPath) && clip.durationSourcePath != clip.motionPath)
                TryFit(clip);
        }
        public override void OnInspectorGUI()
        {
            var clip = (MmdMotionClip)target;
            var previousPath = clip.motionPath;
            DrawDefaultInspector();
            MmdTimelinePathField.Browse(serializedObject, "motionPath", "Select VMD", "vmd");
            MmdTimelinePathField.Browse(serializedObject, "modelPath", "Select optional PMX/PMD override", "");
            if (previousPath != clip.motionPath && !string.IsNullOrEmpty(clip.motionPath)) TryFit(clip);
            if (GUILayout.Button("Fit duration to VMD")) TryFit(clip);
        }
        private static void TryFit(MmdMotionClip clip)
        {
            try { FitDuration(clip); }
            catch (Exception e) { Debug.LogWarning("Could not read VMD duration: " + e.Message, clip); }
        }
        public static void FitDuration(MmdMotionClip asset, TimelineAsset timeline = null)
        {
            if (string.IsNullOrEmpty(asset.motionPath)) return;
            var path = Path.IsPathRooted(asset.motionPath) ? asset.motionPath : Path.Combine(Application.streamingAssetsPath, asset.motionPath);
            var duration = new VmdReader().Read(path).Length / 30.0;
            Undo.RecordObject(asset, "Fit MMD clip duration");
            asset.sourceDuration = duration;
            asset.durationSourcePath = asset.motionPath;
            EditorUtility.SetDirty(asset);
            if (timeline == null)
            {
                var assetPath = AssetDatabase.GetAssetPath(asset);
                if (!string.IsNullOrEmpty(assetPath)) timeline = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<TimelineAsset>().FirstOrDefault();
#if UNITY_2019_1_OR_NEWER
                if (timeline == null) timeline = TimelineEditor.inspectedAsset;
#else
                if (timeline == null) timeline = Resources.FindObjectsOfTypeAll<TimelineAsset>().FirstOrDefault(t => t.GetOutputTracks().Any(track => track.GetClips().Any(c => c.asset == asset)));
#endif
            }
            if (timeline != null)
                foreach (var track in timeline.GetOutputTracks())
                    foreach (var clip in track.GetClips())
                        if (clip.asset == asset)
                        {
                            Undo.RecordObject(track, "Fit MMD clip duration");
                            clip.duration = Math.Max(1.0 / 60, (duration - clip.clipIn) / clip.timeScale);
                            EditorUtility.SetDirty(track);
                        }
#if UNITY_2019_1_OR_NEWER
            TimelineEditor.Refresh(RefreshReason.ContentsModified | RefreshReason.WindowNeedsRedraw);
#else
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
#endif
        }
    }
    [CustomEditor(typeof(MmdCameraClip))]
    public sealed class MmdCameraClipEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            MmdTimelinePathField.Browse(serializedObject, "motionPath", "Select camera VMD", "vmd");
        }
    }
}
