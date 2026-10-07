# クロマキー方式（Chroma Key Method）

## 1. 概要

Passthrough Camera API で取得した Meta Quest 3 のカメラ画像から緑布を検出し、緑布より手前にある食器や手を仮想空間へ表示する Unity 実装です。緑領域の最大ブロブ、下方向への領域拡張、クロマキー、手 Skeleton から生成したマスクを組み合わせます。

食器や食品に限らず、キーボードや工具など、机上の物体の表示にも利用できます。

配布シーンは `Assets/_Project/Scenes/Dist/ChromaKeyMethod.unity` です。有料の仮想環境を取り除いているため、背景は `Skybox_Procedural.mat` による Skybox だけになります。必要な仮想環境は利用者自身のアセットで追加してください。

## 2. 基準バージョンと対象機器

この package は次のプロジェクト構成から作成しています。別バージョンでの互換性は未確認です。

| 項目 | バージョン / 設定 |
|---|---|
| Unity | 2022.3.58f1 |
| Render Pipeline | Built-in Render Pipeline |
| Meta XR Mixed Reality Utility Kit | 83.0.4 |
| Meta XR Core SDK | 83.0.4（MRUK からの依存） |
| Meta XR Interaction SDK | 83.0.4（Interaction SDK OVR からの依存） |
| Meta XR Interaction SDK OVR | 83.0.4 |
| OpenXR Plugin | 1.14.2 |
| XR Plug-in Management | 4.5.0 |
| Input System | 1.11.2 |
| Unity UI | 1.0.0 |
| 対象機器 | Meta Quest 3 |
| Meta Horizon OS | **v83 以降が必須**。動作確認した実機の具体的なバージョンは要確認 |

1280 x 1280 の Passthrough Camera 解像度を要求するため、Horizon OS v83 以降と MRUK 83 系を前提とします。配布用 package を別プロジェクトへ導入した状態での実機再確認は未実施です。

## 3. 新規プロジェクトへの導入

以下を順番どおりに行ってください。Project Settings は `.unitypackage` では移行されないため、手動設定が必要です。

### 3.1 プロジェクトを用意する

1. Unity Hub で Unity 2022.3.58f1 の 3D（Built-in Render Pipeline）プロジェクトを作成します。
2. Build Settings で Platform を Android に切り替えます。
3. Package Manager で次を導入します。
   - `com.meta.xr.mrutilitykit` 83.0.4
   - `com.meta.xr.sdk.interaction.ovr` 83.0.4
   - `com.unity.xr.management` 4.5.0
   - `com.unity.xr.openxr` 1.14.2
   - Unity UI 1.0.0
4. Package Manager が Meta XR Core SDK 83.0.4、Meta XR Interaction SDK 83.0.4、Input System 1.11.2 も解決したことを確認します。
5. Unity の再起動や Input System backend の切替を求められた場合は、ダイアログに従ってください。

### 3.2 `.unitypackage` を取り込む

1. `Assets > Import Package > Custom Package...` を選びます。
2. この package は必要な Meta Passthrough Camera API サンプルファイルだけを含みます。Meta サンプル一式を別途 import すると同じパスのファイルが競合する可能性があるため、先にバックアップを取り、内容を比較してください。
3. `ChromaKeyMethod_v1.0.0.unitypackage` を選び、含まれるファイルをすべて import します。
4. Console に compile error や Missing Script がないことを確認します。

### 3.3 XR と Meta XR を設定する

1. `Project Settings > XR Plug-in Management` を開き、Android で OpenXR を使用できる状態にします。
2. `Project Settings > XR Plug-in Management > OpenXR` の Android 設定で、少なくとも次を有効にします。
   - Meta XR Feature
   - Oculus Touch Controller Profile
3. Meta XR Project Setup Tool を開き、Android / Quest 向けの必須項目を適用します。自動修正の内容は、既存プロジェクトの設定を壊さないか確認してから適用してください。
4. Meta XR Project Config で次を確認します。
   - Passthrough Camera Access: 有効
   - Insight Passthrough Support: 有効
   - Hand Tracking Support: Controllers And Hands
5. 配布シーン内の `[BuildingBlock] Camera Rig` にある `OVRManager` は、Insight Passthrough と Simultaneous Hands and Controllers を使う構成です。import 後に Inspector で値が保持されていることを確認します。

### 3.4 Android Player を設定する

`Project Settings > Player > Android` で次を設定します。

| 項目 | 基準値 |
|---|---|
| Scripting Backend | IL2CPP |
| Target Architectures | ARM64 |
| Minimum API Level | API Level 32（元プロジェクトの値） |
| Target API Level | API Level 32（元プロジェクトの値。配布・ストア要件に合わせて更新すること） |
| Graphics API | Vulkan |
| Stereo Rendering | Multiview |

### 3.5 Android 権限を設定する

最終的に merge された AndroidManifest に、少なくとも次の宣言が入るようにします。

```xml
<uses-permission android:name="android.permission.CAMERA" />
<uses-permission android:name="horizonos.permission.HEADSET_CAMERA" />
<uses-feature android:name="oculus.software.handtracking" android:required="false" />
<uses-permission android:name="com.oculus.permission.HAND_TRACKING" />
```

`CameraPermissionBootstrap.cs` が Scene load 後に自動起動し、CAMERA と HEADSET_CAMERA だけを実行時に要求します。この script を GameObject に付ける必要はありません。

既存の custom AndroidManifest がある場合は、package 側の設定で置換せず、必要な行だけを統合してください。現在の配布 package は元プロジェクト固有の Manifest、Gradle templates、`FixLauncherGradle.cs` を含みません。

### 3.6 クロマキー shader をビルドへ含める

`CropChromaKeyController` は shader を名前で検索するため、ファイルを import しただけでは build stripping の対象になる可能性があります。

1. `Project Settings > Graphics` を開きます。
2. `Always Included Shaders` の `+` を押します。
3. `Assets/_Project/Shaders/CK_CropChromaKey.shader` を登録します。
4. Inspector または shader ファイルで shader 名が `Hidden/CK/CropChromaKey` であることを確認します。

`UI/Default Always On Top` は `UIAlwaysOnTop.mat` から参照されますが、同梱の `UIAlwaysOnTop.shader` と material が存在することも確認してください。

### 3.7 Scene を Build Settings に追加する

1. `Assets/_Project/Scenes/Dist/ChromaKeyMethod.unity` を開きます。
2. 背景が Skybox のみで、`Apartment` や `FAE` という環境ルートがないことを Hierarchy で確認します。
3. `File > Build Settings...` を開きます。
4. `Add Open Scenes` で `ChromaKeyMethod.unity` を追加します。
5. この Scene を起動 Scene にする場合は Scenes In Build の先頭へ移動します。

## 4. Quest 3 で使う

1. Quest 3 を Horizon OS v83 以降へ更新します。
2. Link 経由ではなく、Android application として Quest 3 実機へ build / install します。
3. 食器と手を見せたい範囲の下に、しわと影をできるだけ減らした緑布を敷きます。
4. application を起動し、Camera、Headset Camera、Hand Tracking の permission dialog が出た場合は許可します。
5. カメラ画像が表示され、HUD の左カメラが 1280 x 1280、右カメラが Playing になっていることを確認します。右カメラを開始できない場合は左画像 1 枚の両眼表示へフォールバックします。
6. 右 Controller を緑布へ向け、右 Index Trigger でキー色を取得します。
7. 左 X で Camera Default 表示からクロマキー処理表示へ切り替え、左 Y、右 B、HSV 操作で見え方を調整します。

### 表示モード

| モード | 内容 |
|---|---|
| `DownOnly` | 最大の緑ブロブを下方向へ広げ、その手前を表示。緑自体は透過 |
| `InFill` | DownOnly と同じ crop 領域を使い、緑領域も表示 |
| `ChromaKey` | 指定したキー色を透過する通常クロマキー |
| `InvChroma` | 指定したキー色の範囲だけを表示 |
| `HandOnly` | Skeleton から作った手マスク部分だけを表示 |

### Controller 操作

| 入力 | 動作 |
|---|---|
| 左 X | Camera Default / クロマキー処理表示の切替 |
| 左 Y | 5 つの表示モードを順番に切替 |
| 右 A | HUD とキーカラープレビューの表示切替 |
| 右 B | HSV / downsample のプリセットを次へ |
| 右 Index Trigger | Ray が当たったカメラ画像からキー色を取得 |
| 左 Stick 上 / 下 | Hue 範囲を増加 / 減少 |
| 左 Stick 右 / 左 | Saturation 範囲を増加 / 減少 |
| 左 Index Trigger / 左 Grip | Value 範囲を増加 / 減少 |
| 右 Stick 上下 | 頭の向きを基準に前後移動 |
| 右 Stick 左右 | 頭位置を中心に左右旋回 |
| 右 Grip + 右 Stick 上下 | `DownOnly` / `InFill` の最小ブロブ画素数を調整 |

右 Grip 中は移動・旋回を止め、最小ブロブ画素数の調整を優先します。

## プライバシー

Passthrough Camera API で取得したカメラ画像は端末内で処理します。画像をファイルに保存したり、ネットワークで送信したりしません。

## 5. 既知の制約

- 1280 x 1280 時の Passthrough Camera の視野角は実測・API 値でおよそ水平 73° x 垂直 73°です。Quest の表示視野全体を覆うものではありません。
- 緑布の色を検出できない部分、影、反射、しわ、照明変化では切り抜きが欠けたり、背景が残ったりします。
- 右カメラの同時起動に失敗した場合は、左カメラ画像を両眼へ表示します。
- 手マスクは tracked hand joints の周囲を円で近似するため、実際の輪郭とは一致しません。
- `HandOnly` を含む手表示には Hand Tracking permission と左右の `OVRSkeleton` が必要です。
- Quest 3 単体 application 内の方式です。既存の別 VR application の画面へ重畳する機能ではありません。
- 配布用 Scene は有料環境を含まず、背景は Skybox だけです。
- CAMERA と HEADSET_CAMERA だけを要求する変更後の Quest 3 実機確認は要確認です。
- 空の別プロジェクトでの import、Android build、Quest 3 実機確認は要実施です。

## 6. ライセンスと引用

この配布物は Meta Platforms, Inc. とは関係のない個人の研究成果であり、Meta および Meta Quest は同社の商標です。

### 自作部分

自作部分は MIT License（Copyright (c) 2026 さいんす）。全文は同梱の LICENSE ファイル（`Assets/_Project/Dist/LICENSE_ChromaKeyMethod.txt`）を参照してください。

### Meta Passthrough Camera API サンプル由来

同梱の `Assets/PassthroughCameraApiSamples/LICENSE.txt` は **MIT License**、Copyright (c) Meta Platforms, Inc. and its affiliates です。次のファイルを同ライセンスの対象として再配布します。

- `Assets/PassthroughCameraApiSamples/LICENSE.txt`
- `Assets/PassthroughCameraApiSamples/PassthroughCamera/Prefabs/WebCamTextureManagerPrefab.prefab`
- `Assets/PassthroughCameraApiSamples/PassthroughCamera/Scripts/PassthroughCameraPermissions.cs`
- `Assets/PassthroughCameraApiSamples/PassthroughCamera/Scripts/PassthroughCameraDebugger.cs`
- `Assets/PassthroughCameraApiSamples/CameraToWorld/Scripts/CameraToWorldCameraCanvas.cs`
- `Assets/PassthroughCameraApiSamples/CameraToWorld/Scripts/CameraToWorldRayRenderer.cs`
- `Assets/PassthroughCameraApiSamples/CameraToWorld/Materials/CameraToWorldRed.mat`
- `Assets/_Project/Scripts/CanvasPosition.cs`（Meta サンプルを改変した派生ファイル）

Meta XR SDK packages 自体は `.unitypackage` に含みません。各 package のライセンスと利用条件は、導入した package 内の表示を確認してください。

### 研究発表を引用する場合

中野萌士，さいんす，「VR空間における現実の食品表示手法の検討」，バーチャル学会2026．

## 7. 連絡先

- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: @signs0302
