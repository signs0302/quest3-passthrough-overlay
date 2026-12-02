# Quest 3 Passthrough Display Methods

日本語: [README.md](README.md)

Unity implementations for showing objects on a table, including food (and keyboards, tools and so on), in a virtual environment using a Meta Quest 3 alone.

## Comparison of the Methods

| Method | How it works | Preparation | Unity / Render Pipeline | Meta XR SDK | Target device |
|---|---|---|---|---|---|
| Chroma Key Overlay | Cuts out objects and hands from Passthrough Camera API images using a green cloth as the cue | Lay a green cloth under the display area | Unity 2022.3.58f1 / Built-in Render Pipeline or URP | MRUK 201.0.0, Core and Interaction SDK OVR 207.0.1 | Meta Quest 3 (Horizon OS v83 or later) |
| Depth Mask Overlay | Gets the table with MRUK and shows only the area above the table using the depth from the Environment Depth API | Register the table as TABLE in Room Setup | Unity 6000.3.13f1 / URP 17.3.0 or Built-in Render Pipeline | Core and MRUK 74.0.2, Interaction SDK OVR 74.0.3 | Meta Quest 3 (Horizon OS v203) |

## Download

Each Release on [GitHub Releases](https://github.com/signs0302/quest3-passthrough-overlay/releases) has the two `.unitypackage` files attached. Use `ChromaKeyOverlay_v1.0.0.unitypackage` with Unity 2022.3.58f1 and `DepthMaskOverlay_v1.0.0.unitypackage` with Unity 6000.3.13f1.

## Setup Flow

1. Create a project with the Unity version and Render Pipeline that match the method you use.
2. Install the required packages, such as the Meta XR SDK, at the versions listed in each README.
3. Get the matching `.unitypackage` from the Release and import all of its files.
4. Configure XR, Meta XR and Android, and build the distributed scene for the Quest 3.

For the detailed steps, see the [Chroma Key Overlay README](ChromaKeyOverlay/README.en.md) and the [Depth Mask Overlay README](DepthMaskOverlay/README.en.md).

## Verification

For both methods, the distribution package was imported into a separate new project, built, and checked on a Quest 3 (Horizon OS v203).

## License

Original work is under the [MIT License](LICENSE). Files derived from Meta's Passthrough Camera API samples are covered by the licenses listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Citation

Kizashi Nakano and signs, “VR空間における現実の食品表示手法の検討” (Displaying Real Food in a Virtual Environment), Virtual Conference 2026 (バーチャル学会2026).

[Project page](https://signs0302.github.io/ukemochi/vconf2026_en.html)

## Contact

- Author: Kizashi Nakano
- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: [@signs0302](https://x.com/signs0302)
