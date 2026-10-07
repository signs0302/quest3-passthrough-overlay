# 深度マスク方式（Depth Mask Method）

## 1. 概要

Room Setup で登録した机を Meta MR Utility Kit（MRUK）で読み取り、Environment Depth API の深度を使って、机の上部だけをパススルーとして表示する Unity／Meta Quest 3 向け実装です。机の直方体領域に含まれる実空間の画素を深度から判定し、その領域を VR 表示の中に見せます。

食器や食品に限らず、キーボードや工具など、机上の物体の表示にも利用できます。

この配布物は URP 専用です。Built-in Render Pipeline のプロジェクトでは動作しません。

## 2. 作成元のバージョン

次の値は、配布物を作成したプロジェクトの `ProjectVersion.txt`、`manifest.json`、`packages-lock.json` から確認したものです。この README 作成時点では、配布パッケージを別の新規プロジェクトへ導入した実機試験はまだ行っていません。

| 項目 | バージョン／状態 |
|---|---|
| Unity | 6000.3.13f1 |
| Universal RP | 17.3.0 |
| Meta XR Core SDK | 74.0.2 |
| Meta MR Utility Kit | 74.0.2 |
| Meta XR Interaction SDK OVR | 74.0.3 |
| Meta XR Interaction SDK（推移依存） | 74.0.2 |
| XR Plug-in Management | 4.5.0 |
| Unity OpenXR | 1.14.2 |
| Unity OpenXR: Meta | 2.1.1 |
| Unity UI | 2.0.0 |
| Input System | 1.19.0（操作本体は `OVRInput` を使用） |
| 対象実機 | Meta Quest 3 |
| Meta Horizon OS | 要確認 |

## 3. 必要なパッケージと設定

### 3.1 新規プロジェクトの作成

1. Unity Hub で Unity 6000.3.13f1 と Android Build Support、Android SDK & NDK Tools、OpenJDK を導入します。
2. Unity 6000.3.13f1 の Universal 3D（URP）テンプレートで新規プロジェクトを作ります。既存プロジェクトへ入れる場合も URP 17.3.0 が必要です。
3. `File > Build Profiles` を開き、Android 用 Build Profile を追加してアクティブにします。

### 3.2 Package Manager

配布パッケージを import する前に、`Window > Package Management > Package Manager` で次を導入します。Package Manager の `+ > Install package by name`（表記は Unity の版により異なる）から、ID とバージョンを指定してください。

| Package ID | バージョン |
|---|---:|
| `com.meta.xr.sdk.core` | 74.0.2 |
| `com.meta.xr.mrutilitykit` | 74.0.2 |
| `com.meta.xr.sdk.interaction.ovr` | 74.0.3 |
| `com.unity.render-pipelines.universal` | 17.3.0 |
| `com.unity.xr.management` | 4.5.0 |
| `com.unity.xr.openxr` | 1.14.2 |
| `com.unity.xr.meta-openxr` | 2.1.1 |
| `com.unity.ugui` | 2.0.0 |

MRUK と Meta XR Interaction SDK が要求する推移依存は Package Manager に解決させます。異なるバージョンの組み合わせは未確認です。

### 3.3 URP

1. `Project Settings > Graphics` に URP Render Pipeline Asset を設定します。
2. Android で使う Quality Level にも URP Render Pipeline Asset を設定します。
3. Color Space を Linear にします。

マスクシェーダは `Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl` を include するため、Core SDK と URP の両方が必須です。Always Included Shaders への追加は不要です。

### 3.4 OpenXR と Meta Quest

1. `Project Settings > XR Plug-in Management` の Android タブで OpenXR を有効にし、OpenXR Loader を使います。
2. OpenXR の Android 設定で Meta Quest feature group を有効にします。
3. 少なくとも Meta XR、Meta Quest、Meta Quest Camera（Passthrough）、Meta Quest Occlusion（Environment Depth）、Meta Quest Session、Oculus Touch Controller Profile、Meta Quest Touch Plus Controller Profile が有効であることを確認します。
4. 作成元では OpenXR Life Cycle と Meta XR Subsampled Layout も有効、XR Manager の Automatic Loading／Automatic Running はともに無効でした。同じ構成を再現したうえで Meta XR Project Setup Tool の検査を通してください。設定 UI 名が異なる場合は要確認です。

### 3.5 Meta XR Project Settings

Meta XR Project Setup Tool を開き、Android／Quest 向けの Required 項目を修正します。そのうえで次を確認します。

| 設定 | 値 |
|---|---|
| Passthrough Support | Supported |
| Scene Support | Required |
| Anchor Support | Enabled |
| Hand Tracking Support | Controllers Only |

配布シーン内の `OVRManager` は Insight Passthrough 有効、Tracking Origin は Floor Level です。`OVRPassthroughLayer` は Underlay／Reconstructed、`EnvironmentDepthManager` は Hard Occlusion／Remove Hands 無効です。

### 3.6 Android Player Settings

`Project Settings > Player > Android` で次を設定します。

| 設定 | 値 |
|---|---|
| Scripting Backend | IL2CPP |
| Target Architectures | ARM64 |
| Minimum API Level | Android API Level 32 |
| Target API Level | Android API Level 32 |
| Graphics APIs | Vulkan、OpenGLES3（作成元の順） |

Target API Level 32 は作成元の実値です。ストア提出要件や使用する SDK／Horizon OS に合わせて上げる場合は、別途実機確認が必要です。

### 3.7 Android 権限

最終的にマージされた AndroidManifest に、少なくとも次が含まれることを確認します。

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

`com.oculus.permission.USE_SCENE` はコントローラから実行時にも要求します。作成元の Manifest には `horizonos.permission.HEADSET_CAMERA` もありますが、この方式のコードでは Passthrough Camera API を使わないため必須とは確認できません。配布パッケージはプロジェクト固有の AndroidManifest を含めないので、Meta XR Project Setup Tool の生成／修正後にマージ結果を確認してください。

## 4. 導入から実機起動まで

1. 前節のパッケージと Project Settings をすべて設定し、Console のコンパイルエラーを解消します。
2. `Assets > Import Package > Custom Package...` を選び、`DepthMaskMethod_v1.0.0.unitypackage` を開きます。
3. Import ダイアログで表示された全ファイルを import します。有料アセットは含まれていません。
4. `Assets/_Project/Scenes/Dist/DepthMaskMethod.unity` を開きます。
5. Hierarchy に `OVRCameraRig`、`MRUK`、`EnvironmentDepthManager`、`PassthroughMaskSphere`、`PassthroughTableMaskController` があることを確認します。
6. `File > Build Profiles` の Scene List に `DepthMaskMethod.unity` を追加し、有効にします。テスト時はこのシーンを先頭にします。
7. Meta XR Project Setup Tool をもう一度実行し、Android の Required 項目が残っていないことを確認します。
8. Quest 3 を開発者モードにし、USB デバッグを許可して PC へ接続します。
9. Quest の Room Setup／Space Setup で実際に使う机を TABLE として登録します。机を登録していないとマスク対象を取得できません。
10. Android Build Profile から `Build and Run` を実行します。
11. 起動後は約 3 秒待ちます。コントローラが MRUK の部屋情報を端末から読み込みます。HUD の `DevResult` が Success になり、TABLE が表示されることを確認します。
12. TABLE が複数ある場合は、右コントローラのレイを机へ向け、右人差し指トリガーで使用する机を選びます。
13. A ボタンで `TablePassthroughOverVr` に切り替え、机上部だけがパススルーになることを確認します。

シーンのルートにある `Environment`、`FAE`、または `FAE_` で始まる名前のオブジェクトは仮想環境として扱われ、`TablePassthroughOverVr` と `VrOnly` では表示、`PassthroughOnly` では非表示になります。自分の仮想環境を使うときは、その名前のルートの下に置いてください。表示モードで切り替えたくないオブジェクトには、これらの名前を付けないでください。

Room Setup が未実施または古い場合は Y ボタンで OS の Room Setup を開けます。戻った後に MRUK を再読み込みします。

## 5. 操作

| 入力 | 動作 |
|---|---|
| A | `PassthroughOnly` → `TablePassthroughOverVr` → `VrOnly` の順に表示モードを切り替える |
| 右グリップ + A | デバッグ HUD を表示／非表示にする |
| 右人差し指トリガー | 選択レイが当たっている TABLE を使用対象にする |
| X | MRUK の部屋情報を端末から再読み込みする |
| Y | Room Setup を開き、完了後に部屋情報を再読み込みする |
| 右スティック上下（右グリップなし） | `MRUK.TrackingSpaceOffset` を視線の水平前後へ移動する |
| 右スティック左右（右グリップなし） | `MRUK.TrackingSpaceOffset` を自分の周りにヨー回転する |
| 右グリップ + 右スティック上下 | 机から上へ見せる範囲を 0～2 m で調整する |
| 左スティック左／右／下／上 | 調整する側面 `W-`／`W+`／`D-`／`D+` を選ぶ |
| 左人差し指トリガー | 左スティックで選んだ側面を外へ広げる |
| 左グリップ | 左スティックで選んだ側面を内へ縮める |
| B | デバッグ用 Fake Table が設定されている場合だけ、視線前方へ移動する |

介助者の手や物を机の奥側まで見せたい場合は、HUD の `D-`／`D+` とレイ表示を見ながら、奥側に対応する側面を左スティックで選択し、左人差し指トリガーで広げます。部屋と VR 空間の位置がずれる場合は、右スティックで `TrackingSpaceOffset` を調整します。MRUK World Lock と競合するため、`OVRCameraRig` やその `trackingSpace` を直接動かさないでください。

## プライバシー

Room Setup で登録された部屋の情報（机のアンカー）と Environment Depth API の深度を端末内で読み取ります。これらをファイルに保存したり、ネットワークで送信したりしません。デバッグ HUD には部屋やアンカーの名前が表示されます。

## 6. 既知の制約と注意

- パススルーは VR 描画の Underlay にあるため、VR 側の描画内容によっては机上が半透明に見えます。
- Environment Depth の解像度と境界精度により、手、食器、机の輪郭が粗くなったり欠けたりします。
- Quest 3 単体で実行する Unity アプリ内の表現です。既存の別 VR アプリへ重畳する機能ではありません。
- Environment Depth を有効にしたまま Quest のユニバーサルメニューやスクリーンショットを使うと不安定になる場合があります。この実装はフォーカス喪失時に深度とマスクを止め、表示モードが必要なときだけ深度を有効にします。
- `AnchorPrefabSpawner_Wireframe` は作成元シーンでは起動時 spawn が無効です。TABLE 選択自体は MRUK アンカーから行います。
- 作成元シーンの MRUK Data Source は `DeviceWithPrefabFallback` ですが、起動時自動ロードは無効で、コントローラは `LoadSceneFromDevice(false)` を明示的に呼びます。配布版を厳密な `Device` 設定へ変更するかは要確認です。
- Horizon OS の動作確認バージョンと、新規プロジェクトへ import 後の Quest 3 実機試験は要確認です。

## 7. ライセンスと引用

この配布物は Meta Platforms, Inc. とは関係のない個人の研究成果であり、Meta および Meta Quest は同社の商標です。

自作部分は MIT License（Copyright (c) 2026 さいんす）。全文は同梱の LICENSE ファイル（`Assets/_Project/Dist/LICENSE_DepthMaskMethod.txt`）を参照してください。

この `.unitypackage` は Meta XR SDK や MRUK の `Packages/` 内ファイルを含みません。利用者が Package Manager から導入する各パッケージには、それぞれの提供元ライセンスが適用されます。Meta のサンプル由来ファイルもこの配布物には含まれていません。

研究・発表で利用する場合は、次を引用してください。

> 中野萌士，さいんす，「VR空間における現実の食品表示手法の検討」，バーチャル学会2026．

連絡先:

- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: @signs0302
