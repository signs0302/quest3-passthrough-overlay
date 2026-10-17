# Chroma Key Overlay (クロマキー方式)

日本語: [README.md](README.md)

## 1. Overview

A Unity implementation that detects a green cloth in the Meta Quest 3 camera images obtained with the Passthrough Camera API and shows the tableware and hands in front of the cloth in the virtual space. It combines the largest green blob, downward region expansion, chroma keying and a mask generated from the hand Skeleton.

It is not limited to tableware and food; it can also show keyboards, tools and other objects on the table.

## 2. Reference Versions and Target Device

This package was created from the following project configuration.

| Item | Version / Setting |
|---|---|
| Unity | 2022.3.58f1 |
| Render Pipeline | Built-in Render Pipeline / Universal Render Pipeline 14.0.11 |
| Meta XR Mixed Reality Utility Kit | 201.0.0 |
| Meta XR Core SDK | 207.0.1 (dependency of MRUK) |
| Meta XR Interaction SDK | 207.0.1 (dependency of Interaction SDK OVR) |
| Meta XR Interaction SDK OVR | 207.0.1 |
| OpenXR Plugin | 1.17.1 |
| XR Plug-in Management | 4.7.0 |
| Input System | 1.11.2 |
| Unity UI | 1.0.0 |
| Target device | Meta Quest 3 |
| Meta Horizon OS | v83 or later (verified on v203) |

Horizon OS v83 or later is required because a Passthrough Camera resolution of 1280 x 1280 is requested.

### Supported Render Pipelines

Both the Built-in Render Pipeline and the Universal Render Pipeline (URP) are supported. Built-in targets the 3D template in Unity Hub, and URP targets the 3D (URP) template; operation has been verified with URP 14.0.11.

## 3. Setting Up a New Project

Follow the steps in order. Project Settings are not carried over by a `.unitypackage`, so they must be set manually.

### 3.1 Prepare the project

1. In Unity Hub, create a Unity 2022.3.58f1 3D (Built-in Render Pipeline) or 3D (URP) project.
   - When using URP, creating the project from the 3D (URP) template is recommended.
   - To add URP to an existing project, add `com.unity.render-pipelines.universal` in the Package Manager, create a URP Asset and assign it in `Project Settings > Graphics` and in each `Project Settings > Quality` level you use.
   - If the Meta XR Project Setup Tool shows recommended items about the URP Asset, check what they change and where they assign it before applying them.
2. Switch the Platform to Android in Build Settings.
3. Install the following in the Package Manager.
   - `com.meta.xr.mrutilitykit` 201.0.0
   - `com.meta.xr.sdk.interaction.ovr` 207.0.1
   - `com.unity.xr.management` 4.7.0
   - `com.unity.xr.openxr` 1.17.1
   - Unity UI 1.0.0
4. Confirm that the Package Manager has also resolved Meta XR Core SDK 207.0.1, Meta XR Interaction SDK 207.0.1 and Input System 1.11.2.
5. If you are asked to restart Unity or switch the Input System backend, follow the dialog.

### 3.2 Import the `.unitypackage`

1. Select `Assets > Import Package > Custom Package...`.
2. This package contains only the Meta Passthrough Camera API sample files it needs. Importing the full set of Meta samples separately may conflict with files at the same paths, so back up and compare the contents first.
3. Select `ChromaKeyOverlay_v1.0.0.unitypackage` and import all the files it contains.
4. Confirm that there are no compile errors or Missing Scripts in the Console.

After import, the distributed files are grouped under `Assets/ChromaKeyOverlay/`.

### 3.3 Configure XR and Meta XR

1. Open `Project Settings > XR Plug-in Management` and make OpenXR usable on Android.
2. In the Android settings of `Project Settings > XR Plug-in Management > OpenXR`, enable at least the following.
   - Meta XR Feature
   - Oculus Touch Controller Profile
3. Open the Meta XR Project Setup Tool and apply the required items for Android / Quest. Check that the automatic fixes do not break the settings of an existing project before applying them.
4. Confirm the following in the Meta XR Project Config.
   - Passthrough Camera Access: enabled
   - Insight Passthrough Support: enabled
   - Hand Tracking Support: Controllers And Hands
5. The `OVRManager` on `[BuildingBlock] Camera Rig` in the distributed scene is configured to use Insight Passthrough and Simultaneous Hands and Controllers. After import, confirm in the Inspector that the values are retained.

### 3.4 Configure the Android Player

Set the following in `Project Settings > Player > Android`.

| Item | Reference value |
|---|---|
| Scripting Backend | IL2CPP |
| Target Architectures | ARM64 |
| Minimum API Level | API Level 32 (value of the original project) |
| Target API Level | API Level 32 (value of the original project; update to match distribution and store requirements) |
| Graphics API | Vulkan |
| Stereo Rendering | Multiview |

### 3.5 Configure Android permissions

Make sure the final merged AndroidManifest contains at least the following declarations.

```xml
<uses-permission android:name="android.permission.CAMERA" />
<uses-permission android:name="horizonos.permission.HEADSET_CAMERA" />
<uses-feature android:name="oculus.software.handtracking" android:required="false" />
<uses-permission android:name="com.oculus.permission.HAND_TRACKING" />
```

`CameraPermissionBootstrap.cs` starts automatically after the Scene loads and requests only CAMERA and HEADSET_CAMERA at runtime. This script does not need to be attached to a GameObject.

### 3.6 Include the chroma key shader in the build

The distributed prefab and scene reference `CK_CropChromaKey.shader` directly from the Inspector, so it does not need to be registered in `Always Included Shaders`.

Only when you build your own GameObject setup and rely on the `Shader.Find("Hidden/CK/CropChromaKey")` fallback with `Crop Shader` of `CropChromaKeyController` left unset, register `Assets/ChromaKeyOverlay/Shaders/CK_CropChromaKey.shader` in `Project Settings > Graphics > Always Included Shaders`.

`UI/Default Always On Top` is referenced from `UIAlwaysOnTop.mat`; also confirm that the bundled `UIAlwaysOnTop.shader` and material exist.

### 3.7 Add the Scene to Build Settings

1. Open `Assets/ChromaKeyOverlay/Scenes/ChromaKeyOverlay.unity`.
2. Confirm in the Hierarchy that the background is only a Skybox.
3. Open `File > Build Settings...`.
4. Add `ChromaKeyOverlay.unity` with `Add Open Scenes`.
5. To make this Scene the startup Scene, move it to the top of Scenes In Build.

### 3.8 Add to an existing scene (prefab)

1. Drag `Assets/ChromaKeyOverlay/Prefabs/ChromaKeyOverlay.prefab` into the existing scene.
2. Prepare an `OVRCameraRig` and an `OVRManager` with Insight Passthrough enabled in the scene.
3. Prepare an `OVRPassthroughLayer` so that Passthrough can be displayed.
4. To use the `HandOnly` mode, add the left and right Hand Tracking Building Blocks.

At runtime, the right-hand Anchor, the root Transform of the Rig and the Center Eye Anchor are wired automatically from `OVRCameraRig`, and the left and right Hand / OpenXR Hand are detected automatically from the `OVRSkeleton` in the scene. References assigned explicitly in the Inspector take priority and are not overwritten. The other modes work without Hand Tracking; the HUD shows `hand tracking なし` and `HandOnly` produces an empty mask.

The controls of this prefab use `OVRInput` and Physics Raycast, so the chroma key feature itself does not need an `EventSystem`. If the UI of the existing scene is operated with Unity UI pointer events, prepare an `EventSystem` and Input Module as required by that UI setup.

`CameraRigStickLocomotion` is a movement helper for the distributed scene. It is optional when adding the prefab to an existing scene and does not need to be used alongside the existing locomotion.

## 4. Using It on the Quest 3

1. Update the Quest 3 to Horizon OS v83 or later.
2. Build / install on the Quest 3 device as an Android application, not through Link.
3. Lay a green cloth, with as few wrinkles and shadows as possible, under the area where tableware and hands should be visible.
4. Launch the application. Select "Allow" for every permission dialog shown on the Quest at the first launch (camera, headset camera, hand tracking). If denied, the camera image is not shown.
5. Confirm that the camera image is shown and that the HUD reports the left camera as 1280 x 1280 and the right camera as Playing. If the right camera cannot be started, it falls back to showing the single left image to both eyes.
6. Point the right Controller at the green cloth and press the right Index Trigger to pick the key color.
7. Press left X to switch from the Camera Default view to the chroma key view, and adjust the result with left Y, right B and the HSV controls.

### Display modes

| Mode | Description |
|---|---|
| `DownOnly` | Expands the largest green blob downward and shows what is in front of it. Green itself is transparent |
| `InFill` | Uses the same crop region as DownOnly and also shows the green region |
| `ChromaKey` | Ordinary chroma keying that makes the specified key color transparent |
| `InvChroma` | Shows only the range of the specified key color |
| `HandOnly` | Shows only the hand mask built from the Skeleton |

### Controller operations

| Input | Action |
|---|---|
| Left X | Toggle between Camera Default and the chroma key view |
| Left Y | Cycle through the 5 display modes |
| Right A | Toggle the HUD and key color preview |
| Right B | Next HSV / downsample preset |
| Right Index Trigger | Pick the key color from the camera image hit by the Ray |
| Left Stick up / down | Increase / decrease the Hue range |
| Left Stick right / left | Increase / decrease the Saturation range |
| Left Index Trigger / Left Grip | Increase / decrease the Value range |
| Right Stick up / down | Move forward / backward relative to the head direction |
| Right Stick left / right | Turn left / right around the head position |
| Right Grip + Right Stick up / down | Adjust the minimum blob pixel count for `DownOnly` / `InFill` |

The button assignments can be changed in `Controller Input` in the Inspector of `CropChromaKeyController`.

While the right Grip is held, movement and turning stop and the minimum blob pixel count adjustment takes priority.

## Privacy

Camera images obtained with the Passthrough Camera API are processed on the device. They are neither saved to files nor sent over the network.

## 5. Known Limitations

- At 1280 x 1280, the field of view of the Passthrough Camera is roughly 73° horizontal x 73° vertical by measurement and API values. It does not cover the entire display field of view of the Quest.
- Where the green cloth color cannot be detected, and under shadows, reflections, wrinkles and lighting changes, the cutout may have gaps or the background may remain.
- If the right camera fails to start at the same time, the left camera image is shown to both eyes.
- The hand mask approximates the area around the tracked hand joints with circles, so it does not match the actual outline.
- Showing hands, including `HandOnly`, requires the Hand Tracking permission and the left and right `OVRSkeleton`.
- This is a method inside a standalone Quest 3 application. It is not a feature that overlays onto the screen of another existing VR application.

## 6. License and Citation

This distribution is the result of personal research unrelated to Meta Platforms, Inc.; Meta and Meta Quest are trademarks of that company.

MIT License (Copyright (c) 2026 signs). See the bundled `LICENSE.md` for the full text.

### Derived from the Meta Passthrough Camera API samples

The bundled `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/LICENSE.txt` is the **MIT License**, Copyright (c) Meta Platforms, Inc. and its affiliates. The following files are redistributed under that license.

- `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/LICENSE.txt`
- `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/PassthroughCamera/Scripts/PassthroughCameraPermissions.cs`
- `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/PassthroughCamera/Scripts/PassthroughCameraDebugger.cs`
- `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/CameraToWorld/Scripts/CameraToWorldCameraCanvas.cs`
- `Assets/ChromaKeyOverlay/PassthroughCameraApiSamples/CameraToWorld/Scripts/CameraToWorldRayRenderer.cs`
- `Assets/ChromaKeyOverlay/Scripts/CanvasPosition.cs` (a derivative modified from a Meta sample)

The Meta XR SDK packages themselves are not included in the `.unitypackage`. Check the notices inside each installed package for its license and terms of use.

### Citing the research presentation

Kizashi Nakano and signs, “VR空間における現実の食品表示手法の検討” (A Study of Methods for Displaying Real Food in VR Space), Virtual Conference 2026 (バーチャル学会2026).

## 7. Contact

- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: @signs0302
