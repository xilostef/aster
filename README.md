<div align="center">

# Aster

### Say it. Your PC does it.

[![Trailer: Aster draws a house, changes a star from red to blue, marks a button, pauses when you take the mouse, and asks before it buys a lamp](docs/media/trailer.webp)](https://github.com/xilostef/aster/blob/main/docs/media/trailer.mp4)

**[▶ Watch with sound](https://github.com/xilostef/aster/blob/main/docs/media/trailer.mp4)** &nbsp; · &nbsp; **[⬇ Download for Windows](https://github.com/xilostef/aster/releases/latest)** &nbsp; · &nbsp; **[Guide](https://github.com/xilostef/aster/blob/main/docs/guide.md)**

<sub>Real recordings of Aster 2.0, shortened. A computer voice spoke the commands, the pointer is drawn larger, and the lamp shop is a test page. The narrator is Aster's own voice.</sub>

</div>

You have done the same ten clicks a hundred times. Say them once instead.

Aster is an assistant that sees your screen and uses your mouse and keyboard, in the apps you already have. It runs **on your own graphics card**. No account. No subscription. Your screen stays on your PC.

## You stay in charge

| Ask, and it points | Touch the mouse, and it pauses | Before it pays, it asks |
| :---: | :---: | :---: |
| ![Aster marks the eraser in Paint](docs/media/show-me.webp) | ![The bar says: Paused. You have the mouse](docs/media/your-mouse.webp) | ![Aster asks for approval before it clicks Buy now](docs/media/asks-first.webp) |
| "Where is the eraser?" Aster marks it, and you click. | Take over whenever you like. Press **Resume** and it goes on. F8 stops it. | Sending, deleting, paying and similar steps wait for your OK. |

## Say one of these first

1. **"Hey Aster, open Paint and draw a house."** Then, while it draws: "now add a sun."
2. **"Open Calculator and multiply 17 by 26."**
3. **"Set a timer for ten minutes."** This one works at once, on any graphics card.

You can also press F9 and speak, or just type. Prefer a butler? Turn on **Jarvis** and say "Wake up, daddy's home."

## Why it feels different

- **You can change your mind.** Say "no, the blue one" in the middle of a task and it changes course.
- **It stays out of your way.** A slim bar shows what it hears, does and answers. No big window.
- **It works in normal apps.** It looks at the screen, then clicks, types, drags and draws. No plugins.
- **It is private by design.** The AI, the speech recognition and the voice run on your PC. It does not keep the screenshots and speech it works from.
- **It remembers only what you tell it.** "Remember that my project folder is D:\Work." You can delete it any time.
- **You can read all of it.** The full source is here.

### [⬇ Download Aster, free](https://github.com/xilostef/aster/releases/latest)

Install it, press **Set up Aster**, and it gets everything it needs.

## What you need

| | |
| --- | --- |
| Windows | 11, 64-bit. Windows 10 is not tested |
| Graphics card | **NVIDIA with 24 GB of memory**, such as an RTX 3090 or 4090. Tested on a 4090. 8, 12 and 16 GB are **experimental** |
| Memory (RAM) | 24 GB, or 32 GB with a smaller card |
| Free disk space | about 35 GB |
| Download | about 32 GB, once |

On a 4090 a step takes about 2 seconds. A card with 8 to 16 GB keeps part of the model in normal RAM and needs at least 2 to 4 seconds just to think about each step. That was [measured by limiting a 4090](https://github.com/xilostef/aster/blob/main/docs/model-test.md), not on real smaller cards. Aster checks your PC and tells you before it downloads anything. The instant skills work on any card.

## Good to know before you start

- **It makes mistakes.** It can click the wrong thing or say it is done when it is not. Stay nearby, and do not use it for passwords, payments or anything you cannot undo.
- **It works on your real screen** with your mouse and keyboard, on the main monitor. It cannot control apps that run as administrator, and games usually do not work.
- **Windows may warn you about the installer**, because it is not signed. The source and the SHA-256 checksum of every release are public.
- **What goes online:** setup downloads from GitHub, Hugging Face, PyPI and python.org, and Aster asks GitHub once a day for updates (you can turn that off). Those sites see your IP address. If you connect another vision server yourself, that server gets your screenshots.
- **English only** for voice and instant skills.

## More

[Guide](https://github.com/xilostef/aster/blob/main/docs/guide.md) · [What's new](https://github.com/xilostef/aster/blob/main/CHANGELOG.md) · [Build it yourself](https://github.com/xilostef/aster/blob/main/docs/building.md) · [Report a problem](https://github.com/xilostef/aster/issues)

## Credit and license

**Aster by [xilostef](https://github.com/xilostef/aster).** You may use, change and share it, but every version you share must show this credit clearly: “Based on Aster by xilostef - https://github.com/xilostef/aster”. The exact rules are in [LICENSE](https://github.com/xilostef/aster/blob/main/LICENSE).
