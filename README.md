<p align="center">
  <img src="https://user-images.githubusercontent.com/58159635/140600257-f712fc48-d09a-4a5e-a78d-e7c65ca19b80.png">
</p>

日本語 : https://github.com/0auBSQ/OpenTaiko/blob/main/README-JA.md

中文：https://github.com/0auBSQ/OpenTaiko/blob/main/README-ZH.md

# OpenTaiko

Old TJAPlayer3-Develop-BSQ, a spiritual successor to TJAPlayer3.

- Discord : https://discord.gg/aA8scTvZ6B
- Japanese Discord : https://discord.gg/CJ4nTkpy7t

- Changelogs: https://github.com/0auBSQ/OpenTaiko/blob/main/CHANGELOG.md

## Cautions before using （IMPORTANT）

- It is **YOUR RESPONSIBILITY** to use this software. The creator will not take responsibilities for any problems you got from using this software.

- Please research before asking people.

- If your PC can not maintain 60fps stably, it will not work well with the software.

- From 0.6.0 onwards, please download and manage OpenTaiko releases through the OpenTaiko Hub: https://github.com/OpenTaiko/OpenTaiko-Hub

## Additional notes 

Songs, Skins and different assets are now on different repositories and only the minimum is provided for developement purposes, you can get the content either on the OpenTaiko Hub or on the following repositories:

- OpenTaiko Soundtrack: https://github.com/OpenTaiko/OpenTaiko-Soundtrack
- OpenTaiko Skins (OWM, Simple Style): https://github.com/OpenTaiko/OpenTaiko-Skins

### Linux Wayland

For native Wayland windows, install SDL2 2.30.1 or newer with its Wayland video driver, plus the `libwayland-egl.so.1` runtime (for example, `libwayland-egl1` on Debian-based systems). The SDL library bundled by Silk.NET does not include the Wayland driver. OpenTaiko selects a compatible system SDL when it provides Wayland support; otherwise, the bundled SDL may use XWayland.

If native Wayland rendering cannot initialize, install the Wayland EGL runtime or use XWayland. To force X11, set `SDL_VIDEODRIVER=x11` or launch with `-w glfw`. Explicit `SDL_DYNAMIC_API`, `SDL_VIDEODRIVER`, and windowing-backend overrides take precedence over automatic selection. This does not address periodic compositor or driver stalls.

### Linux graphics fallback

This fallback was developed and tested to start the game under constrained graphics conditions in a virt-manager VM with a virtio display, KDE Plasma Wayland, no usable Vulkan device, and Mesa `llvmpipe` software rendering.

If ANGLE cannot initialize its EGL display, context, or window surface, OpenTaiko automatically retries using the selected window backend's native OpenGL ES 3.1 context. No launch option is needed. Native Wayland stays on Wayland, and an explicit X11 selection stays on X11. A working ANGLE configuration remains unchanged. This can allow virtual machines without Vulkan support to start using Mesa; software rendering does not guarantee playable performance.

To run the live-display regression tests, publish to a disposable directory and run `python3 special/test_linux_graphics_fallback.py /path/to/publish`. The tests open windows and may update data files in that directory. They require a Wayland session with XWayland and a working ANGLE OpenGL/X11 renderer; D3D11 is deliberately requested on Linux to test recovery from an unavailable ANGLE backend.

### Using this software on streams and videos

If there is an tag feature on the website you are using, tagging it as "OpenTaiko" will avoid confusion, and might raise video as similar content, so it is highly recommended.

The author of this software does not support breaking copyright laws, so please follow as per your country's copyright laws.
Additionally, the OpenTaiko team is strongly against the secondary distribution of skins trying to reproduce specific commercial video games.

### Editing source code/Secondary distribution

OpenTaiko is open source code with MIT license.
Under the MIT license, you are allowed to make edits, or secondary distribute, however this is all **YOUR RESPONSIBILITY**.
Also, under the used library's licenses, **PLEASE** include the "License" folder when editing or redistributing it.
Please follow the creators' licenses and rules for other skins or song packages.
OpenTaiko license does not apply in this case.

### Goals/Non-goals

**GOALS**

- Multiple fun ways to play Taiko.

- More customization for better skinning potential, and make "Everyone could play Taiko easily at their own style" true.

- Optimizations, bug fixes, and QOL features.

**NON-GOALS**

- Copying other games/commercial licenses accurately.

## Rules for posting Issues/Pull requests

Thank you for posting to Issue/Pull Request. It is very much appreciated.

- **PLEASE** follow Japan and France copyright laws in the post.

- **IMPORTANT**: Once you post an issue, please write the release version and recreation steps. If it is a crash, please attach the TJAPlayer3.log file.

- If you want CLang translations, please contact the software author on Discord beforehand.

### Feature requests

If you want a feature to be added please contact us on Discord beforehand.

If the feature request is good it might be added.

- **IMPORTANT**: Feature requests such as "Please recreate UI/UX as per following (Insert any commercial game name here)" will be denied and left without answer.

## Credits

> * [Takkkom/Major OpenTaiko features (1080p support, AI Battle mode, 5P mode and so on)](https://github.com/Takkkom)
> * [Jack/OpenTaiko iOS port, event broadcasting](https://github.com/jack9966qk)(@jack9966qk)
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
