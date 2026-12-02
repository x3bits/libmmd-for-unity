using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LibMMD.Reader;
using LibMMD.Unity3D;
using LibMMD.Unity3D.Timeline;
using LibMMD.Util;
using Tools = LibMMD.Util.Tools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[InitializeOnLoad]
public static class MmdTimelineTests
{
    static IEnumerator playTest;
    static int lastFrame;
    static MmdTimelineTests() { EditorApplication.update += Tick; }
    public static void RunPlayMode()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        SessionState.SetBool("MmdTimelineTests.Play",true);EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        if(!EditorApplication.isPlaying || Time.frameCount<2 || lastFrame==Time.frameCount)return;
        lastFrame=Time.frameCount;
        if(playTest==null)
        {
            if(!SessionState.GetBool("MmdTimelineTests.Play",false))return;
            SessionState.SetBool("MmdTimelineTests.Play",false);playTest=VerifyPlayback();
        }
        try
        {
            if(playTest.MoveNext())return;
            playTest=null;File.WriteAllText("Logs/MmdTimelinePlay.result","PASS: Timeline playback physics, pause/resume, manual seek, stop and cleanup");EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            (playTest as IDisposable)?.Dispose();playTest=null;
            File.WriteAllText("Logs/MmdTimelinePlay.result",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);
        }
    }
    static IEnumerator VerifyPlayback()
    {
        var root=new GameObject("Timeline PlayMode regression");var timeline=ScriptableObject.CreateInstance<TimelineAsset>();
        try
        {
            var player=root.AddComponent<MmdTimelinePlayer>();player.modelPath=Environment.GetEnvironmentVariable("LIBMMD_TIMELINE_TEST_MODEL");
            var director=root.AddComponent<PlayableDirector>();var track=timeline.CreateTrack<MmdMotionTrack>(null,"MMD");
            var clip=track.CreateClip<MmdMotionClip>();clip.duration=10;((MmdMotionClip)clip.asset).motionPath=Path.GetFullPath("Logs/TimelineTest/motion.vmd");
            director.playableAsset=timeline;director.SetGenericBinding(track,player);director.Play();
            for(var i=0;i<10;i++)yield return null;
            Check(player.Instance!=null,"Playback did not create model");Check(player.Instance.GetMotionPos()>0,"Timeline clock did not advance");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            Check((bool)typeof(MmdGameObject).GetField("_timelinePhysicsActive",flags).GetValue(player.Instance),"Playback did not enable physics");
            director.Pause();var paused=player.Instance.GetMotionPos();
            for(var i=0;i<4;i++)yield return null;
            Check(player.Instance!=null,"Pause destroyed model");Near(player.Instance.GetMotionPos(),paused,"Paused clock");
            director.Resume();for(var i=0;i<4;i++)yield return null;
            Check(player.Instance.GetMotionPos()>paused,"Resume did not advance");
            director.time=.25;director.Evaluate();Near(player.Instance.GetMotionPos(),.25,"Manual playback seek");
            Check(!(bool)typeof(MmdGameObject).GetField("_timelinePhysicsActive",flags).GetValue(player.Instance),"Manual seek simulated physics");
            director.Stop();Check(player.Instance==null,"Stop did not release instance");yield return null;
            Check(root.GetComponentsInChildren<MmdGameObject>(true).Length==0,"Stop leaked model GameObject");
        }
        finally{UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(timeline);}
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Near(double a, double b, string label) { Check(Math.Abs(a-b)<.001, label+": "+a+" != "+b); }
    static void Text(BinaryWriter writer, string value, int size)
    {
        var bytes=Tools.JapaneseEncoding.GetBytes(value); var output=new byte[size]; Array.Copy(bytes,output,Math.Min(size,bytes.Length));writer.Write(output);
    }
    static void WriteVmd(string path, string bone, string morph, bool camera)
    {
        using(var writer=new BinaryWriter(File.Create(path)))
        {
            Text(writer,"Vocaloid Motion Data 0002",30);Text(writer,"Timeline test",20);
            writer.Write(camera?0:3);
            if(!camera)for(var i=0;i<3;i++)
            {
                Text(writer,bone,15);writer.Write(i*30);writer.Write(i==1?1f:0f);writer.Write(0f);writer.Write(0f);
                writer.Write(0f);writer.Write(0f);writer.Write(0f);writer.Write(1f);writer.Write(new byte[64]);
            }
            writer.Write(camera||morph==null?0:3);
            if(!camera && morph!=null)for(var i=0;i<3;i++){Text(writer,morph,15);writer.Write(i*30);writer.Write(i==1?1f:0f);}
            writer.Write(camera?2:0);
            if(camera)for(var i=0;i<2;i++)
            {
                writer.Write(i*60);writer.Write(-10f);writer.Write(i*2f);writer.Write(0f);writer.Write(0f);
                writer.Write(0f);writer.Write(0f);writer.Write(0f);
                // Linear camera curves: x and y controls are identical.
                for(var j=0;j<6;j++){writer.Write((byte)20);writer.Write((byte)107);writer.Write((byte)20);writer.Write((byte)107);}
                writer.Write((uint)45);writer.Write((byte)0);
            }
        }
    }
    public static void Run()
    {
        GameObject root=null;TimelineAsset timeline=null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var path=Environment.GetEnvironmentVariable("LIBMMD_TIMELINE_TEST_MODEL");
            Check(!string.IsNullOrEmpty(path)&&File.Exists(path),"Set LIBMMD_TIMELINE_TEST_MODEL to a local PMX/PMD fixture");
            var model=ModelReader.LoadMmdModel(path,new ModelReadConfig{GlobalToonPath=""});
            var bone=model.Bones.First(b=>Tools.JapaneseEncoding.GetByteCount(b.Name)<=15).Name;
            var morph=model.Morphs.FirstOrDefault(m=>m.Name=="あ");
            Directory.CreateDirectory("Logs/TimelineTest");
            var vmd=Path.GetFullPath("Logs/TimelineTest/motion.vmd");var cameraVmd=Path.GetFullPath("Logs/TimelineTest/camera.vmd");
            WriteVmd(vmd,bone,morph==null?null:morph.Name,false);WriteVmd(cameraVmd,bone,null,true);
            root=new GameObject("Timeline regression");var player=root.AddComponent<MmdTimelinePlayer>();player.modelPath=path;
            var director=root.AddComponent<PlayableDirector>();timeline=ScriptableObject.CreateInstance<TimelineAsset>();
            var track=timeline.CreateTrack<MmdMotionTrack>(null,"MMD");var clip=track.CreateClip<MmdMotionClip>();
            ((MmdMotionClip)clip.asset).motionPath=vmd;clip.start=1;clip.duration=2;clip.clipIn=.25;clip.timeScale=2;
            director.playableAsset=timeline;director.SetGenericBinding(track,player);director.RebuildGraph();
            director.time=1.125;director.Evaluate();Check(player.Instance!=null,"No preview model");Near(player.Instance.GetMotionPos(),.5,"Clip In and speed");
            Check(!player.Instance.Playing,"Autonomous playback still enabled");
            var mesh=player.Instance.Mesh;var reference=mesh!=null?mesh.vertices:null;
            director.time=1;director.Evaluate();Near(player.Instance.GetMotionPos(),.25,"Backward scrub");
            director.time=3.5;director.Evaluate();Check(!player.Instance.gameObject.activeSelf,"Track gap did not hide preview");
            director.time=1.125;director.Evaluate();Check(player.Instance.gameObject.activeSelf,"Preview did not return");
            if(reference!=null)
            {
                var actual=player.Instance.Mesh.vertices;
                for(var i=0;i<actual.Length;i++)Check((actual[i]-reference[i]).sqrMagnitude<1e-10,"Scrub changed morph result");
            }
            var sampler=typeof(MmdGameObject).GetField("_bonePosePreCalculator",BindingFlags.NonPublic|BindingFlags.Instance);
            Check(sampler.GetValue(player.Instance)==null,"Preview started physics worker");
            player.Instance.EvaluateMotionAt(.5,true);player.Instance.EvaluateMotionAt(.5+1.0/60,true);
            Near(player.Instance.GetMotionPos(),.5+1.0/60,"Physics time");
            player.Instance.EvaluateMotionAt(.25,false);Near(player.Instance.GetMotionPos(),.25,"Physics reset on rewind");
            director.Stop();Check(player.Instance==null,"Stop leaked generated model");
            var motionAsset=(MmdMotionClip)clip.asset;
            clip.clipIn=0;clip.timeScale=1;
            LibMMD.Unity3D.Timeline.Editor.MmdMotionClipEditor.FitDuration(motionAsset,timeline);
            Near(clip.duration,2,"Automatic full VMD duration");Near(motionAsset.duration,2,"Source duration");
            clip.clipIn=.25;clip.timeScale=2;
            LibMMD.Unity3D.Timeline.Editor.MmdMotionClipEditor.FitDuration(motionAsset,timeline);
            Near(clip.duration,.875,"Automatic trimmed/speed-adjusted duration");
            clip.clipIn=3;
            LibMMD.Unity3D.Timeline.Editor.MmdMotionClipEditor.FitDuration(motionAsset,timeline);
            Near(clip.duration,1.0/60,"Duration minimum past end");clip.clipIn=.25;
            LibMMD.Unity3D.Timeline.Editor.MmdMotionClipEditor.FitDuration(motionAsset,timeline);

            var camera=root.AddComponent<Camera>();var original=new Vector3(3,4,5);camera.transform.position=original;camera.fieldOfView=62;
            var cameraTrack=timeline.CreateTrack<MmdCameraTrack>(null,"Camera");var cameraClip=cameraTrack.CreateClip<MmdCameraClip>();
            ((MmdCameraClip)cameraClip.asset).motionPath=cameraVmd;cameraClip.duration=2;
            director.SetGenericBinding(cameraTrack,camera);director.RebuildGraph();director.time=.5;director.Evaluate();
            Near(camera.fieldOfView,45,"Camera FOV");Check(camera.transform.position!=original,"Camera did not move");
            director.time=3.5;director.Evaluate();Check(camera.transform.position==original,"Camera gap did not restore pose");Near(camera.fieldOfView,62,"Camera gap FOV");
            director.time=.5;director.Evaluate();director.Stop();Check(camera.transform.position==original,"Stop did not restore camera");
            File.WriteAllText("Logs/MmdTimeline.result","PASS: clip timing, rewind, morph consistency, gaps, cleanup, physics evaluation and camera restoration");
            EditorApplication.Exit(0);
        }
        catch(Exception e){File.WriteAllText("Logs/MmdTimeline.result",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(timeline!=null)UnityEngine.Object.DestroyImmediate(timeline);}
    }
}
