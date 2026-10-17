# 深度マスク方式（Depth Mask Overlay）

## 1. 概要

Room Setup で登録した机を Meta MR Utility Kit（MRUK）で読み取り、Environment Depth API の深度を使って、机の上部だけをパススルーとして表示する Unity／Meta Quest 3 向け実装です。机の直方体領域に含まれる実空間の画素を深度から判定し、その領域を VR 表示の中に見せます。

食器や食品に限らず、キーボードや工具など、机上の物体の表示にも利用できます。

この配布物は URP 17.3.0（Universal 3D テンプレート）と Built-in Render Pipeline（3D テンプレート）に対応します。

## 2. 基準バージョンと対象機器

この package は次のプロジェクト構成から作成しています。

| 項目 | バージョン／状態 |
|---|---|
| Unity | 6000.3.13f1 |
| Universal RP | 17.3.0（URP のときのみ） |
| Meta XR Core SDK | 74.0.2 |
| Meta MR Utility Kit | 74.0.2 |
| Meta XR Interaction SDK OVR | 74.0.3 |
| Meta XR Interaction SDK（推移依存） | 74.0.3 |
| XR Plug-in Management | 4.5.0 |
| Unity OpenXR | 1.14.2 |
| Unity OpenXR: Meta | 2.1.1 |
| Unity UI | 2.0.0 |
| Input System | 1.19.0（操作本体は `OVRInput` を使用） |
| 対象実機 | Meta Quest 3 |
| Meta Horizon OS | v203 で動作確認 |

## 3. 必要なパッケージと設定

### 3.1 新規プロジェクトの作成

1. Unity Hub で Unity 6000.3.13f1 と Android Build Support、Android SDK & NDK Tools、OpenJDK を導入します。
2. Unity 6000.3.13f1 の Universal 3D（URP）または 3D（Built-in）テンプレートで新規プロジェクトを作ります。URP を使う場合は URP 17.3.0 に合わせます。
3. `File > Build Profiles` を開き、Android 用 Build Profile を追加してアクティブにします。

### 3.2 Package Manager

配布パッケージを import する前に、`Window > Package Management > Package Manager` で次を導入します。Package Manager の `+ > Install package by name` から、ID とバージョンを指定してください。

| Package ID | バージョン |
|---|---:|
| `com.meta.xr.sdk.core` | 74.0.2 |
| `com.meta.xr.mrutilitykit` | 74.0.2 |
| `com.meta.xr.sdk.interaction.ovr` | 74.0.3 |
| `com.unity.render-pipelines.universal` | 17.3.0（URP のときのみ） |
| `com.unity.xr.management` | 4.5.0 |
| `com.unity.xr.openxr` | 1.14.2 |
| `com.unity.xr.meta-openxr` | 2.1.1 |
| `com.unity.ugui` | 2.0.0 |

MRUK と Meta XR Interaction SDK が要求する推移依存は Package Manager に解決させます。

### 3.3 対応レンダーパイプライン

URP では次を設定します。

1. `Project Settings > Graphics` に URP Render Pipeline Asset を設定します。
2. Android で使う Quality Level にも URP Render Pipeline Asset を設定します。
3. Color Space を Linear にします。

Built-in では 3D テンプレートを使用します。`com.unity.render-pipelines.universal` の導入と URP Render Pipeline Asset の設定は不要です。Color Space は Linear にします。

マスクシェーダには URP 用と Built-in 用の SubShader があり、それぞれ Meta XR Core SDK の `EnvironmentOcclusionURP.hlsl` と `EnvironmentOcclusionBiRP.cginc` を使用します。使用中のレンダーパイプラインに対応する SubShader が選ばれるため、URP パッケージは Built-in では不要です。Meta XR Core SDK はどちらでも必要です。Always Included Shaders への追加は不要です。

### 3.4 OpenXR と Meta Quest

1. `Project Settings > XR Plug-in Management` の Android タブで OpenXR にチェックを入れます。`Initialize XR on Startup` は有効のままにします。
2. 左の `OpenXR` を選び、Android タブの Interaction Profiles に `+` から `Oculus Touch Controller Profile` と `Meta Quest Touch Plus Controller Profile` を追加します。
3. OpenXR Feature Groups で `Meta Quest` グループにチェックを入れます。`Meta Quest Support`、`Meta Quest: Session`、`Meta Quest: Camera (Passthrough)`、`Meta Quest: Occlusion` が有効になります。
4. `Meta XR` グループの `Meta XR Feature` と `Meta XR Subsampled Layout` を有効にします。
5. Meta XR Project Setup Tool の Required を修正します。配布シーンを開いた状態で実行すると、Occlusion と Session、3.5 節の 3 項目も一緒に設定されます。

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
| Graphics APIs | Vulkan、OpenGLES3 |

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

`com.oculus.permission.USE_SCENE` はコントローラから実行時にも要求します。

## 4. 導入から実機起動まで

1. 3 章の設定を済ませます。
2. `Assets > Import Package > Custom Package...` で `DepthMaskOverlay_v1.0.0.unitypackage` をすべて import します。
3. `Assets/DepthMaskOverlay/Scenes/DepthMaskOverlay.unity` を開きます。
4. `File > Build Profiles` の Scene List にこのシーンを追加します。
5. Meta XR Project Setup Tool の Required を解消します。
6. Quest 3 を開発者モードにして PC に接続します。
7. Quest の Space Setup で使う机を TABLE として登録します。
8. `Build and Run` を実行します。

### 初回起動

1. 初回起動時はヘッドセットをインターネットに接続しておきます。アプリの検証が通らないと部屋情報を取得できません。
2. 許可ダイアログはすべて許可します。
3. 起動直後は `TablePassthroughOverVr` で VR の環境が表示されます。約 3 秒で部屋情報が読み込まれ、机の上にパススルーの穴が開きます。
4. 右グリップ + A で HUD を出し、`DevResult` が `Success`、TABLE が 1 以上であることを確認します。失敗時は左グリップ + X で再読み込み、机が未登録なら左グリップ + Y で Room Setup を開きます。
5. 机が複数あるときは、右コントローラのレイを向けて右人差し指トリガーで選びます。
6. A で `VrOnly`／`PassthroughOnly` に切り替え、表示を見比べられます。

シーンのルートにある `Environment` は仮想環境として扱われ、`TablePassthroughOverVr` と `VrOnly` で表示、`PassthroughOnly` で非表示になります。自分の仮想環境はこの名前のルートの下に置きます。判定する名前は `PassthroughTableMaskController` の `Virtual Scene Root Names` で変えられます。

### 自分のシーンに追加する

1. `OVRCameraRig`（Insight Passthrough 有効、Tracking Origin は Floor Level）と `OVRPassthroughLayer`（Underlay、Reconstructed）を用意します。
2. `Assets/DepthMaskOverlay/Prefabs/DepthMaskOverlay.prefab` を Hierarchy のルートに置きます。`MRUK` は prefab に含まれるので、重複する `MRUK` は削除します。
3. `PassthroughTableMaskController` の `Reference Camera` に `OVRCameraRig/TrackingSpace/CenterEyeAnchor` を設定します。他の参照は変えません。
4. 仮想環境は `Environment` という名前のルートの下に置きます。同梱の `Environment` は削除してかまいません。
5. 3 章の Project Settings と Build Profile は配布シーンと同じにします。

## 5. 操作

| 入力 | 動作 |
|---|---|
| A | `TablePassthroughOverVr` → `VrOnly` → `PassthroughOnly` の順に表示モードを切り替える（起動時は `TablePassthroughOverVr`） |
| 右グリップ + A | デバッグ HUD を表示／非表示にする |
| 右人差し指トリガー | 選択レイが当たっている TABLE を使用対象にする |
| B | 選択レイを表示／非表示にする |
| 右スティック上下 | `MRUK.TrackingSpaceOffset` を視線の水平前後へ移動する |
| 右スティック左右 | `MRUK.TrackingSpaceOffset` を自分の周りにヨー回転する |
| Y（押している間） | 机から上へ見せる範囲を広げる（0～2 m） |
| X（押している間） | 机から上へ見せる範囲を狭める |
| 左グリップ + X | MRUK の部屋情報を端末から再読み込みする |
| 左グリップ + Y | Room Setup を開き、完了後に部屋情報を再読み込みする |
| 左 X + Y + 人差し指トリガー + グリップ（1 秒長押し） | Inside Alpha、机から上へ見せる範囲、側面トリムを初期値に戻し、保存値を消す |
| 左人差し指トリガーまたは左グリップ + 左スティック | 自分から見た向き（左／右／手前／奥）の側面を選び、トリガーで外へ広げ、グリップで内へ縮める |
| 左スティック上下（左トリガー／グリップなし） | 机の穴に残す VR の割合（`Inside Alpha`）を 0～1 で調整する。上でパススルー側（0）、下で VR 側（1）へ動く |

`Inside Alpha`、机から上へ見せる範囲、側面トリムの調整値はヘッドセット内に自動保存され、次回起動時に復元されます。保存を止めるには `PassthroughTableMaskController` の Inspector で `Persist Adjustments` を無効にします。保存値を消すには左 X + Y + 人差し指トリガー + グリップを 1 秒長押しするか、同コンポーネントの右クリックメニュー `Clear Saved Adjustments` を使うか、アプリをアンインストールします。

保存値が無いとき、机の穴に残す VR の割合の初期値は `Assets/DepthMaskOverlay/Materials/PassthroughTableMaskMat.mat` の `Inside Alpha (table)` で設定します。机の外の VR の不透明度は同じマテリアルの `Outside Alpha (VR)` で設定します。通常は 1 のままにします。

ボタン割り当ては `PassthroughTableMaskController` の Inspector の `Controller Input` で変更できます。

机のアンカーの位置をワイヤーフレームで確認したいときは、`Player/AnchorPrefabSpawner_Wireframe` の `Spawn On Start` を `Current Room Only` にします。ワイヤーフレームは右スティックの移動には追従しません。通常は `None` のままにします。

MRUK の机が無い環境で動作を確かめたいときは、`PassthroughTableMaskController` の Inspector で `Enable Fake Table` を有効にし、右グリップ + B で仮の机を視線前方に置きます。

介助者の手や物を机の奥側まで見せたい場合は、HUD の側面名とレイ表示を見ながら、左人差し指トリガーを握ったまま左スティックで奥側の側面を選び、外へ広げます。部屋と VR 空間の位置がずれる場合は、右スティックで `TrackingSpaceOffset` を調整します。MRUK World Lock と競合するため、`OVRCameraRig` やその `trackingSpace` を直接動かさないでください。

## 6. プライバシー

Room Setup で登録された部屋の情報（机のアンカー）と Environment Depth API の深度を端末内で読み取ります。これらをファイルに保存したり、ネットワークで送信したりしません。

## 7. 既知の制約と注意

- Environment Depth の解像度と境界精度により、手、食器、机の輪郭が粗くなったり欠けたりします。
- Quest 3 単体で実行する Unity アプリ内の表現です。既存の別 VR アプリへ重畳する機能ではありません。

## 8. ライセンスと引用

この配布物は Meta Platforms, Inc. とは関係のない個人の研究成果であり、Meta および Meta Quest は同社の商標です。

MIT License（Copyright (c) 2026 さいんす）。全文は同梱の `LICENSE.md` を参照してください。

この `.unitypackage` は Meta XR SDK や MRUK の `Packages/` 内ファイルを含みません。利用者が Package Manager から導入する各パッケージには、それぞれの提供元ライセンスが適用されます。Meta のサンプル由来ファイルもこの配布物には含まれていません。

### 研究発表を引用する場合

中野萌士，さいんす，「VR空間における現実の食品表示手法の検討」，バーチャル学会2026．

## 9. 連絡先

- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: @signs0302
