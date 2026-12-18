<p align="center">
  <img src="https://user-images.githubusercontent.com/58159635/140600257-f712fc48-d09a-4a5e-a78d-e7c65ca19b80.png">
</p>

# OpenTaiko

旧名称 TJAPlayer3-Develop-BSQ (非公式なTJAPlayer3の継続)

- Discord : https://discord.gg/aA8scTvZ6B
- Discord (日本語) : https://discord.gg/CJ4nTkpy7t

## 使用上の注意 （重要）

- このゲームを使用する場合は、**全て自己責任**でお願いします。

- 著作権を反するスキンや派生ビルドのサポートは原則行いませんのでご了承ください。

- 質問する前に、まずは自分で調べたりしてください。
また、[取扱説明書](https://drive.google.com/file/d/1VJoia2M_EWrf58xsATL7udIJ0ozR2YFf/view?usp=sharing)や[Wiki](https://seesaawiki.jp/opentaiko-unofficial/)もご確認ください。

- 常時60fpsを保てないPCでの動作は快適なプレイは期待できません。

- 上記のリリースのバージョン以外でサポートは行いませんので自己責任でお願いします。

- 0.6.0以降は、OpenTaiko HubからOpenTaikoのリリースをダウンロードして管理してください。https://github.com/OpenTaiko/OpenTaiko-Hub

### 動画、配信等でのご利用について

タグ機能のあるサイトの場合、「OpenTaiko」といったタグを付けることで、誤解を防ぐとともに、関連動画として出やすくなるメリットがあるため、推奨します。

知的所有権侵害は支援しておりませんので、自国の著作権規則に基づいて行動してください。
OpenTaikoチームも著作権を反するスキンの二次配布についても固く反対します。（解析、本家、など）

### 改造・再配布(二次配布)を行う場合について

OpenTaikoはオープンソースソフトウェア(MIT)です。
MITライセンスのルールのもと、改造・再配布を行うことは自由ですが、**全て自己責任**でお願いします。
また、使用しているライブラリのライセンス上、**必ず**「Licenses」フォルダを同梱の上、改造・再配布をお願いします。
外部スキンや、譜面パッケージを同梱する場合は、それぞれの制作者のルールや規約を守ってください。
これらにOpenTaikoのライセンスは適用されません。

### ソースからのビルド

.NET SDK を入れたうえで（Ubuntu、Debian、Fedora、Arch Linux では `install-dotnet-sdk.sh` で入ります）、リポジトリのフォルダで:

- `build-win-x64-fast.bat`、`build-win-x86-fast.bat`、`build-linux-x64-fast.sh`、`build-osx-x64-fast.sh`: 変更を試すための速い差分ビルド。出力先は `OpenTaiko/bin/Release/net10.0/<runtime>/`。実行には .NET ランタイムが必要です。
- `build-win-x64.bat`、`build-win-x86.bat`、`build-linux-x64.sh`、`build-osx-x64.sh`: 単体で動くリリース用パッケージ。出力先は `OpenTaiko/bin/Release/net10.0/<runtime>/publish/`。
- `build-win-x64-debug.bat`: 同じパッケージのデバッグ用ビルド。出力先は `OpenTaiko/bin/Debug/net10.0/win-x64/publish/`。

### 目標・目標ではない物事

**目標**

- 様々な楽しい太鼓のプレイ手段を設けること。

- より多くのスキンのカスタマイズを可能にすること、「色々な見た目のスキンを簡単に作れる」ということを可能にすること。

- 最適化、バグ修正、ＱＯＬ機能を改善すること。

**目標ではない**

- 某ゲームを再現すること。

## IssueとPull Request投稿上の注意 （重要）

Issue/Pull Requestへ投稿を送ってくれてありがとうございます、大変助かります。

- 投稿内容は**必ず**フランス及び日本の著作権規則に従ってください。

- **重要** ：Issueを提供したら、リリースバージョンと再現方法を述べてください。クラッシュの場合、OpenTaiko.logの内容をご添付ください。

- CLang言語翻訳を追加して欲しい場合は予めDiscordでご連絡ください.

### 提案について

特別な機能の実装が希望ならDiscordでご連絡ください.

提案を気に入れば実装する事は可能です。

- **重要** ： 「こういうUI・UXのパートを本家っぽく実装してください」のような提案は基本的に拒否しております。

## スペシャルサンクス

> * [Takkkom/Major OpenTaiko features (1080p support, AI Battle mode, 5P mode and so on)](https://github.com/Takkkom)
> * [AkiraChnl/OpenTaiko Icon](https://github.com/AkiraChnl)(@akirach_jp)
> * [Reichisama/OpenTaiko 0.6.0 Icon](https://twitter.com/himikoreichi135)(@himikoreichi135)
> * [cien/OpenTaiko Logo/Various Default Skin Assets](https://twitter.com/CienpixeL)(@CienpixeL)
> * [funnym0th/OpenTaiko Spanish Translation](https://github.com/funnym0th) (@funnym0th)
> * [basketballsmash/English README Translation](https://twitter.com/basketballsmash)(@basketballsmash)
> * [Meowgister/OpenTaiko English Translation](https://www.youtube.com/channel/UCDi5puZaJLMUA6OgIAb7rmQ)
> * [WHMHammer/OpenTaiko Chinese Translation](https://github.com/whmhammer)(@WHMHammer)
> * [Expédic Habbet/OpenTaiko Chinese and Spanish Text Assistance, Russian Text](https://github.com/ExpedicHabbet)(@ExpedicHabbet)
> * [Aioilight/TJAPlayer3](https://github.com/aioilight/TJAPlayer3)(@aioilight)
> * [TwoPointZero/TJAPlayer3](https://github.com/twopointzero/TJAPlayer3)(@twopointzero)
> * [KabanFriends/TJAPlayer3](https://github.com/KabanFriends/TJAPlayer3/tree/features)(@KabanFriends)
> * [Mr-Ojii/TJAPlayer3-f](https://github.com/Mr-Ojii/TJAPlayer3-f)(@Mr-Ojii)
> * [Akasoko/TJAPlayer3](https://github.com/Akasoko-Master/TJAPlayer3)(@AkasokoR)
> * [FROM/DTXMaina](https://github.com/DTXMania)(@DTXMania)
> * [Kairera0467/TJAP2fPC](https://github.com/kairera0467/TJAP2fPC)(@Kairera0467)
> * [touhourenren/TJAPlayer3-Develop-Rewrite](https://github.com/touhourenren)
