using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using LibMMD.Material;
using LibMMD.Model;
using LibMMD.Motion;
using LibMMD.Reader;
using UnityEngine;

class MaterialOpacityTests
{
    static void Near(float actual, float expected, string message)
    {
        if (Math.Abs(actual - expected) > .0001f) throw new Exception(message + ": " + actual + " != " + expected);
    }
    static MmdMotion Track(string name, float end)
    {
        var motion = new MmdMotion();
        motion.MorphMotions[name] = new List<KeyValuePair<int, MorphKeyframe>> {
            new KeyValuePair<int, MorphKeyframe>(0, new MorphKeyframe {Weight=0, WInterpolator=new Interpolator()}),
            new KeyValuePair<int, MorphKeyframe>(30, new MorphKeyframe {Weight=end, WInterpolator=new Interpolator()})
        };
        return motion;
    }
    static Morph Material(string name, int index, bool global, bool multiply, float diffuse, float edge)
    {
        return new Morph {Name=name, Type=Morph.MorphType.MorphTypeMaterial, MorphDatas=new Morph.MorphData[] {
            new Morph.MaterialMorph {MaterialIndex=index, Global=global,
                Method=multiply ? Morph.MaterialMorph.MaterialMorphMethod.MorphMatMul : Morph.MaterialMorph.MaterialMorphMethod.MorphMatAdd,
                Diffuse=new Color(1,1,1,diffuse), EdgeColor=new Color(1,1,1,edge)}
        }};
    }
    static void Main()
    {
        var model = new MmdModel {Parts=new[] {
            new Part {Material=new MmdMaterial {DiffuseColor=Color.white, EdgeColor=Color.white}},
            new Part {Material=new MmdMaterial {DiffuseColor=new Color(1,1,1,.8f), EdgeColor=new Color(0,0,0,.6f)}}
        }, Morphs=new[] { Material("hide",1,false,true,0,0) }};
        var state = new MaterialOpacityMorph(model);
        if (state.Affected[0] || !state.Affected[1]) throw new Exception("Affected material selection");
        var motion = Track("hide",1);
        state.Evaluate(motion,.5);
        Near(state.Alpha[1].x,.4f,"Half diffuse opacity"); Near(state.Alpha[1].y,.3f,"Half edge opacity");
        Near(state.Alpha[0].x,1,"Other material unchanged");
        state.Evaluate(motion,1); Near(state.Alpha[1].x,0,"Fully hidden");
        state.Evaluate(motion,0); Near(state.Alpha[1].x,.8f,"Rewind restores opacity");
        state.Evaluate(motion,1); state.Evaluate(new MmdMotion(),1); Near(state.Alpha[1].x,.8f,"Motion switch resets opacity");
        model.Morphs = new[] {Material("subtract",0,false,false,-1,-.5f)};
        state = new MaterialOpacityMorph(model); state.Evaluate(Track("subtract",1),.5);
        Near(state.Alpha[0].x,.5f,"Additive fade"); Near(state.Alpha[0].y,.75f,"Independent edge alpha");
        model.Morphs = new[] {Material("all",0,true,true,0,0), new Morph {Name="group",Type=Morph.MorphType.MorphTypeGroup,
            MorphDatas=new Morph.MorphData[] {new Morph.GroupMorph {MorphIndex=0,MorphRate=.5f}}}};
        state = new MaterialOpacityMorph(model); state.Evaluate(Track("group",1),1);
        Near(state.Alpha[0].x,.5f,"Group weight"); Near(state.Alpha[1].x,.4f,"Global material target");
        model.Morphs = new[] {Material("multiply",-1,false,true,.5f,1), Material("add",1,false,false,-.3f,0)};
        state = new MaterialOpacityMorph(model); motion=Track("multiply",1); motion.MorphMotions["add"]=Track("add",1).MorphMotions["add"];
        state.Evaluate(motion,1); Near(state.Alpha[0].x,.5f,"Minus-one target"); Near(state.Alpha[1].x,.1f,"Multiply then add");
        state.Evaluate(Track("add",10),1); Near(state.Alpha[1].x,0,"Clamp negative alpha");
        model.Morphs = new[] {Material("neutral",0,false,true,1,1)};
        state=new MaterialOpacityMorph(model); if(state.Affected[0]) throw new Exception("Neutral alpha should keep opaque shader");
        // Only morphs the motion animates away from zero may force transparent shaders.
        model.Morphs = new[] {Material("hide",1,false,true,0,0), Material("all",0,true,true,0,0),
            new Morph {Name="group",Type=Morph.MorphType.MorphTypeGroup,
                MorphDatas=new Morph.MorphData[] {new Morph.GroupMorph {MorphIndex=0,MorphRate=1}}}};
        state = new MaterialOpacityMorph(model);
        var animated = state.GetAnimated(null);
        if (animated[0] || animated[1]) throw new Exception("No motion must keep opaque shaders");
        animated = state.GetAnimated(Track("hide",0));
        if (animated[0] || animated[1]) throw new Exception("Zero-weight track must keep opaque shaders");
        animated = state.GetAnimated(Track("hide",1));
        if (animated[0] || !animated[1]) throw new Exception("Animated material selection");
        animated = state.GetAnimated(Track("group",1));
        if (animated[0] || !animated[1]) throw new Exception("Group-animated material selection");
        animated = state.GetAnimated(Track("all",1));
        if (!animated[0] || !animated[1]) throw new Exception("Global animated material selection");

        Console.WriteLine("PASS: material opacity multiplication, addition, groups, global targets, seeking and reset");
        Console.WriteLine("PASS: motion-driven transparency");
    }
}
