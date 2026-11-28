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

class PmxMaterialIndexTests
{
    static void Main()
    {
        // Parse actual PMX material-morph records: index zero is not "all materials".
        using (var stream = new MemoryStream())
        {
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(2);
                foreach (var target in new[] {0,-1})
                {
                    writer.Write(0); writer.Write(0); // Empty names.
                    writer.Write((byte)4); writer.Write((byte)8); writer.Write(1);
                    writer.Write(target); writer.Write((byte)0);
                    for (var i=0;i<28;i++) writer.Write(1f);
                }
            }
            stream.Position=0;
            var configType=typeof(PmxReader).GetNestedType("PmxConfig",BindingFlags.NonPublic);
            var config=Activator.CreateInstance(configType,true);
            configType.GetProperty("Encoding").SetValue(config,Encoding.UTF8,null);
            configType.GetProperty("MaterialIndexSize").SetValue(config,4,null);
            var parsed=new MmdModel {Parts=new Part[2]};
            using(var reader=new BinaryReader(stream))
                typeof(PmxReader).GetMethod("ReadMorphs",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[] {reader,parsed,config});
            var first=(Morph.MaterialMorph)parsed.Morphs[0].MorphDatas[0];
            var all=(Morph.MaterialMorph)parsed.Morphs[1].MorphDatas[0];
            if(first.Global || first.MaterialIndex!=0 || !all.Global) throw new Exception("PMX material index zero/global parsing");
        }
        Console.WriteLine("PASS: PMX material index zero and global sentinel" );
    }
}
