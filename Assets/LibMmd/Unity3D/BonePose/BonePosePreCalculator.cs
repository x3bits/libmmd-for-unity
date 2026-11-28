using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using LibMMD.Model;
using LibMMD.Motion;
using LibMMD.Pyhsics;
using LibMMD.Util;

namespace LibMMD.Unity3D.BonePose
{
    public class BonePosePreCalculator
    {
        private class BonePoseFrame
        {
            public double TimePos { get; set; }
            public BonePoseImage[] PoseImages { get; private set; }

            public BonePoseFrame(double timePos, BonePoseImage[] poseImages)
            {
                TimePos = timePos;
                PoseImages = poseImages;
            }
        }

        private readonly BonePoseCalculatorWorker _worker;
        private readonly Poser _poser;
        private readonly BulletPyhsicsReactor _physicsReactor;
        private readonly MotionPlayer _motionPlayer;
        private readonly float _stepLength;
        private volatile float _timePos;
        private volatile float _timePosOut;
        private volatile float _takeTimePos;
        private readonly object _takePosLock = new object();
        private volatile SynchronizedQueue<BonePoseFrame> _bonePoseImagesStore;
        private readonly SynchronizedQueue<BonePoseFrame> _freeFrames = new SynchronizedQueue<BonePoseFrame>();
        private volatile bool _stopped;
        private readonly bool _autoStepLength;
        private readonly int _frameCacheSize;
        private volatile float _lastMissedPos = -1.0f;
        private readonly bool _poseMode;

        public BonePosePreCalculator(BonePoseCalculatorWorker worker, Poser poser, BulletPyhsicsReactor physicsReactor, MotionPlayer motionPlayer, float stepLength, float startTimePos, int frameCacheSize, bool autoStepLength)
        {
            _poseMode = false;
            _poser = poser;
            _physicsReactor = physicsReactor;
            _motionPlayer = motionPlayer;
            _stepLength = stepLength;
            _bonePoseImagesStore = new SynchronizedQueue<BonePoseFrame>();
            _timePos = startTimePos;
            _autoStepLength = autoStepLength;
            _frameCacheSize = frameCacheSize;
            _motionPlayer.SeekTime(startTimePos);
            _poser.PrePhysicsPosing();
            _physicsReactor.Reset();
            _poser.PostPhysicsPosing();
            _bonePoseImagesStore.Enqueue(CaptureFrame(startTimePos));
            _worker = worker;
        }

        public BonePosePreCalculator(BonePoseCalculatorWorker worker, MmdPose pose, Poser poser, BulletPyhsicsReactor physicsReactor, float stepLength,float startTimePos, int frameCacheSize, bool autoStepLength)
        {
            _poseMode = true;
            _poser = poser;
            _physicsReactor = physicsReactor;
            _stepLength = stepLength;
            _bonePoseImagesStore = new SynchronizedQueue<BonePoseFrame>();
            _timePos = startTimePos;
            _autoStepLength = autoStepLength;
            _frameCacheSize = frameCacheSize;
            poser.ResetPosing();
            SetPoseToPoser(pose, _poser);
            _poser.PrePhysicsPosing();
            _physicsReactor.Reset();
            _poser.PostPhysicsPosing();
            _bonePoseImagesStore.Enqueue(CaptureFrame(startTimePos));
            _worker = worker;
        }

        private void SetPoseToPoser(MmdPose pose, Poser poser)
        {
            var nameToIndex = BuildBoneNameToIndexDictionary(poser.Model);
            foreach (var entry in pose.BonePoses)
            {
                var name = entry.Key;
                var bonePose = entry.Value;
                int index;
                if (!nameToIndex.TryGetValue(name, out index))
                {
                    continue;
                }
                poser.SetBonePose(index, bonePose);
            }
        }

        private Dictionary<string, int> BuildBoneNameToIndexDictionary(MmdModel model)
        {
            var bones = model.Bones;
            if (bones == null || bones.Length == 0)
            {
                return new Dictionary<string, int>();
            }
            var ret = new Dictionary<string, int>();
            for (var i = 0; i < bones.Length; ++i)
            {
                ret.Add(bones[i].Name, i);
            }
            return ret;
        }

        public double StepLength
        {
            get { return _stepLength; }
        }

        public void Start()
        {
            lock (this)
            {
                _worker.Start(this);
            }
        }

        public void Stop()
        {
            lock (this)
            {
                _stopped = true;
                _worker.Stop(this);
            }
        }

        /*
        取出时间timePose上的骨骼姿态。如果还没有计算出来，notCaculatedYet为true并返回队列里的最后一帧，队列为空则返回null
        */
        public BonePoseImage[] Take(double timePos, out bool notCaculatedYet, out double returnPos)
        {
            var frame = TakeFrame(timePos, out notCaculatedYet, out returnPos);
            if (frame == null) return null;
            // Preserve the original API's ownership: callers may retain this array.
            try
            {
                var result = new BonePoseImage[frame.PoseImages.Length];
                CopyImages(frame.PoseImages, result);
                return result;
            }
            finally { _freeFrames.Enqueue(frame); }
        }

        public bool TryTakeInto(double timePos, BonePoseImage[] destination, out bool notCalculatedYet, out double returnPos)
        {
            if (destination == null || destination.Length != _poser.BoneImages.Length)
                throw new ArgumentException("Destination bone count does not match the poser.");
            var frame = TakeFrame(timePos, out notCalculatedYet, out returnPos);
            if (frame == null) return false;
            try { CopyImages(frame.PoseImages, destination); return true; }
            finally { _freeFrames.Enqueue(frame); }
        }

        // Frames bracketing the last interpolated time, held outside both queues.
        // Do not mix this with Take/TryTakeInto on the same calculator.
        private BonePoseFrame _heldPrev, _heldNext;

        // Physics frames sit on a fixed step grid (e.g. 1/120 s). Picking the
        // nearest frame makes the displayed time jump by 1 or 3 steps instead
        // of 2 whenever the frame clock drifts across a half-step boundary,
        // which reads as judder at a steady 60 FPS. This blends the two frames
        // around timePos so the pose follows the frame clock exactly.
        public bool TryTakeInterpolatedInto(double timePos, BonePoseImage[] destination, out bool notCalculatedYet,
            out double returnPos)
        {
            if (destination == null || destination.Length != _poser.BoneImages.Length)
                throw new ArgumentException("Destination bone count does not match the poser.");
            notCalculatedYet = false;
            lock (_takePosLock)
            {
                if (_heldPrev != null && timePos < _heldPrev.TimePos)
                {
                    returnPos = -1.0;
                    return false;
                }
                while (_heldPrev == null || _heldNext == null || _heldNext.TimePos < timePos)
                {
                    if (_heldNext != null)
                    {
                        _freeFrames.Enqueue(_heldPrev);
                        _heldPrev = _heldNext;
                        _heldNext = null;
                    }
                    var frame = _bonePoseImagesStore.Take();
                    _worker.NotifyTake(this);
                    if (frame == null)
                    {
                        notCalculatedYet = true;
                        _lastMissedPos = (float) timePos;
                        if (_heldPrev == null)
                        {
                            returnPos = _takeTimePos;
                            return false;
                        }
                        CopyImages(_heldPrev.PoseImages, destination);
                        returnPos = _heldPrev.TimePos;
                        return true;
                    }
                    _takeTimePos = (float) frame.TimePos;
                    if (_heldPrev == null)
                    {
                        _heldPrev = frame;
                        if (frame.TimePos >= timePos)
                        {
                            CopyImages(frame.PoseImages, destination);
                            returnPos = frame.TimePos;
                            return true;
                        }
                        continue;
                    }
                    _heldNext = frame;
                }
                var span = _heldNext.TimePos - _heldPrev.TimePos;
                var weight = span > 1e-9 ? (float) ((timePos - _heldPrev.TimePos) / span) : 1f;
                BlendImages(_heldPrev.PoseImages, _heldNext.PoseImages, Math.Min(1f, Math.Max(0f, weight)), destination);
                returnPos = timePos;
                return true;
            }
        }

        private static void BlendImages(BonePoseImage[] from, BonePoseImage[] to, float weight, BonePoseImage[] destination)
        {
            for (var i = 0; i < from.Length; i++)
            {
                if (destination[i] == null) destination[i] = new BonePoseImage();
                var a = from[i].Position;
                var b = to[i].Position;
                destination[i].Position = new UnityEngine.Vector3(a.x + (b.x - a.x) * weight,
                    a.y + (b.y - a.y) * weight, a.z + (b.z - a.z) * weight);
                destination[i].Rotation = Nlerp(from[i].Rotation, to[i].Rotation, weight);
            }
        }

        // Normalized lerp along the shorter arc; frames are one physics step
        // apart, so it is indistinguishable from slerp and needs no engine call.
        public static UnityEngine.Quaternion Nlerp(UnityEngine.Quaternion a, UnityEngine.Quaternion b, float t)
        {
            var dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            var sign = dot < 0 ? -1f : 1f;
            var x = a.x + (sign * b.x - a.x) * t;
            var y = a.y + (sign * b.y - a.y) * t;
            var z = a.z + (sign * b.z - a.z) * t;
            var w = a.w + (sign * b.w - a.w) * t;
            var length = (float) Math.Sqrt(x * x + y * y + z * z + w * w);
            if (length < 1e-12f) return a;
            return new UnityEngine.Quaternion(x / length, y / length, z / length, w / length);
        }

        private static void CopyImages(BonePoseImage[] source, BonePoseImage[] destination)
        {
            for (var i = 0; i < source.Length; i++)
            {
                if (destination[i] == null) destination[i] = new BonePoseImage();
                destination[i].Position = source[i].Position;
                destination[i].Rotation = source[i].Rotation;
            }
        }

        private BonePoseFrame TakeFrame(double timePos, out bool notCaculatedYet, out double returnPos)
        {
            notCaculatedYet = false;
            lock (_takePosLock)
            {
                if (timePos < _takeTimePos)
                {
                    returnPos = -1.0;
                    return null;
                }
                BonePoseFrame lastTookBonePoseImage = null;
                while (true)
                {
                    var bonePoseImage = _bonePoseImagesStore.Take();
                    _worker.NotifyTake(this);
                    if (bonePoseImage == null)
                    {
                        notCaculatedYet = true;
                        _lastMissedPos = (float) timePos;
                        returnPos = _takeTimePos;
                        return lastTookBonePoseImage;
                    }
                    if (lastTookBonePoseImage != null) _freeFrames.Enqueue(lastTookBonePoseImage);
                    lastTookBonePoseImage = bonePoseImage;
                    _takeTimePos = (float) bonePoseImage.TimePos;
                    if (_takeTimePos + _stepLength / 2 >=  timePos)
                    {
                        returnPos = _takeTimePos;
                        return bonePoseImage;
                    }
                }
            }
        }

        private void Run()
        {
            //var lastTickcount = Environment.TickCount;
            while (!_stopped)
            {
                //var tickCount = Environment.TickCount;
                //Debug.LogFormat("{0} ms since last step", tickCount - lastTickcount);
                Step();
                //Debug.LogFormat("{0} ms for calculation", Environment.TickCount - tickCount);
                //lastTickcount = tickCount;
            }
        }

        public bool Step()
        {
            if (_bonePoseImagesStore.Count() >= _frameCacheSize)
            {
                return false;
            }
            var actualStepLength = _stepLength;
            _timePos += _stepLength;
            if (_autoStepLength && _timePos < _lastMissedPos)
            {
                //Debug.LogWarningFormat("auto step length triggered, _timePos={0}, _lastMissedPos={1}", _timePos, _lastMissedPos);
                actualStepLength = _lastMissedPos - _timePos + _stepLength;
                _timePos = _lastMissedPos;
            }
            if (!_poseMode)
            {
                _motionPlayer.SeekTime(_timePos);
            }
            _poser.PrePhysicsPosing(false);
            //var tickCount = Environment.TickCount;
            _physicsReactor.React(actualStepLength, 2, actualStepLength);
            //Debug.LogFormat("{0} ms for physics", Environment.TickCount - tickCount);
            _poser.PostPhysicsPosing();
            _bonePoseImagesStore.Enqueue(CaptureFrame(_timePos));
            //Debug.LogFormat("{0} frames in pose cache", cachedCount);
            return true;
        }




        
        private BonePoseFrame CaptureFrame(double time)
        {
            var frame = _freeFrames.Take() ?? new BonePoseFrame(time, new BonePoseImage[_poser.BoneImages.Length]);
            frame.TimePos = time;
            FillBonePoseImage(_poser, frame.PoseImages);
            return frame;
        }

        public static BonePoseImage[] GetBonePoseImage(Poser poser)
        {
            var result = new BonePoseImage[poser.BoneImages.Length];
            FillBonePoseImage(poser, result);
            return result;
        }

        public static void FillBonePoseImage(Poser poser, BonePoseImage[] output)
        {
            var boneCount = poser.BoneImages.Length; 
            if (output == null || output.Length != boneCount) throw new ArgumentException("Output bone count does not match the poser.");
            var model = poser.Model;
            var poserBoneImages = poser.BoneImages;
            for (var i = 0; i < boneCount; ++i)
            {
                var poserBoneImage = poserBoneImages[i];
                var position = poserBoneImage.SkinningMatrix.MultiplyPoint3x4(model.Bones[i].Position);
                var rotation = poserBoneImage.SkinningMatrix.ExtractRotation();
                if (output[i] == null) output[i] = new BonePoseImage();
                output[i].Position = position;
                output[i].Rotation = rotation;
            }
        }
        
    }
}
