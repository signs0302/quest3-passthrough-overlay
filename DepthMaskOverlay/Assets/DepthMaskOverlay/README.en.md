# Depth Mask Overlay (深度マスク方式)

日本語: [README.md](README.md)

## 1. Overview

A Unity implementation for Meta Quest 3 that reads the table registered in Room Setup with the Meta MR Utility Kit (MRUK) and uses the depth from the Environment Depth API to show only the area above the table as passthrough. Real-world pixels that fall inside the table's box volume are identified from the depth and shown inside the virtual environment.

It is not limited to tableware and food; it can also show keyboards, tools and other objects on the table.

This distribution supports URP 17.3.0 (Universal 3D template) and the Built-in Render Pipeline (3D template).

## 2. Reference Versions and Target Device

This package was created from the following project configuration.

| Item | Version / State |
|---|---|
| Unity | 6000.3.13f1 |
| Universal RP | 17.3.0 (URP only) |
| Meta XR Core SDK | 74.0.2 |
| Meta MR Utility Kit | 74.0.2 |
| Meta XR Interaction SDK OVR | 74.0.3 |
| Meta XR Interaction SDK (transitive dependency) | 74.0.3 |
| XR Plug-in Management | 4.5.0 |
| Unity OpenXR | 1.14.2 |
| Unity OpenXR: Meta | 2.1.1 |
| Unity UI | 2.0.0 |
| Input System | 1.19.0 (the controls themselves use `OVRInput`) |
| Target device | Meta Quest 3 |
| Meta Horizon OS | Verified on v203 |

## 3. Required Packages and Settings

### 3.1 Create a new project

1. In Unity Hub, install Unity 6000.3.13f1 with Android Build Support, Android SDK & NDK Tools and OpenJDK.
2. Create a new project with the Unity 6000.3.13f1 Universal 3D (URP) or 3D (Built-in) template. When using URP, match URP 17.3.0.
3. Open `File > Build Profiles`, add an Android Build Profile and make it active.

### 3.2 Package Manager

Before importing the distribution package, install the following in `Window > Package Management > Package Manager`. Use `+ > Install package by name` in the Package Manager and specify the ID and version.

| Package ID | Version |
|---|---:|
| `com.meta.xr.sdk.core` | 74.0.2 |
| `com.meta.xr.mrutilitykit` | 74.0.2 |
| `com.meta.xr.sdk.interaction.ovr` | 74.0.3 |
| `com.unity.render-pipelines.universal` | 17.3.0 (URP only) |
| `com.unity.xr.management` | 4.5.0 |
| `com.unity.xr.openxr` | 1.14.2 |
| `com.unity.xr.meta-openxr` | 2.1.1 |
| `com.unity.ugui` | 2.0.0 |

Let the Package Manager resolve the transitive dependencies required by MRUK and the Meta XR Interaction SDK.

### 3.3 Supported render pipelines

For URP, set the following.

1. Set the URP Render Pipeline Asset in `Project Settings > Graphics`.
2. Set the URP Render Pipeline Asset in the Quality Level used for Android as well.
3. Set the Color Space to Linear.

For Built-in, use the 3D template. Installing `com.unity.render-pipelines.universal` and setting a URP Render Pipeline Asset are not needed. Set the Color Space to Linear.

The mask shader is a single SubShader that uses only `EnvironmentOcclusionBiRP.cginc` from the Meta XR Core SDK and `UnityCG.cginc`, so the same shader is rendered on both URP and Built-in. The URP package is not needed for Built-in. The Meta XR Core SDK is needed for both. Nothing needs to be added to Always Included Shaders.

### 3.4 OpenXR and Meta Quest

1. In the Android tab of `Project Settings > XR Plug-in Management`, check OpenXR. Leave `Initialize XR on Startup` enabled.
2. Select `OpenXR` on the left and, in the Android tab, add `Oculus Touch Controller Profile` and `Meta Quest Touch Plus Controller Profile` to the Interaction Profiles with `+`.
3. In the OpenXR Feature Groups, check the `Meta Quest` group. This enables `Meta Quest Support`, `Meta Quest: Session`, `Meta Quest: Camera (Passthrough)` and `Meta Quest: Occlusion`.
4. Enable `Meta XR Feature` and `Meta XR Subsampled Layout` in the `Meta XR` group.
5. Fix the Required items in the Meta XR Project Setup Tool. When run with the distributed scene open, Occlusion, Session and the three items in section 3.5 are set together.

### 3.5 Meta XR Project Settings

Open the Meta XR Project Setup Tool and fix the Required items for Android / Quest. Then confirm the following.

| Setting | Value |
|---|---|
| Passthrough Support | Supported |
| Scene Support | Required |
| Anchor Support | Enabled |
| Hand Tracking Support | Controllers Only |

The `OVRManager` in the distributed scene has Insight Passthrough enabled and the Tracking Origin set to Floor Level. `OVRPassthroughLayer` is Underlay / Reconstructed, and `EnvironmentDepthManager` is Hard Occlusion with Remove Hands disabled.

### 3.6 Android Player Settings

Set the following in `Project Settings > Player > Android`.

| Setting | Value |
|---|---|
| Scripting Backend | IL2CPP |
| Target Architectures | ARM64 |
| Minimum API Level | Android API Level 32 |
| Target API Level | Android API Level 32 |
| Graphics APIs | Vulkan, OpenGLES3 |

### 3.7 Android permissions

Confirm that the final merged AndroidManifest contains at least the following.

```xml
<uses-feature android:name="android.hardware.vr.headtracking"
              android:version="1"
              android:required="true" />
<uses-feature android:name="com.oculus.feature.PASSTHROUGH"
              android:required="true" />
<uses-permission android:name="com.oculus.permission.USE_SCENE" />
<uses-permission android:name="com.oculus.permission.USE_ANCHOR_API" />
<uses-permission android:name="horizonos.permission.USE_ANCHOR_API" />
```

`com.oculus.permission.USE_SCENE` is also requested at runtime by the controller.

## 4. From Import to Running on the Device

1. Complete the settings in section 3.
2. Import everything in `DepthMaskOverlay_v1.0.0.unitypackage` with `Assets > Import Package > Custom Package...`.
3. Open `Assets/DepthMaskOverlay/Scenes/DepthMaskOverlay.unity`.
4. Add this scene to the Scene List in `File > Build Profiles`.
5. Fix the Required items in the Meta XR Project Setup Tool.
6. Put the Quest 3 in developer mode and connect it to the PC.
7. Register the table you will use as TABLE in the Quest Space Setup.
8. Run `Build and Run`.

### First launch

1. Keep the headset connected to the internet on the first launch. The room data cannot be loaded until the app passes verification.
2. Allow all permission dialogs.
3. Right after launch, the virtual environment is shown in `TablePassthroughOverVr`. After about 3 seconds the room data is loaded and a passthrough opening appears on the table.
4. Press right grip + A to show the HUD and confirm that `DevResult` is `Success` and that TABLE is 1 or more. On failure, reload with left grip + X; if no table is registered, open Room Setup with left grip + Y.
5. If there are several tables, point the right controller's ray at one and press the right index trigger to select it.
6. Press A to switch to `VrOnly` / `PassthroughOnly` and compare the views.

The `Environment` object at the scene root is treated as the virtual environment: it is shown in `TablePassthroughOverVr` and `VrOnly` and hidden in `PassthroughOnly`. Put your own virtual environment under a root with this name. The names to match can be changed in `Virtual Scene Root Names` on `PassthroughTableMaskController`.

### Adding to your own scene

1. Prepare an `OVRCameraRig` (Insight Passthrough enabled, Tracking Origin set to Floor Level) and an `OVRPassthroughLayer` (Underlay, Reconstructed).
2. Place `Assets/DepthMaskOverlay/Prefabs/DepthMaskOverlay.prefab` at the root of the Hierarchy. `MRUK` is included in the prefab, so delete any duplicate `MRUK`.
3. Set `Reference Camera` on `PassthroughTableMaskController` to `OVRCameraRig/TrackingSpace/CenterEyeAnchor`. Leave the other references unchanged.
4. Put the virtual environment under a root named `Environment`. The bundled `Environment` can be deleted.
5. Use the same Project Settings and Build Profile from section 3 as the distributed scene.

## 5. Controls

| Input | Action |
|---|---|
| A | Switch the display mode in the order `TablePassthroughOverVr` → `VrOnly` → `PassthroughOnly` (starts in `TablePassthroughOverVr`) |
| Right grip + A | Show / hide the debug HUD |
| Right index trigger | Use the TABLE hit by the selection ray |
| B | Show / hide the selection ray |
| Right stick up / down | Move `MRUK.TrackingSpaceOffset` forward / backward along the horizontal gaze direction |
| Right stick left / right | Yaw-rotate `MRUK.TrackingSpaceOffset` around yourself |
| Y (hold) | Extend the range shown above the table (0 to 2 m) |
| X (hold) | Reduce the range shown above the table |
| Left grip + X | Reload the MRUK room data from the device |
| Left grip + Y | Open Room Setup and reload the room data when it finishes |
| Left X + Y + index trigger + grip (hold 1 s) | Reset Inside Alpha, the range above the table and the side trims to their defaults and delete the saved values |
| Left index trigger or left grip + left stick | Select a side relative to your facing direction (left / right / near / far); the trigger expands it outward and the grip shrinks it inward |
| Left stick up / down (without left trigger / grip) | Adjust the amount of VR left in the table opening (`Inside Alpha`) from 0 to 1. Up moves toward passthrough (0), down toward VR (1) |

`Inside Alpha`, the range above the table and the side trims are saved automatically on the headset and restored on the next launch. To stop saving, disable `Persist Adjustments` in the Inspector of `DepthMaskAdjustmentStore`. To delete the saved values, hold left X + Y + index trigger + grip for 1 second, use the `Clear Saved Adjustments` context menu of the same component, or uninstall the app.

When there are no saved values, the initial amount of VR left in the table opening is set by `Inside Alpha (table)` in `Assets/DepthMaskOverlay/Materials/PassthroughTableMaskMat.mat`. The opacity of VR outside the table is set by `Outside Alpha (VR)` in the same material. Normally leave it at 1.

The button assignments can be changed in `Controller Input` in the Inspector of `DepthMaskInput`.

To check the positions of the table anchors as wireframes, set `Spawn On Start` of `Player/AnchorPrefabSpawner_Wireframe` to `Current Room Only`. The wireframes do not follow right-stick movement. Normally leave it at `None`.

To test in an environment without an MRUK table, enable `Enable Fake Table` in the Inspector of `PassthroughTableMaskController` and press right grip + B to place a temporary table in front of you.

To show a helper's hands or objects up to the far side of the table, hold the left index trigger, select the far side with the left stick while watching the side name on the HUD and the ray, and expand it outward. If the room and the virtual environment are misaligned, adjust `TrackingSpaceOffset` with the right stick. Do not move `OVRCameraRig` or its `trackingSpace` directly, as this conflicts with MRUK World Lock.

## 6. Privacy

The room data registered in Room Setup (table anchors) and the depth from the Environment Depth API are read on the device. They are neither saved to files nor sent over the network.

## 7. Known Limitations and Notes

- Due to the resolution and edge accuracy of Environment Depth, the outlines of hands, tableware and the table may be coarse or partly missing.
- This is a presentation inside a Unity app running on the Quest 3 alone. It is not a feature that overlays onto another existing VR app.

## 8. License and Citation

This distribution is the result of personal research unrelated to Meta Platforms, Inc.; Meta and Meta Quest are trademarks of that company.

MIT License (Copyright (c) 2026 signs). See the bundled `LICENSE.md` for the full text.

This `.unitypackage` does not contain any files from `Packages/` of the Meta XR SDK or MRUK. The packages that users install from the Package Manager are subject to their respective providers' licenses. Files derived from Meta's samples are not included in this distribution either.

### Citing the research presentation

Kizashi Nakano and signs, “VR空間における現実の食品表示手法の検討” (Displaying Real Food in a Virtual Environment), Virtual Conference 2026 (バーチャル学会2026).

## 9. Contact

- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: @signs0302
