using System;
using System.Collections.Generic;
using LibMMD.Model;
using UnityEngine;

namespace LibMMD.Motion
{
    // Evaluated at the displayed time, independently of the physics worker's poser.
    // X is diffuse alpha and Y is outline alpha. Color and texture material
    // morphs are outside this opacity implementation.
    public sealed class MaterialOpacityMorph
    {
        private readonly MmdModel _model;
        private readonly Morph[] _morphs;
        private readonly Vector2[] _multiply;
        private readonly Vector2[] _add;
        private readonly bool[] _visiting;
        public bool[] Affected { get; private set; }
        public Vector2[] Alpha { get; private set; }
        public bool HasAffectedMaterials { get; private set; }

        public MaterialOpacityMorph(MmdModel model)
        {
            _model = model;
            _morphs = model.Morphs ?? new Morph[0];
            var count = model.Parts.Length;
            _multiply = new Vector2[count];
            _add = new Vector2[count];
            Alpha = new Vector2[count];
            Affected = new bool[count];
            _visiting = new bool[_morphs.Length];
            foreach (var morph in _morphs)
            {
                if (morph.Type != Morph.MorphType.MorphTypeMaterial) continue;
                foreach (Morph.MaterialMorph data in morph.MorphDatas)
                {
                    var neutral = data.Method == Morph.MaterialMorph.MaterialMorphMethod.MorphMatMul ? 1f : 0f;
                    if (data.Diffuse.a == neutral && data.EdgeColor.a == neutral) continue;
                    for (var i = 0; i < count; i++)
                        if (data.Global || data.MaterialIndex == -1 || data.MaterialIndex == i)
                        {
                            Affected[i] = true;
                            HasAffectedMaterials = true;
                        }
                }
            }
            Evaluate(null, 0);
        }

        // Materials whose opacity the motion can actually change. Affected only
        // says the model could fade them; most motions never use those morphs,
        // and exported VMDs often contain tracks that stay at weight zero.
        public bool[] GetAnimated(MmdMotion motion)
        {
            var result = new bool[Affected.Length];
            if (motion == null || motion.MorphMotions == null || !HasAffectedMaterials) return result;
            for (var i = 0; i < _morphs.Length; i++)
            {
                List<KeyValuePair<int, MorphKeyframe>> track;
                if (!motion.MorphMotions.TryGetValue(_morphs[i].Name, out track) || track == null) continue;
                foreach (var key in track)
                {
                    if (Math.Abs(key.Value.Weight) < 0.000001f) continue;
                    MarkAnimated(i, result);
                    break;
                }
            }
            for (var i = 0; i < result.Length; i++) result[i] &= Affected[i];
            return result;
        }

        private void MarkAnimated(int index, bool[] result)
        {
            if (index < 0 || index >= _morphs.Length || _visiting[index]) return;
            _visiting[index] = true;
            var morph = _morphs[index];
            if (morph.Type == Morph.MorphType.MorphTypeGroup)
            {
                foreach (Morph.GroupMorph data in morph.MorphDatas)
                    if (Math.Abs(data.MorphRate) >= 0.000001f) MarkAnimated(data.MorphIndex, result);
            }
            else if (morph.Type == Morph.MorphType.MorphTypeMaterial)
            {
                foreach (Morph.MaterialMorph data in morph.MorphDatas)
                {
                    var neutral = data.Method == Morph.MaterialMorph.MaterialMorphMethod.MorphMatMul ? 1f : 0f;
                    if (data.Diffuse.a == neutral && data.EdgeColor.a == neutral) continue;
                    for (var i = 0; i < result.Length; i++)
                        if (data.Global || data.MaterialIndex == -1 || data.MaterialIndex == i) result[i] = true;
                }
            }
            _visiting[index] = false;
        }

        public void Evaluate(MmdMotion motion, double time)
        {
            for (var i = 0; i < Alpha.Length; i++)
            {
                _multiply[i] = Vector2.one;
                _add[i] = Vector2.zero;
            }
            if (motion != null)
                for (var i = 0; i < _morphs.Length; i++)
                    if ((_morphs[i].Type == Morph.MorphType.MorphTypeMaterial ||
                         _morphs[i].Type == Morph.MorphType.MorphTypeGroup) && motion.MorphMotions.ContainsKey(_morphs[i].Name))
                        Apply(i, motion.GetMorphPose(_morphs[i].Name, time).Weight);
            for (var i = 0; i < Alpha.Length; i++)
            {
                var material = _model.Parts[i].Material;
                Alpha[i] = new Vector2(
                    Mathf.Clamp01(material.DiffuseColor.a * _multiply[i].x + _add[i].x),
                    Mathf.Clamp01(material.EdgeColor.a * _multiply[i].y + _add[i].y));
            }
        }

        private void Apply(int index, float weight)
        {
            if (Math.Abs(weight) < 0.000001f || index < 0 || index >= _visiting.Length || _visiting[index]) return;
            _visiting[index] = true;
            var morph = _morphs[index];
            if (morph.Type == Morph.MorphType.MorphTypeGroup)
            {
                foreach (Morph.GroupMorph data in morph.MorphDatas) Apply(data.MorphIndex, weight * data.MorphRate);
            }
            else if (morph.Type == Morph.MorphType.MorphTypeMaterial)
            {
                foreach (Morph.MaterialMorph data in morph.MorphDatas)
                {
                    var alpha = new Vector2(data.Diffuse.a, data.EdgeColor.a);
                    for (var i = 0; i < Alpha.Length; i++)
                    {
                        if (!data.Global && data.MaterialIndex != -1 && data.MaterialIndex != i) continue;
                        if (data.Method == Morph.MaterialMorph.MaterialMorphMethod.MorphMatMul)
                            _multiply[i] = Vector2.Scale(_multiply[i], Vector2.one + (alpha - Vector2.one) * weight);
                        else
                            _add[i] += alpha * weight;
                    }
                }
            }
            _visiting[index] = false;
        }
    }

    public class MaterialImage
    {
        public Vector4 Diffuse { get; set; }
        public Vector4 Specular { get; set; }
        public Vector4 Ambient { get; set; }
        public float Shininess { get; set; }
        public Vector4 EdgeColor { get; set; }
        public float EdgeSize { get; set; }
        public Vector4 Texture { get; set; }
        public Vector4 SubTexture { get; set; }
        public Vector4 ToonTexture { get; set; }

        public MaterialImage(float value)
        {
            Init(value);
        }

        public void Init(float value) {
            var seed = new Vector4();
            seed[0] = seed[1] = seed[2] = seed[3] = Shininess = EdgeSize = value;
            Diffuse = Specular = Ambient = EdgeColor = Texture = SubTexture = ToonTexture = seed;
        }
    }
}
