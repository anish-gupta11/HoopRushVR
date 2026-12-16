# Hoop Rush VR

A first-person basketball game for **Meta Quest 3S**. Chase a high score against a moving hoop, practise your release or race around the court to sink five shots in order.

![A flaming basketball arcs through the hoop, raising the score from 6 to 10 as confetti falls](docs/screenshots/hoop-rush.gif)

**On Fire** · Make three baskets in a row to earn double points on subsequent baskets. One miss ends the streak.

[Watch gameplay](#gameplay-video) · [Screenshots](#screenshots) · [Controls](#controls) · [Run locally](#run-locally) · [How shooting works](#how-shooting-works)

## Gameplay video

https://github.com/user-attachments/assets/b88ccb9c-244e-4e80-818b-0845ab6646be

Recorded on Meta Quest 3S · 1 min 58 sec · [Open video separately](https://github.com/user-attachments/assets/b88ccb9c-244e-4e80-818b-0845ab6646be)

| Time | Highlight |
| --- | --- |
| 0:00 | Practice court and ball rack |
| 0:13 | Start of the 60-second challenge |
| 0:24 | On Fire streak and double points |
| 1:08 | Around the World challenge |

## Screenshots

The opening GIF and these screenshots come from the same Meta Quest 3S recording. Select any image to see the full frame.

| Practice · Ball rack | Timed game · Aiming while On Fire |
| :--- | :--- |
| ![Three basketballs on the rack beside the court](docs/screenshots/ball-rack.jpg) | ![A flaming basketball lined up with the hoop, with 16 points and 40 seconds left on the clock](docs/screenshots/on-fire.jpg) |
| **Timed game · Round summary** | **Around the World · Shooting spots** |
| ![Scoreboard showing 31 points, 11 baskets from 14 attempts and a best streak of five](docs/screenshots/results.jpg) | ![First-person view of the ball and numbered floor markers around the court](docs/screenshots/around-the-world.jpg) |

### Choose a mode

- **Practice** — Take unlimited shots at a stationary hoop. The aiming guide previews the ball’s path as you line up each shot.
- **60s Game** — Score as many points as possible in one minute. At six points the hoop starts changing position between baskets. At 14 it also sways while you aim.
- **Around the World** — Walk or teleport to each numbered spot and score from all five in sequence. Cleared spots turn green. Try to beat your previous time.

## Controls

Choose a mode on the courtside scoreboard. For your first shot, hold the trigger to pick up a ball, point towards the rim and release. A full throwing motion is optional.

| Quest Touch controller | Action |
| --- | --- |
| Trigger | Hold to grab, release to shoot |
| Left stick | Walk around the court |
| Right stick forward | Aim at the floor and release to teleport |
| Right stick click | Toggle the aiming guide outside Practice |
| A | Jump near the rim for a dunk |
| B / Y | Call a ball to the right / left hand, then grab it with the trigger |
| X | Restart the current mode |

## Run locally

**Unity 6000.6.9f1** · OpenXR 1.18.0 · XR Interaction Toolkit 3.6.1

```sh
git clone https://github.com/anish-gupta11/HoopRushVR.git
```

1. Add the cloned `HoopRushVR` folder to Unity Hub and open it with the editor version above.
2. Let Unity restore the packages, then open [Assets/Scenes/Court.unity](Assets/Scenes/Court.unity).
3. Press **Play** and focus the Game view. Press **Enter** to start a round and **K** to shoot in the direction the simulated headset faces.

### Build for Quest

1. In Unity Hub, add **Android Build Support**, including the Android SDK, NDK and OpenJDK.
2. In Unity, switch the active build profile to **Android**.
3. Select **Hoop Rush → Quest → 1. Apply Quest Settings**, then **2. Build APK**.
4. Connect a developer-enabled Quest over USB, approve USB debugging in the headset and install the build from the repository root with Android Platform Tools.

```sh
adb install -r Builds/HoopRush.apk
```

## How shooting works

The player controls direction. [ShotAssist](Assets/Scripts/ShotAssist.cs) uses the controller’s pointing direction for a gentle release and the hand’s travel direction for a faster throw. Aiming wide still produces a miss.

A moving hoop makes flight time part of the calculation. [ShotMath](Assets/Scripts/ShotMath.cs) estimates how long the ball will be airborne, predicts where the rim will be at that moment and repeats the calculation to refine the target. The aiming guide uses the same calculation.

| Timed level | Score | Hoop movement | Aim tolerance at the rim |
| --- | ---: | --- | ---: |
| 1 | 0–5 | Stationary | 55 cm |
| 2 | 6–13 | Moves between baskets | 38 cm |
| 3 | 14+ | Moves between baskets and sways | 25 cm |

[Basketball](Assets/Scripts/Basketball.cs) records the horizontal distance to the rim at release. A regular basket is worth two points inside three metres and three points from three metres or farther. Moving after release cannot change the shot’s value.

### Development checks

Use **Hoop Rush → Run Rule Tests** for gameplay rules and **Run Scoring Check** for a simulated round. Check grip, release timing and movement comfort on the headset.

The [scene builder](Assets/Editor/HoopRushSceneBuilder.cs) generates the court, crowd and scoreboard. **Build Court Scene** overwrites the saved court. Commit manual scene edits before regenerating it.

## Credits

Developed by **Anish Gupta** for *EEEM067 — AR, VR and the Metaverse* at the University of Surrey, with AI assistance in coding and debugging.

The court uses [Poly Haven’s Laminate Floor 02](Assets/ThirdParty/CREDITS.md) textures under CC0. Unity samples and TextMesh Pro resources retain their respective licences.
