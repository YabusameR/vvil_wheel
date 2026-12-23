# vvil_wheel

FiveM でハンドルコントローラー（ハンコン）を使うためのリソースと、手ごたえ（フォースフィードバック）を出す Windows アプリです。

[English](#english)

> **Logicool G29 で、ゲーム内の運転ができることを確かめました。** ほかの機種と、手ごたえを出す Windows アプリは、まだ実物で確かめていない試験版です。アプリは、最初は「力の強さ」を20〜30%にして試してください。

## できること

- `/wheel` の画面の案内に沿ってハンドルとペダルを動かすだけで、軸と向きを見つけて設定します
- G29 は、ボタン1つで設定が終わります
- 見えている機器と、軸の値を画面に出すので、動かないときに原因が分かります
- サイドブレーキ、クラクション、視点、ライト、[E] をハンコンのボタンに割り当てられます
- 設定は遊ぶ人のPCに保存します。設定していない人の操作は変わりません
- Windows アプリ「VVIL Wheel」を動かすと、曲がるときの重さ、滑ったときの軽さ、段差、衝突の手ごたえが出ます（使わなくても運転できます）

クラッチと手動のギア操作には対応していません。画面の文言は日本語です。

## サーバーへの入れ方

1. [Releases](https://github.com/YabusameR/vvil_wheel/releases) の `vvil_wheel.zip` を展開し、`vvil_wheel` フォルダを `resources` に入れます
2. `server.cfg` に `ensure vvil_wheel` を足します

ほかに必要なリソースはありません。**フォルダ名は `vvil_wheel` のまま**にしてください。アプリはこの名前のリソースとだけつながります。

## 遊ぶ人の使い方

1. ハンコンをつないでから FiveM を起動し、ゲーム内で `/wheel` と打ちます
2. 手ごたえも欲しいときは、Releases の `VvilWheel-1.0.0.zip` をすべて展開して `VvilWheel.exe` を開きます（Windows 10 / 11 の64bit。署名がないので警告が出たら「詳細情報」→「実行」）
3. ハンコンを選び、ハンドルから手を離して「力の向きを自動で確かめる」を押します

アクセルとブレーキが同じ軸になって読めないときは、メーカーの付属ソフトでペダルを別々の軸にしてください。

## 仕組み

- 操作: ゲーム内の画面（NUI）がブラウザの Gamepad API でハンコンを読み、`SetControlNormal` で運転に変えます
- 手ごたえ: リソースが車の動きを計算し、NUI から `ws://127.0.0.1:38765` でアプリへ送ります。アプリは DirectInput で力を出します
- アプリは自分のPCの中だけで待ち受け、`vvil_wheel` の画面以外からの接続を断ります。インターネットには接続しません
- 力はハンコンの最大の8割までで、通信が切れると抜けます

## ビルドとテスト

```sh
dotnet build app -c Release -o out      # .NET SDK 8。Linux でもビルドできます
dotnet run --project tests/app          # 力の計算と通信
node tests/wizard.js                    # 設定画面
node tests/g29.js                       # G29 の設定
lua5.4 tests/ffb.lua                    # 車の動きの計算
```

## ライセンス

MIT。アプリの仕組みは [FiveM-SimRig-Bridge](https://github.com/xxtomppaxx/FiveM-SimRig-Bridge)（MIT）と [JGo Wheel](https://github.com/jgohil/jgo-wheel)（MIT）を参考にし、[SharpDX](https://github.com/sharpdx/SharpDX)（MIT）を使っています。それぞれのライセンスは `app/LICENSES.txt` にあります。

---

## English

A FiveM resource for driving with a racing wheel, plus a small Windows app that adds force feedback.

> **Driving in game is confirmed with a Logitech G29.** Other wheels and the force feedback app are still a preview that has not been tried on real hardware. Start the app with the strength at 20-30%.

- `/wheel` opens a setup screen that finds the axes as you move the wheel and pedals. Buttons can be bound to handbrake, horn, camera, lights and [E]
- One-click setup for the G29, and a live view of the detected devices and axis values
- Settings are stored on each player's PC. Players who do not set it up are not affected
- The optional app, VVIL Wheel, gives cornering weight, lightness when sliding, bumps and impacts
- No clutch or manual gears. The screens are in Japanese only

**Server:** put the `vvil_wheel` folder from [Releases](https://github.com/YabusameR/vvil_wheel/releases) in `resources` and add `ensure vvil_wheel`. It has no dependencies. Keep the folder name: the app only accepts a resource with this name.

**Players:** connect the wheel, start FiveM and type `/wheel`. For force feedback, extract `VvilWheel-1.0.0.zip` (Windows 10 / 11, 64-bit), run `VvilWheel.exe`, pick your wheel, take your hands off it and press 力の向きを自動で確かめる (detect force direction). The app is not signed, so Windows may warn you.

The app listens only on 127.0.0.1:38765, refuses connections from anything but this resource's page, and never connects to the internet. Force is capped at 80% of the wheel's maximum and fades out when the connection stops.

MIT licensed. See `app/LICENSES.txt` for the projects it builds on.
