using System;
using System.Collections.Generic;
using LibMMD.Model;
using LibMMD.Util;
using UnityEngine;

namespace LibMMD.Motion
{
    public class MotionPlayer
    {
        public MotionPlayer(MmdMotion motion, Poser poser)
        {
            _motion = motion;
            _poser = poser;
            var model = poser.Model;
            for (var i = 0; i < model.Bones.Length; ++i)
            {
                var name = model.Bones[i].Name;
                if (motion.IsBoneRegistered(name))
                {
                    _boneMap.Add(new KeyValuePair<string, int>(name, i));
                }
            }

            for (var i = 0; i < model.Morphs.Length; ++i)
            {
                var name = model.Morphs[i].Name;
                if (motion.IsMorphRegistered(name))
                {
                    _morphMap.Add(new KeyValuePair<string, int>(name, i));
                }
            }
            foreach (var entry in _morphMap)
                if (HasVertexMorph(model, entry.Value, new bool[model.Morphs.Length])) _vertexMorphMap.Add(entry);
            _vertexMorphWeights = new float[_vertexMorphMap.Count];
        }

        public void SeekFrame(int frame)
        {

            foreach (var entry in _morphMap)
            {
                _poser.SetMorphPose(entry.Value, _motion.GetMorphPose(entry.Key, frame));
            }
            foreach (var entry in _boneMap)
            {
                _poser.SetBonePose(entry.Value, _motion.GetBonePose(entry.Key, frame));
            }
        }
        
        public void SeekTime(double time)
        {

            foreach (var entry in _morphMap)
            {
                _poser.MorphRates[entry.Value] = _motion.GetMorphWeight(entry.Key, time);
            }
            foreach (var entry in _boneMap)
            {
                _motion.GetBonePose(entry.Key, time, _sampledBonePose);
                _poser.SetBonePose(entry.Value, _sampledBonePose);
            }
        }



        public void CalculateMorphVertexOffset(MmdModel model, double time, Vector3[] output)
        {
            InvalidateVertexMorphCache();
            if (output.Length != model.Vertices.Length)
            {
                throw new ArgumentException("model vertex count not equals to output array length");
            }
            Array.Clear(output, 0, output.Length);
            foreach (var entry in _vertexMorphMap)
            {
                UpdateVertexOffsetByMorph(model, entry.Value, _motion.GetMorphWeight(entry.Key, time), output);
            }
        } 

        // On true, output contains offsets. On false the caller's existing mesh/cache
        // can be left untouched. Invalidate after modifying the output externally.
        public bool CalculateMorphVertexOffsetIfChanged(MmdModel model, double time, Vector3[] output)
        {
            if (output.Length != model.Vertices.Length) throw new ArgumentException("model vertex count not equals to output array length");
            var changed = !ReferenceEquals(_vertexMorphOutput, output);
            for (var i = 0; i < _vertexMorphMap.Count; i++)
            {
                var weight = _motion.GetMorphWeight(_vertexMorphMap[i].Key, time);
                if (weight != _vertexMorphWeights[i]) changed = true;
                _vertexMorphWeights[i] = weight;
            }
            if (!changed) return false;
            Array.Clear(output, 0, output.Length);
            for (var i = 0; i < _vertexMorphMap.Count; i++)
                UpdateVertexOffsetByMorph(model, _vertexMorphMap[i].Value, _vertexMorphWeights[i], output);
            _vertexMorphOutput = output;
            return true;
        }

        public void InvalidateVertexMorphCache()
        {
            _vertexMorphOutput = null;
        }

        private static bool HasVertexMorph(MmdModel model, int index, bool[] visiting)
        {
            if (index < 0 || index >= model.Morphs.Length || visiting[index]) return false;
            var morph = model.Morphs[index];
            if (morph.Type == Morph.MorphType.MorphTypeVertex) return morph.MorphDatas.Length > 0;
            if (morph.Type != Morph.MorphType.MorphTypeGroup) return false;
            visiting[index] = true;
            foreach (Morph.GroupMorph data in morph.MorphDatas)
                if (HasVertexMorph(model, data.MorphIndex, visiting)) { visiting[index] = false; return true; }
            visiting[index] = false;
            return false;
        }
        
        private static void UpdateVertexOffsetByMorph(MmdModel model, int index, float rate, Vector3[] output)
        {
            if (rate < Tools.MmdMathConstEps)
            {
                return;
            }
            var morph = model.Morphs[index];
            switch (morph.Type)
            {
                case Morph.MorphType.MorphTypeGroup:
                    foreach (var morphData in morph.MorphDatas)
                    {
                        var data = (Morph.GroupMorph) morphData;
                        UpdateVertexOffsetByMorph(model, data.MorphIndex, data.MorphRate * rate, output);
                    }
                    break;
                case Morph.MorphType.MorphTypeVertex:
                    foreach (var morphData in morph.MorphDatas)
                    {
                        var data = (Morph.VertexMorph) morphData;
                        output[data.VertexIndex] = output[data.VertexIndex] + data.Offset * rate;
                    }
                    break;                  
            }
        }
        
        public double GetMotionTimeLength()
        {
            return _motion.Length * 30.0;
        }

        public int GetMotionFrameLength()
        {
            return _motion.Length;
        }

        private readonly List<KeyValuePair<string, int>> _boneMap = new List<KeyValuePair<string, int>>();
        private readonly List<KeyValuePair<string, int>> _morphMap = new List<KeyValuePair<string, int>>();

        private readonly List<KeyValuePair<string, int>> _vertexMorphMap = new List<KeyValuePair<string, int>>();
        private readonly float[] _vertexMorphWeights;
        private Vector3[] _vertexMorphOutput;
        private readonly BonePose _sampledBonePose = new BonePose();

        private readonly MmdMotion _motion;
        private readonly Poser _poser;
    }
}
