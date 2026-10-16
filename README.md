# Quest 3 パススルー表示方式

Meta Quest 3 単体で、食品を含む机上の物体（キーボードや工具など）を VR 空間に表示するための Unity 実装です。バーチャル学会2026の予稿に用いた、Meta とは関係のない非公式な個人の研究成果です。

## 方式の比較

| 方式 | 仕組み | 事前準備 | Unity / Render Pipeline | Meta XR SDK | 対象機器 |
|---|---|---|---|---|---|
| クロマキー方式 | Passthrough Camera API の画像から緑布を手がかりに物体や手を切り出す | 表示範囲の下に緑布を敷く | Unity 2022.3.58f1 / Built-in Render Pipeline または URP | 83.0.4 | Meta Quest 3（Horizon OS v83 以降） |
| 深度マスク方式 | MRUK で机を取得し、Environment Depth API の深度で机の上部だけを表示する | Room Setup で机を TABLE として登録する | Unity 6000.3.13f1 / URP 17.3.0 または Built-in Render Pipeline | Core・MRUK 74.0.2、Interaction SDK OVR 74.0.3 | Meta Quest 3（Horizon OS v203） |

## ダウンロード

[GitHub Releases](https://github.com/signs0302/quest3-passthrough-overlay/releases) の各 Release に、2 つの `.unitypackage` を添付します。`ChromaKeyOverlay_v1.0.0.unitypackage` は Unity 2022.3.58f1、`DepthMaskOverlay_v1.0.0.unitypackage` は Unity 6000.3.13f1 で使用してください。

## 導入の流れ

1. 使用する方式に対応した Unity バージョンと Render Pipeline でプロジェクトを作成します。
2. 各 README に記載されたバージョンの Meta XR SDK など、必要なパッケージを導入します。
3. Release から対応する `.unitypackage` を取得し、全ファイルを import します。
4. XR、Meta XR、Android の設定を行い、配布シーンを Quest 3 向けに build します。

詳しい手順は [クロマキー方式の README](ChromaKeyOverlay/README.md) と [深度マスク方式の README](DepthMaskOverlay/README.md) を参照してください。

## 動作確認

どちらの方式も、配布パッケージを別の新規プロジェクトへ import して build し、Quest 3（Horizon OS v203）で確認しています。

## ライセンス

自作部分は [MIT License](LICENSE) です。Meta の Passthrough Camera API サンプル由来のファイルには、[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) に記載したライセンスが適用されます。

## 引用

中野萌士，さいんす，「VR空間における現実の食品表示手法の検討」，バーチャル学会2026．

[プロジェクトページ](https://signs0302.github.io/ukemochi/vconf2026.html)

## 連絡先

- Author: signs
- Email: kizashi@cyber.t.u-tokyo.ac.jp
- X: [@signs0302](https://x.com/signs0302)

## English

This repository provides two Unity methods for showing real tabletop objects in VR on Meta Quest 3.
The Chroma Key Method extracts objects and hands using a green cloth and Passthrough Camera API images.
It supports both the Built-in Render Pipeline and URP.
The Depth Mask Method uses an MRUK table and Environment Depth to reveal the area above the table.
It supports both URP and the Built-in Render Pipeline.
The methods can display food, keyboards, tools, and other tabletop objects.
Original work is MIT-licensed; Meta-derived files retain Meta's MIT License.
Download both Unity packages from [GitHub Releases](https://github.com/signs0302/quest3-passthrough-overlay/releases).
