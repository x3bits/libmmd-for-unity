# MMD Timeline

Requires Unity Timeline (this project uses 1.7.7).

1. Add **MMD Timeline Player** to an empty GameObject. Select the PMX/PMD file
   in its Inspector and set Model Scale (normally 0.1).
2. Create a Timeline with a PlayableDirector. Add **Mmd Motion Track** and bind
   the player component to it. Add an **Mmd Motion Clip**, then select its VMD.
3. Set the clip's start/duration. Clip In and Speed Multiplier are supported;
   clip-local time controls bones, IK, vertex morphs and supported material morphs.
   Selecting a VMD automatically fits the clip duration to its data:
   `(VMD duration - Clip In) / Speed Multiplier` (minimum 1/60 second).
   Use **Fit duration to VMD** to refit after changing Clip In/speed or updating
   the file. Manual trimming is retained until the path changes or you refit.
4. For a normal Unity camera, add **Mmd Camera Track**, bind a Camera, and add
   an **Mmd Camera Clip** with the camera VMD. Match its Model Scale to the model.
   This applies position, rotation, FOV and projection mode.
5. Add music using Timeline's standard **Audio Track** bound to an AudioSource.

Paths can be absolute for local authoring. For portable builds place the model
(including its texture folders) and VMD under `Assets/StreamingAssets` and use
paths relative to that folder. The Inspector's file picker does this automatically
for files in StreamingAssets. Models and motions are not embedded in the clip.

The track creates transient model objects, including in Edit Mode, and releases
them when the graph is destroyed or the player disabled. Existing scene models
are not replaced. Outside a clip the generated model is hidden. A camera returns
to its previous pose/settings outside its clips and when the graph is destroyed.
Pause retains the currently evaluated pose.

Scrubbing, manual Evaluate, reverse playback and Editor preview use no physics.
Forward Play Mode playback can simulate Bullet physics via Physics During Playback.
It uses synchronous substeps rather than the autonomous player's worker. Physics
resets on seeks, clip changes, loop wraps and time jumps over 0.1 seconds. There is
no physics rewind cache or preroll: hair/clothes settle after starting or seeking.

Use one motion track per player and one camera track per camera. Clip blending
is not implemented: if clips overlap, the greatest input weight wins. Put players
on separate GameObjects for multiple characters. A track gap hides the model;
use Timeline extrapolation/longer clips only when explicitly supported.

Regression test (requires a local PMX/PMD fixture selected through
`LIBMMD_TIMELINE_TEST_MODEL`; no copyrighted model is included):

`Unity.exe -batchmode -projectPath <project> -executeMethod MmdTimelineTests.Run -logFile <log>`

The test generates its own VMD and verifies clip-local time, rewind, gaps,
re-evaluation, preview cleanup, camera restoration and physical evaluation.
After that test, run `-executeMethod MmdTimelineTests.RunPlayMode` with the same
environment variable to verify runtime playback, pause/resume, seeks and cleanup.
