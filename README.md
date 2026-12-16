# Hoop Rush VR

A basketball game for Meta Quest built in Unity with OpenXR and the XR Interaction Toolkit. Aim at the basket and release the trigger to shoot. The game assists the arc, but you still need to line up the shot.

## Play

- **Game** — Score as many points as possible in 60 seconds. The hoop changes position at 6 points and starts swaying at 14.
- **Practice** — Get used to aiming and releasing the ball without a countdown.
- **Around the World** — Move between five shooting spots and make a basket from each one.

| Quest input | Action |
| --- | --- |
| Trigger | Grab a ball, then release to shoot |
| B / Y | Bring a free ball to the right / left hand, then grab it |
| Left stick | Walk |
| Right stick click | Toggle the aiming guide |
| X | Restart the current mode |

## Run in Unity

1. Open the cloned repository in Unity Hub with Unity **6000.6.9f1**. Allow Package Manager to restore dependencies.
2. Open [Court.unity](Assets/Scenes/Court.unity) and press Play.
3. In the Game view, press **Enter** to start and **K** to shoot in the direction the simulated headset faces. These shortcuts are Editor-only.

For a standalone Quest build, install Android Build Support with the SDK, NDK and OpenJDK. Switch to Android, then use **Hoop Rush → Quest → 1. Apply Quest Settings** followed by **2. Build APK**. The output is `Builds/HoopRush.apk`.

## Development

Run **Hoop Rush → Run Rule Tests** and **Hoop Rush → Run Scoring Check** in the Editor. Check controller feel and comfort separately on the headset.

[Gameplay scripts](Assets/Scripts) handle shooting, scoring and difficulty. [Editor tools](Assets/Editor) build the scene and run checks. **Build Court Scene** regenerates the court, so save any manual scene edits elsewhere first.

## Credits

Developed by Anish Gupta for EEEM067 at the University of Surrey with AI assistance in coding and debugging. See [asset credits](Assets/ThirdParty/CREDITS.md) for the Poly Haven textures. Unity samples and TextMesh Pro resources retain their respective licences.
